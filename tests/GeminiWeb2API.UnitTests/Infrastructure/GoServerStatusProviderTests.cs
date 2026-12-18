using System.Net;
using System.Net.Sockets;
using GeminiWeb2API.Domain.Server;
using GeminiWeb2API.Infrastructure.Runtime;
using Xunit;

namespace GeminiWeb2API.UnitTests.Infrastructure;

public sealed class GoServerStatusProviderTests
{
    [Fact]
    public async Task HealthyGoServer_IsReportedAsExternalRunning()
    {
        using var httpClient = new HttpClient(new StubHttpMessageHandler(
            _ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"status":"ok","version":"4.37.0","models":["gemini-4-hydrogen"]}""")
            }));

        var provider = CreateProvider(httpClient, 18083);

        var snapshot = await provider.GetCurrentSnapshotAsync();

        Assert.Equal(ServerState.ExternalRunning, snapshot.State);
        Assert.Equal("4.37.0", snapshot.ServerVersion);
        Assert.Contains("v4.37.0", snapshot.Summary);
    }

    [Fact]
    public async Task UnrelatedHttpService_IsReportedAsPortConflict()
    {
        using var httpClient = new HttpClient(new StubHttpMessageHandler(
            _ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"status":"ok-ish"}""")
            }));

        var provider = CreateProvider(httpClient, 18084);

        var snapshot = await provider.GetCurrentSnapshotAsync();

        Assert.Equal(ServerState.PortConflict, snapshot.State);
        Assert.Contains("does not expose", snapshot.Summary);
    }

    [Fact]
    public async Task NonHttpService_IsReportedAsPortConflict()
    {
        using var listener = CreateListener(out var port);
        using var httpClient = new HttpClient(new StubHttpMessageHandler(
            _ => throw new HttpRequestException("not an HTTP server")));

        var provider = CreateProvider(httpClient, port);

        var snapshot = await provider.GetCurrentSnapshotAsync();

        Assert.Equal(ServerState.PortConflict, snapshot.State);
        Assert.Contains("accepts TCP", snapshot.Summary);
    }

    [Fact]
    public async Task ConnectionRefused_IsReportedAsStopped()
    {
        using var httpClient = new HttpClient(new StubHttpMessageHandler(
            _ => throw new HttpRequestException(
                "Connection refused",
                new SocketException((int)SocketError.ConnectionRefused))));

        var provider = CreateProvider(httpClient, 18085);

        var snapshot = await provider.GetCurrentSnapshotAsync();

        Assert.Equal(ServerState.Stopped, snapshot.State);
        Assert.Contains("No process is listening", snapshot.Summary);
    }

    private static TcpListener CreateListener(out int port)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        port = ((IPEndPoint)listener.LocalEndpoint).Port;
        return listener;
    }

    private static GoServerStatusProvider CreateProvider(HttpClient client, int port) =>
        new(client, ServerEndpoint.Parse($"http://127.0.0.1:{port}"));

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, HttpResponseMessage> responseFactory) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(responseFactory(request));
    }
}
