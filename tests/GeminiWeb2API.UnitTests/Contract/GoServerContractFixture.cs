using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using GeminiWeb2API.Application.Models;
using GeminiWeb2API.Application.Services;
using GeminiWeb2API.Domain.Server;
using GeminiWeb2API.Infrastructure.Api;
using Xunit;

namespace GeminiWeb2API.UnitTests.Contract;

public sealed class GoServerContractFixture : IAsyncLifetime
{
    public const string PinnedBinarySha256 =
        "427f076aaf0c6e87b291b5c06065299d3355b40abac68fa66be73502fc947cdb";
    public const string PinnedVersion = "4.37.0";

    private const int StartupTimeoutSeconds = 20;

    private readonly List<HttpClient> _httpClients = [];
    private Process? _process;
    private string? _tempDirectory;
    private string? _sanitizedOutput;
    private Task<string>? _stdoutTask;
    private Task<string>? _stderrTask;

    public ServerEndpoint Endpoint { get; private set; } = null!;

    public SecretValue AdminToken { get; private set; } = null!;

    public SecretValue ApiKey { get; private set; } = null!;

    public AdminApiClient AdminClient { get; private set; } = null!;

    public OpenAiApiClient OpenAiClient { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        var binaryEnvironment = Environment.GetEnvironmentVariable(
            ContractFactAttribute.BinaryEnvironmentVariable);
        if (string.IsNullOrWhiteSpace(binaryEnvironment))
        {
            return;
        }

        var binaryPath = Path.GetFullPath(binaryEnvironment.Trim().Trim('"'));
        await VerifyPinnedBinaryAsync(binaryPath).ConfigureAwait(false);

        _tempDirectory = Path.Combine(
            Path.GetTempPath(),
            "gemini-web2api-contract-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);

        var port = FindAvailablePort();
        var adminToken = GenerateCredential("admin", 24);
        var apiKey = "sk-gemini-" + GenerateCredential("sk", 24);
        AdminToken = new SecretValue(adminToken);
        ApiKey = new SecretValue(apiKey);
        Endpoint = ServerEndpoint.Parse($"http://127.0.0.1:{port}");

        var configPath = Path.Combine(_tempDirectory, "config.json");
        var dbPath = Path.Combine(_tempDirectory, "gemini.db");
        var config = new Dictionary<string, object?>
        {
            ["port"] = port,
            ["host"] = "127.0.0.1",
            ["db_path"] = dbPath,
            ["admin_enabled"] = true,
            ["admin_token"] = adminToken,
            ["cookie_file"] = string.Empty,
            ["proxy"] = string.Empty,
            ["gemini_bl_auto"] = false,
            ["log_requests"] = false
        };
        await File.WriteAllTextAsync(
            configPath,
            JsonSerializer.Serialize(config)).ConfigureAwait(false);

        var startInfo = new ProcessStartInfo
        {
            FileName = binaryPath,
            WorkingDirectory = _tempDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        startInfo.ArgumentList.Add("--config");
        startInfo.ArgumentList.Add(configPath);
        startInfo.Environment.Remove("ADMIN_TOKEN");
        startInfo.Environment["API_KEY"] = apiKey;

        _process = new Process { StartInfo = startInfo };
        try
        {
            if (!_process.Start())
            {
                throw new InvalidOperationException("The contract server process could not be started.");
            }

            _stdoutTask = _process.StandardOutput.ReadToEndAsync();
            _stderrTask = _process.StandardError.ReadToEndAsync();

            await WaitForHealthyServerAsync(port).ConfigureAwait(false);
        }
        catch
        {
            await CleanupAsync().ConfigureAwait(false);
            throw;
        }

        AdminClient = new AdminApiClient(
            CreateApiHttpClient(),
            Endpoint,
            requestTimeout: TimeSpan.FromSeconds(10));
        OpenAiClient = new OpenAiApiClient(
            CreateApiHttpClient(),
            Endpoint,
            readOnlyRequestTimeout: TimeSpan.FromSeconds(10),
            liveGenerationTimeout: TimeSpan.FromSeconds(10));
    }

    public async Task DisposeAsync()
    {
        await CleanupAsync().ConfigureAwait(false);
    }

    private static async Task VerifyPinnedBinaryAsync(string binaryPath)
    {
        if (!File.Exists(binaryPath))
        {
            throw new FileNotFoundException(
                $"The contract server binary was not found at '{binaryPath}'.",
                binaryPath);
        }

        await using var stream = File.OpenRead(binaryPath);
        var hash = await SHA256.HashDataAsync(stream).ConfigureAwait(false);
        var actual = Convert.ToHexString(hash).ToLowerInvariant();
        if (!string.Equals(actual, PinnedBinarySha256, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"The contract server binary SHA-256 is '{actual}', " +
                $"which does not match the pinned v{PinnedVersion} digest '{PinnedBinarySha256}'. " +
                "Refusing to launch an unverified binary.");
        }
    }

    private static int FindAvailablePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            return ((IPEndPoint)listener.LocalEndpoint).Port;
        }
        finally
        {
            listener.Stop();
        }
    }

