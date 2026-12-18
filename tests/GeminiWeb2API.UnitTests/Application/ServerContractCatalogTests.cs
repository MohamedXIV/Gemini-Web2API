using GeminiWeb2API.Application.Models;
using GeminiWeb2API.Application.Services;
using Xunit;

namespace GeminiWeb2API.UnitTests.Application;

public sealed class ServerContractCatalogTests
{
    [Fact]
    public void PinnedServerVersion_IsReportedAsVerifiedWithExpectedCapabilities()
    {
        var capabilities = ServerContractCatalog.Describe("4.37.0");

        Assert.Equal(ServerVersionSupport.Verified, capabilities.Support);
        Assert.Equal("4.37.0", capabilities.Version);
        Assert.True(capabilities.Capabilities.HasFlag(ServerCapability.Health));
        Assert.True(capabilities.Capabilities.HasFlag(ServerCapability.AdminApi));
        Assert.True(capabilities.Capabilities.HasFlag(ServerCapability.OpenAiModels));
        Assert.True(capabilities.Capabilities.HasFlag(ServerCapability.ChatCompletions));
        Assert.True(capabilities.Capabilities.HasFlag(ServerCapability.LiveGenerationTest));
    }

    [Fact]
    public void PinnedServerVersion_WithLeadingV_IsNormalized()
    {
        var capabilities = ServerContractCatalog.Describe("v4.37.0");

        Assert.Equal(ServerVersionSupport.Verified, capabilities.Support);
        Assert.Equal("4.37.0", capabilities.Version);
    }

    [Theory]
    [InlineData("4.37.1")]
    [InlineData("5.0.0")]
    [InlineData("")]
    [InlineData(null)]
    public void UnrecognizedServerVersion_IsReportedAsUnverifiedWithoutCapabilityClaims(string? version)
    {
        var capabilities = ServerContractCatalog.Describe(version);

        Assert.Equal(ServerVersionSupport.Unverified, capabilities.Support);
        Assert.Equal(ServerCapability.None, capabilities.Capabilities);
        Assert.False(string.IsNullOrWhiteSpace(capabilities.Summary));
        Assert.False(string.IsNullOrWhiteSpace(capabilities.NextStep));
    }

    [Fact]
    public void Credentials_RedactBothSecretsFromToString()
    {
        const string adminToken = "admin-token-very-secret";
        const string apiKey = "sk-gemini-very-secret";
        var credentials = new ServerCredentials(
            new SecretValue(adminToken),
            new SecretValue(apiKey));

        Assert.True(credentials.HasAdminToken);
        Assert.True(credentials.HasApiKey);
        Assert.Equal(adminToken, credentials.AdminToken!.Reveal());
        Assert.Equal(apiKey, credentials.ApiKey!.Reveal());

        var text = credentials.ToString();
        Assert.DoesNotContain(adminToken, text);
        Assert.DoesNotContain(apiKey, text);
        Assert.Contains("[redacted]", text);
        Assert.Equal("[redacted]", credentials.AdminToken.ToString());
        Assert.Equal("[redacted]", credentials.ApiKey.ToString());
    }

    [Fact]
    public void Credentials_FromOptionalBlankValue_AreTreatedAsMissing()
    {
        var credentials = new ServerCredentials(
            SecretValue.FromOptional("   "),
            SecretValue.FromOptional(null));

        Assert.False(credentials.HasAdminToken);
        Assert.False(credentials.HasApiKey);
    }
}
