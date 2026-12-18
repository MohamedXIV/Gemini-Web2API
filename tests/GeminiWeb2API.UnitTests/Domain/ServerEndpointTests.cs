using GeminiWeb2API.Domain.Server;
using Xunit;

namespace GeminiWeb2API.UnitTests.Domain;

public sealed class ServerEndpointTests
{
    [Fact]
    public void Parse_adds_a_trailing_slash_to_the_base_uri()
    {
        var endpoint = ServerEndpoint.Parse("http://127.0.0.1:8083");

        Assert.Equal("http://127.0.0.1:8083/", endpoint.BaseUri.AbsoluteUri);
        Assert.Equal("http://127.0.0.1:8083", endpoint.ToString());
    }

    [Fact]
    public void Parse_identifies_loopback_endpoints()
    {
        var endpoint = ServerEndpoint.Parse("http://127.0.0.1:8083");

        Assert.True(endpoint.IsLoopback);
    }

    [Theory]
    [InlineData("ftp://127.0.0.1:8083")]
    [InlineData("http://user:password@127.0.0.1:8083")]
    [InlineData("http://127.0.0.1:8083?token=value")]
    [InlineData("not-a-uri")]
    public void Parse_rejects_unsupported_or_unsafe_endpoint_values(string value)
    {
        Assert.Throws<ArgumentException>(() => ServerEndpoint.Parse(value));
    }

    [Fact]
    public void Parse_rejects_empty_values()
    {
        Assert.Throws<ArgumentException>(() => ServerEndpoint.Parse(" "));
    }
}