    private static string GenerateCredential(string prefix, int byteCount) =>
        prefix + "-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(byteCount)).ToLowerInvariant();

    private async Task WaitForHealthyServerAsync(int port)
    {
        using var client = CreateStatusHttpClient();
        var endpoint = ServerEndpoint.Parse($"http://127.0.0.1:{port}");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(StartupTimeoutSeconds));

        while (!timeout.IsCancellationRequested)
        {
            if (_process!.HasExited)
            {
                _sanitizedOutput = await ReadSanitizedOutputAsync().ConfigureAwait(false);
                throw new InvalidOperationException(
                    $"The contract server exited before becoming ready (exit code {_process.ExitCode}). " +
                    $"Output: {_sanitizedOutput}");
            }

            try
            {
                using var response = await client.GetAsync(
                    new Uri(endpoint.BaseUri, "/"),
                    HttpCompletionOption.ResponseHeadersRead,
                    timeout.Token).ConfigureAwait(false);
                if (response.StatusCode == HttpStatusCode.OK)
                {
                    var body = await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
                    using var document = JsonDocument.Parse(body);
                    var root = document.RootElement;
                    if (root.TryGetProperty("status", out var status) &&
                        status.GetString() == "ok" &&
                        root.TryGetProperty("version", out var version) &&
                        version.GetString() == PinnedVersion)
                    {
                        return;
                    }
                }
            }
            catch (OperationCanceledException) when (timeout.IsCancellationRequested)
            {
                break;
            }
            catch (HttpRequestException)
            {
                // The listener is not ready yet.
            }
            catch (JsonException)
            {
                // The server is starting and returned an incomplete response.
            }

            try
            {
                await Task.Delay(TimeSpan.FromMilliseconds(100), timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        _sanitizedOutput = await ReadSanitizedOutputAsync().ConfigureAwait(false);
        throw new TimeoutException(
            $"The contract server did not report a healthy v{PinnedVersion} status within " +
            $"{StartupTimeoutSeconds} seconds. Output: {_sanitizedOutput}");
    }

    private async Task<string> ReadSanitizedOutputAsync()
    {
        var output = string.Empty;
        try
        {
            var parts = new List<string>();
            if (_stdoutTask is not null)
            {
                parts.Add(await _stdoutTask.ConfigureAwait(false));
            }

            if (_stderrTask is not null)
            {
                parts.Add(await _stderrTask.ConfigureAwait(false));
            }

            output = string.Join(Environment.NewLine, parts);
        }
        catch (Exception)
        {
            // Best-effort diagnostics only.
        }

        output = SensitiveDataRedactor.RedactAndTruncate(
            output,
            2000,
            AdminToken,
            ApiKey);
        return output;
    }

    private HttpClient CreateApiHttpClient()
    {
        var client = new HttpClient(new SocketsHttpHandler
        {
            UseCookies = false,
            AllowAutoRedirect = false,
            UseProxy = false
        })
        {
            Timeout = Timeout.InfiniteTimeSpan
        };
        _httpClients.Add(client);
        return client;
    }

    private static HttpClient CreateStatusHttpClient() =>
        new(new SocketsHttpHandler
        {
            UseCookies = false,
            AllowAutoRedirect = false,
            UseProxy = false
        })
        {
            Timeout = TimeSpan.FromSeconds(5)
        };

    private async Task CleanupAsync()
    {
        var process = _process;
        _process = null;
        if (process is not null)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    using var waitTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                    await process.WaitForExitAsync(waitTimeout.Token).ConfigureAwait(false);
                }
            }
            catch (InvalidOperationException)
            {
                // The process exited between the check and the kill.
            }
            catch (OperationCanceledException)
            {
                // Timed out waiting for the killed process; disposing releases resources.
            }
            finally
            {
                process.Dispose();
            }
        }

        foreach (var client in _httpClients)
        {
            client.Dispose();
        }

        _httpClients.Clear();

        if (_stdoutTask is not null)
        {
            try
            {
                await _stdoutTask.ConfigureAwait(false);
            }
            catch (Exception)
            {
                // Best-effort draining.
            }

            _stdoutTask = null;
        }

        if (_stderrTask is not null)
        {
            try
            {
                await _stderrTask.ConfigureAwait(false);
            }
            catch (Exception)
            {
                // Best-effort draining.
            }

            _stderrTask = null;
        }

        if (_tempDirectory is not null)
        {
            for (var attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    if (Directory.Exists(_tempDirectory))
                    {
                        Directory.Delete(_tempDirectory, recursive: true);
                    }

                    break;
                }
                catch (Exception exception) when (
                    exception is IOException or UnauthorizedAccessException)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(100)).ConfigureAwait(false);
                }
            }

            _tempDirectory = null;
        }
    }
}
