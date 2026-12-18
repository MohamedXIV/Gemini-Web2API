using GeminiWeb2API.Application.Contracts;
using GeminiWeb2API.Domain.Server;
using GeminiWeb2API.Infrastructure.Persistence;
using GeminiWeb2API.Infrastructure.Runtime;
using Microsoft.Extensions.DependencyInjection;

namespace GeminiWeb2API.Infrastructure.DependencyInjection;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        services.AddSingleton(_ => new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(3)
        });
        services.AddSingleton<IServerStatusProvider>(provider =>
            new GoServerStatusProvider(
                provider.GetRequiredService<HttpClient>(),
                ServerEndpoint.Parse("http://127.0.0.1:8083")));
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
}
