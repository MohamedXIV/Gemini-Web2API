using GeminiWeb2API.Application.Contracts;
using GeminiWeb2API.Application.Services;
using GeminiWeb2API.Domain.Server;
using GeminiWeb2API.Infrastructure.Api;
using GeminiWeb2API.Infrastructure.Persistence;
using GeminiWeb2API.Infrastructure.Runtime;
using Microsoft.Extensions.DependencyInjection;

namespace GeminiWeb2API.Infrastructure.DependencyInjection;

public static class ServiceCollectionExtensions
{
    private const string DefaultServerEndpoint = "http://127.0.0.1:8083";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        services.AddSingleton(_ => new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(3)
        });
        services.AddSingleton<IServerStatusProvider>(provider =>
            new GoServerStatusProvider(
                provider.GetRequiredService<HttpClient>(),
                ServerEndpoint.Parse(DefaultServerEndpoint)));
        services.AddSingleton<IAdminApiClient>(_ =>
            new AdminApiClient(
                CreateApiHttpClient(),
                ServerEndpoint.Parse(DefaultServerEndpoint)));
        services.AddSingleton<IOpenAiApiClient>(_ =>
            new OpenAiApiClient(
                CreateApiHttpClient(),
                ServerEndpoint.Parse(DefaultServerEndpoint)));
        services.AddSingleton<IConnectionDiagnosticsService>(provider =>
            new ConnectionDiagnosticsService(
                provider.GetRequiredService<IServerStatusProvider>(),
                provider.GetRequiredService<IAdminApiClient>(),
                provider.GetRequiredService<IOpenAiApiClient>()));
        services.AddSingleton<IServerProcessManager>(provider =>
            new GoServerProcessManager(
                provider.GetRequiredService<IServerStatusProvider>(),
                Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "GeminiWeb2API",
                    "desktop",
                    "process-owner.json")));
        services.AddSingleton<IDesktopSettingsStore>(_ => new JsonDesktopSettingsStore());

        return services;
    }

    private static HttpClient CreateApiHttpClient() =>
        new(new SocketsHttpHandler
        {
            UseCookies = false,
            AllowAutoRedirect = false,
            UseProxy = false
        })
        {
            Timeout = Timeout.InfiniteTimeSpan
        };
}
