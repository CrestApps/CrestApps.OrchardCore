using System.Reflection;
using CrestApps.OrchardCore.OutboundRules;

namespace CrestApps.OrchardCore.Tests.OutboundRules;

/// <summary>
/// An internal leg needs no permit, so nothing that reaches a telephone may pass for one.
/// </summary>
public sealed class OutboundLegTests
{
    [Theory]
    [InlineData("101")]
    [InlineData("sip:agent-7@phones.example.com")]
    [InlineData("PJSIP/agent7")]
    [InlineData("gencred4f7a@sip.example.com")]
    [InlineData("sip:2001@10.0.0.5")]
    public void APhoneOfTheSite_IsInternal(string endpoint)
    {
        // Act & Assert
        Assert.True(OutboundLeg.Internal(endpoint).IsInternal);
    }

    [Theory]
    [InlineData("+13055550101")]
    [InlineData("13055550101")]
    [InlineData("(305) 555-0101")]
    [InlineData("tel:+13055550101")]
    [InlineData("TEL:5550101")]
    [InlineData("sip:+13055550101@carrier.example.com")]
    [InlineData("sips:13055550101;user=phone@carrier.example.com")]
    [InlineData("sip:%2B1305%35550101@carrier.example.com")]
    [InlineData("PJSIP/+13055550101@trunk")]
    [InlineData("PJSIP/trunk/sip:13055550101@carrier.example.com")]
    [InlineData("911")]
    [InlineData("sip:112@carrier.example.com")]
    public void ATelephoneNumber_IsNot(string endpoint)
    {
        // Act & Assert
        Assert.Throws<ArgumentException>(() => OutboundLeg.Internal(endpoint));
    }

    [Fact]
    public void OnlyTheGate_MakesAPermit()
    {
        // Act
        var constructors = typeof(OutboundPermit).GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        // Assert
        Assert.All(constructors, constructor => Assert.True(constructor.IsAssembly));
        Assert.True(typeof(OutboundPermit).IsSealed);
    }
}
