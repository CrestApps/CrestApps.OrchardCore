using System.Net;
using CrestApps.OrchardCore.Core.Throttling;
using Microsoft.AspNetCore.Http;

namespace CrestApps.OrchardCore.Tests.Throttling;

/// <summary>
/// RL-2 owner decision (b): a request whose network every buyer behind it shares (a proxy no one applied) isn't counted
/// or blocked per network. It is decided from the connection's own address alone, loopback or private, so neither a
/// remote client nor one behind a load balancer that adds no X-Forwarded-For can switch it on or off with a header.
/// </summary>
public sealed class ClientNetworkKeyProxyTests
{
    [Theory]
    [InlineData("10.1.2.3", true, true)]
    [InlineData("172.16.0.1", true, true)]
    [InlineData("172.31.255.254", true, true)]
    [InlineData("192.168.10.1", true, true)]
    [InlineData("127.0.0.1", true, true)]
    [InlineData("::1", true, true)]
    [InlineData("fc00::5", true, true)]
    [InlineData("fdab:1234::1", true, true)]
    [InlineData("fe80::1", true, true)]
    [InlineData("::ffff:10.0.0.9", true, true)]
    [InlineData("203.0.113.7", true, false)]
    [InlineData("172.32.0.1", true, false)]
    [InlineData("2001:db8::1", true, false)]
    [InlineData("::ffff:203.0.113.7", true, false)]
    [InlineData("203.0.113.7", false, false)]

    // A load balancer that adds no X-Forwarded-For (L4, SNAT): every buyer shares its address whether or not a client
    // sends the header, so the header no longer decides it.
    [InlineData("10.1.2.3", false, true)]
    [InlineData("::1", false, true)]
    public void IsUnappliedPrivateProxy(string remoteAddress, bool forwardedHeader, bool expected)
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Connection.RemoteIpAddress = IPAddress.Parse(remoteAddress);

        if (forwardedHeader)
        {
            httpContext.Request.Headers["X-Forwarded-For"] = "198.51.100.23";
        }

        Assert.Equal(expected, ClientNetworkKey.IsUnappliedPrivateProxy(httpContext));
    }

    [Fact]
    public void ARequestWithNoConnectionAddress_IsNotAProxy()
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers["X-Forwarded-For"] = "198.51.100.23";

        Assert.False(ClientNetworkKey.IsUnappliedPrivateProxy(httpContext));
        Assert.False(ClientNetworkKey.IsUnappliedPrivateProxy(null));
    }
}
