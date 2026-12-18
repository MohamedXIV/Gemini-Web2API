using GeminiWeb2API.Application.Contracts;
using GeminiWeb2API.Infrastructure.Runtime;
using Microsoft.Extensions.DependencyInjection;

namespace GeminiWeb2API.Infrastructure.DependencyInjection;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        services.AddSingleton<IServerStatusProvider, BootstrapServerStatusProvider>();
        return services;
    }
}
