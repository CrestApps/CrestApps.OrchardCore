using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.ContactCenter.Services;

namespace CrestApps.OrchardCore.Tests.Modules.ContactCenter;

/// <summary>
/// The Dialer Profiles page copies a profile through <see cref="DialerProfileCloning"/>. These tests pin what the page
/// did before the rule moved there: only a copy of a predictive profile with a connect wait starts with none, since the
/// copy has measured no connected calls.
/// </summary>
public sealed class DialerProfileCloningTests
{
    /// <summary>
    /// A copy of a predictive profile with a connect wait starts with none.
    /// </summary>
    [Fact]
    public void ResetMeasuredSettings_ForAPredictiveProfileWithAConnectWait_ClearsTheCopysWait()
    {
        // Arrange
        var source = new DialerProfile { Mode = DialerMode.Predictive, ConnectWaitMilliseconds = 1_500 };
        var clone = new DialerProfile { Mode = DialerMode.Predictive, ConnectWaitMilliseconds = 1_500 };

        // Act
        var cleared = DialerProfileCloning.ResetMeasuredSettings(clone, source);

        // Assert
        Assert.True(cleared);
        Assert.True(DialerProfileCloning.RequiresConnectWaitReset(source));
        Assert.Equal(0, clone.ConnectWaitMilliseconds);
        Assert.Equal(1_500, source.ConnectWaitMilliseconds);
    }

    /// <summary>
    /// Any other profile is copied with its connect wait as it is.
    /// </summary>
    [Theory]
    [InlineData(DialerMode.Predictive, 0)]
    [InlineData(DialerMode.Progressive, 1_500)]
    [InlineData(DialerMode.Power, 1_500)]
    [InlineData(DialerMode.Preview, 1_500)]
    [InlineData(DialerMode.Manual, 1_500)]
    public void ResetMeasuredSettings_ForAnyOtherProfile_KeepsTheCopysWait(DialerMode mode, int connectWaitMilliseconds)
    {
        // Arrange
        var source = new DialerProfile { Mode = mode, ConnectWaitMilliseconds = connectWaitMilliseconds };
        var clone = new DialerProfile { Mode = mode, ConnectWaitMilliseconds = connectWaitMilliseconds };

        // Act
        var cleared = DialerProfileCloning.ResetMeasuredSettings(clone, source);

        // Assert
        Assert.False(cleared);
        Assert.False(DialerProfileCloning.RequiresConnectWaitReset(source));
        Assert.Equal(connectWaitMilliseconds, clone.ConnectWaitMilliseconds);
    }
}
