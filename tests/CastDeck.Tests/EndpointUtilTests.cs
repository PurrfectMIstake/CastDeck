using CastDeck.Services;
using Xunit;

namespace CastDeck.Tests;

public class EndpointUtilTests
{
    [Theory]
    [InlineData("192.168.1.42")]
    [InlineData(" 192.168.1.42 ")]
    [InlineData("10.0.0.1")]
    [InlineData("0.0.0.0")]
    [InlineData("255.255.255.255")]
    [InlineData("172.16.254.1")]
    [InlineData("1.1.1.1")]
    public void IsValidIPv4_AcceptsDottedQuad(string value)
    {
        Assert.True(EndpointUtil.IsValidIPv4(value));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("192.168.1")]
    [InlineData("192.168.1.")]
    [InlineData("192.168.1.256")]
    [InlineData("192.168.1.-1")]
    [InlineData("192.168.1.1.1")]
    [InlineData("192.168.1.42:5555")]
    [InlineData("abc.def.ghi.jkl")]
    [InlineData("localhost")]
    [InlineData("::1")]
    [InlineData("fe80::1")]
    [InlineData("1.2.3.4/24")]
    [InlineData("1e2.3.4.5")]
    public void IsValidIPv4_RejectsInvalidValues(string? value)
    {
        Assert.False(EndpointUtil.IsValidIPv4(value));
    }

    [Fact]
    public void TryNormalizeIPv4_TrimsWhitespace()
    {
        Assert.True(EndpointUtil.TryNormalizeIPv4("  192.168.1.42 ", out var host));
        Assert.Equal("192.168.1.42", host);

        Assert.False(EndpointUtil.TryNormalizeIPv4("nope", out var invalid));
        Assert.Equal(string.Empty, invalid);
    }

    [Theory]
    [InlineData("5555", 5555)]
    [InlineData("1", 1)]
    [InlineData("65535", 65535)]
    [InlineData(" 37123 ", 37123)]
    public void TryParsePort_AcceptsValidPorts(string value, int expected)
    {
        Assert.True(EndpointUtil.TryParsePort(value, out var port));
        Assert.Equal(expected, port);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("65536")]
    [InlineData("99999")]
    [InlineData("abc")]
    [InlineData("12.5")]
    [InlineData("5555x")]
    public void TryParsePort_RejectsInvalidOrOutOfRangeValues(string? value)
    {
        Assert.False(EndpointUtil.TryParsePort(value, out var port));
        Assert.Equal(0, port);
    }

    [Fact]
    public void TryParsePort_RejectsWhitespaceOnly()
    {
        Assert.False(EndpointUtil.TryParsePort("   ", out _));
    }

    [Theory]
    [InlineData("192.168.1.42", "192.168.1.42:5555")]
    [InlineData("192.168.1.42:5555", "192.168.1.42:5555")]
    [InlineData("192.168.1.42:37123", "192.168.1.42:37123")]
    [InlineData(" 192.168.1.42:4000 ", "192.168.1.42:4000")]
    [InlineData("http://192.168.1.42", "192.168.1.42:5555")]
    [InlineData("adb://192.168.1.42:4444", "192.168.1.42:4444")]
    public void TryNormalizeEndpoint_NormalizesSupportedForms(string input, string expected)
    {
        Assert.True(EndpointUtil.TryNormalizeEndpoint(input, out var endpoint, out var error));
        Assert.Equal(expected, endpoint);
        Assert.Equal(string.Empty, error);
    }

    [Fact]
    public void TryNormalizeEndpoint_UsesCustomDefaultPort()
    {
        Assert.True(EndpointUtil.TryNormalizeEndpoint("192.168.1.5", out var endpoint, out _, defaultPort: 37000));
        Assert.Equal("192.168.1.5:37000", endpoint);

        Assert.True(EndpointUtil.TryNormalizeEndpoint("http://192.168.1.5", out var uriEndpoint, out _, defaultPort: 37000));
        Assert.Equal("192.168.1.5:37000", uriEndpoint);

        Assert.True(EndpointUtil.TryNormalizeEndpoint("http://192.168.1.5:8080", out var explicitEndpoint, out _, defaultPort: 37000));
        Assert.Equal("192.168.1.5:8080", explicitEndpoint);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-an-ip")]
    [InlineData("192.168.1.42:0")]
    [InlineData("192.168.1.42:65536")]
    [InlineData("192.168.1.42:abc")]
    [InlineData("192.168.1.42:5555:1")]
    [InlineData("http://example.com")]
    [InlineData("192.168.1")]
    public void TryNormalizeEndpoint_RejectsInvalidInput(string? input)
    {
        Assert.False(EndpointUtil.TryNormalizeEndpoint(input, out var endpoint, out var error));
        Assert.Equal(string.Empty, endpoint);
        Assert.NotEqual(string.Empty, error);
    }

    [Fact]
    public void TryNormalizeEndpoint_ErrorMessagesAreHelpful()
    {
        Assert.False(EndpointUtil.TryNormalizeEndpoint(" ", out _, out var emptyError));
        Assert.Contains("IP address", emptyError);

        Assert.False(EndpointUtil.TryNormalizeEndpoint("not-an-ip", out _, out var badHostError));
        Assert.Contains("IPv4", badHostError);
    }

    [Fact]
    public void TryBuildHostPort_CombinesHostAndPort()
    {
        Assert.True(EndpointUtil.TryBuildHostPort("192.168.1.42", "37123", out var hostPort, out var host, out var port, out var error));

        Assert.Equal("192.168.1.42:37123", hostPort);
        Assert.Equal("192.168.1.42", host);
        Assert.Equal(37123, port);
        Assert.Equal(string.Empty, error);
    }

    [Fact]
    public void TryBuildHostPort_TrimsInputs()
    {
        Assert.True(EndpointUtil.TryBuildHostPort(" 10.0.0.8 ", " 5555 ", out var hostPort, out var host, out var port, out _));

        Assert.Equal("10.0.0.8:5555", hostPort);
        Assert.Equal("10.0.0.8", host);
        Assert.Equal(5555, port);
    }

    [Theory]
    [InlineData(null, "5555")]
    [InlineData("bad", "5555")]
    [InlineData("192.168.1.42", null)]
    [InlineData("192.168.1.42", "")]
    [InlineData("192.168.1.42", "abc")]
    [InlineData("192.168.1.42", "70000")]
    public void TryBuildHostPort_RejectsInvalidParts(string? host, string? port)
    {
        Assert.False(EndpointUtil.TryBuildHostPort(host, port, out var hostPort, out _, out _, out var error));
        Assert.Equal(string.Empty, hostPort);
        Assert.NotEqual(string.Empty, error);
    }

    [Fact]
    public void DefaultAdbPort_IsClassicNetworkDebuggingPort()
    {
        Assert.Equal(5555, EndpointUtil.DefaultAdbPort);
    }
}
