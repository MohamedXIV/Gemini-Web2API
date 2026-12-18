using System.Net.Sockets;
using System.Text.Json;
using GeminiWeb2API.Application.Contracts;
using GeminiWeb2API.Application.Models;
using GeminiWeb2API.Domain.Server;

namespace GeminiWeb2API.Infrastructure.Runtime;

/// <summary>
/// Performs a read-only health probe against the configured Go server endpoint.
/// This provider never assumes ownership of a process; a healthy server is reported
/// as ExternalRunning until the process manager can positively identify an owned child.
/// </summary>
public sealed class GoServerStatusProvider : IServerStatusProvider
{
    private static readonly TimeSpan PortProbeTimeout = TimeSpan.FromMilliseconds(750);

    private readonly HttpClient _httpClient;
    private readonly ServerEndpoint _endpoint;
    private readonly Uri _healthUri;

    public GoServerStatusProvider(HttpClient httpClient, ServerEndpoint endpoint)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _endpoint = endpoint ?? throw new ArgumentNullException(nameof(endpoint));
        _healthUri = new Uri(endpoint.BaseUri, "/");
    }

    public async Task<ServerStatusSnapshot> GetCurrentSnapshotAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await _httpClient.GetAsync(
                _healthUri,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                return PortConflict(
                    $"The port is occupied, but the health route returned HTTP {(int)response.StatusCode}.");
            }

            await using var responseStream = await response.Content
                .ReadAsStreamAsync(cancellationToken)
                .ConfigureAwait(false);

            using var document = await JsonDocument.ParseAsync(
                responseStream,
                cancellationToken: cancellationToken).ConfigureAwait(false);

            var root = document.RootElement;
            var status = root.TryGetProperty("status", out var statusElement)
                && statusElement.ValueKind == JsonValueKind.String
                    ? statusElement.GetString()
                    : null;

            if (!string.Equals(status, "ok", StringComparison.OrdinalIgnoreCase))
            {
                return PortConflict(
                    "The port is occupied by a service that does not expose the Gemini Web2API health contract.");
            }

            var version = root.TryGetProperty("version", out var versionElement)
                && versionElement.ValueKind == JsonValueKind.String
                    ? versionElement.GetString()
                    : null;

            var versionSummary = string.IsNullOrWhiteSpace(version)
                ? "The Go server is healthy and is running outside this desktop session."
                : $"Gemini Web2API server v{version} is healthy and running outside this desktop session.";

            return new ServerStatusSnapshot(
                ServerState.ExternalRunning,
                versionSummary,
                _endpoint,
                ServerVersion: version);
        }
        catch (JsonException)
        {
            return PortConflict(
                "The port is occupied, but the service returned an invalid health response.");
        }
        catch (HttpRequestException exception)
        {
            // A connection-refused socket error is definitive: the target has no
            // listener. This avoids relying on a second TCP probe whose behavior
            // can vary across Windows firewall/network configurations.
            if (ContainsSocketError(exception, SocketError.ConnectionRefused))
            {
                return Stopped();
            }

            return await ClassifyUnresponsivePortAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new ServerStatusSnapshot(
                ServerState.Faulted,
                "The service did not complete the health request in time.",
                _endpoint);
        }
    }

    private async Task<ServerStatusSnapshot> ClassifyUnresponsivePortAsync(
        CancellationToken cancellationToken)
    {
        var portState = await CheckPortAsync(cancellationToken).ConfigureAwait(false);

        return portState switch
        {
            PortState.Closed => Stopped(),
            PortState.Open => PortConflict(
                "The port accepts TCP connections, but it is not serving the expected HTTP health route."),
            _ => new ServerStatusSnapshot(
                ServerState.Unknown,
                "The endpoint probe timed out before a connection could be established.",
                _endpoint)
        };
    }

    private static bool ContainsSocketError(Exception exception, SocketError expected)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is SocketException socketException &&
                socketException.SocketErrorCode == expected)
            {
                return true;
            }
        }

        return false;
    }

    private async Task<PortState> CheckPortAsync(CancellationToken cancellationToken)
    {
        using var client = new TcpClient();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(PortProbeTimeout);

        try
        {
            await client.ConnectAsync(
                _endpoint.BaseUri.Host,
                _endpoint.BaseUri.Port,
                timeout.Token).ConfigureAwait(false);

            return PortState.Open;
        }
        catch (SocketException exception) when (exception.SocketErrorCode == SocketError.ConnectionRefused)
        {
            return PortState.Closed;
        }
        catch (SocketException)
        {
            return PortState.TimedOut;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return PortState.TimedOut;
        }
    }

    private ServerStatusSnapshot Stopped() =>
        new(
            ServerState.Stopped,
            "No process is listening at the configured server endpoint.",
            _endpoint);

    private ServerStatusSnapshot PortConflict(string summary) =>
        new(ServerState.PortConflict, summary, _endpoint);

    private enum PortState
    {
        Closed,
        Open,
        TimedOut
    }
}
