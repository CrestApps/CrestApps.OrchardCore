using CrestApps.OrchardCore.Testing.Simulation;

namespace CrestApps.OrchardCore.ReferenceCompany.Tests.Hosting;

/// <summary>
/// Which addresses the outbound recorder lets through.
/// </summary>
public sealed class OutboundRecorderTests
{
    [Theory]
    [InlineData("models.example.com", "https://models.example.com/v1", true)]
    [InlineData("models.example.com:443", "https://models.example.com/v1", true)]
    [InlineData("models.example.com:8443", "https://models.example.com:8443/v1", true)]
    [InlineData("models.example.com:8443", "https://models.example.com/v1", false)]
    [InlineData("models.example.com", "https://models.example.com.evil.example/v1", false)]
    public void AllowedHost_IsAHostName_OrAHostNameAndAPort(string allowed, string url, bool expected)
    {
        var recorder = new OutboundRecorder();

        recorder.AllowedHosts.Add(allowed);

        Assert.Equal(expected, recorder.IsAllowed(new Uri(url)));
    }
}
