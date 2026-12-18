using GeminiWeb2API.Application.Contracts;
using GeminiWeb2API.Application.Services;
using GeminiWeb2API.Infrastructure.Api;
using GeminiWeb2API.Infrastructure.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GeminiWeb2API.UnitTests.Infrastructure;

public sealed class ServiceCollectionExtensionsTests
{
    [Fact]
    public void AddInfrastructure_RegistersDiagnosticsAdaptersAndService()
    {
        var services = new ServiceCollection();
        services.AddInfrastructure();
        using var provider = services.BuildServiceProvider();

        Assert.NotNull(provider.GetRequiredService<IServerStatusProvider>());
        Assert.IsType<AdminApiClient>(provider.GetRequiredService<IAdminApiClient>());
        Assert.IsType<OpenAiApiClient>(provider.GetRequiredService<IOpenAiApiClient>());
        Assert.IsType<ConnectionDiagnosticsService>(
            provider.GetRequiredService<IConnectionDiagnosticsService>());
    }
}
