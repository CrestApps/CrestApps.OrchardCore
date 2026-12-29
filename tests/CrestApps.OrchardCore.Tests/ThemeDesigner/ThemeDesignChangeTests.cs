using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;

namespace CrestApps.OrchardCore.Tests.ThemeDesigner;

public sealed class ThemeDesignChangeTests
{
    [Theory]
    [InlineData(ThemeDesignChangeKind.SiteTemplate, "Content__BlogPost")]
    [InlineData(ThemeDesignChangeKind.SiteResource, "a:b")]
    public void TryParseKey_AKey_GivesBackWhatItWasMadeOf(ThemeDesignChangeKind kind, string name)
    {
        // Act
        var parsed = ThemeDesignChange.TryParseKey(ThemeDesignChange.GetKey(kind, name), out var parsedKind, out var parsedName);

        // Assert
        Assert.True(parsed);
        Assert.Equal((kind, name), (parsedKind, parsedName));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Layout")]
    [InlineData("SiteTemplate:")]
    [InlineData("Unknown:Layout")]
    [InlineData("99:Layout")]
    public void TryParseKey_AnythingElse_IsRefused(string key)
        => Assert.False(ThemeDesignChange.TryParseKey(key, out _, out _));
}
