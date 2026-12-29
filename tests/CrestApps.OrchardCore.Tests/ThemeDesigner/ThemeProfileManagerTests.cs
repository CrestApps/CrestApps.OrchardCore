using CrestApps.OrchardCore.ThemeDesigner;
using CrestApps.OrchardCore.ThemeDesigner.Services;

namespace CrestApps.OrchardCore.Tests.ThemeDesigner;

/// <summary>
/// The profiles, and which one each person works on and previews.
/// </summary>
public sealed class ThemeProfileManagerTests : IAsyncLifetime
{
    private ThemeDesignHarness _harness;

    public async ValueTask InitializeAsync()
        => _harness = await ThemeDesignHarness.CreateAsync();

    public ValueTask DisposeAsync()
        => _harness.DisposeAsync();

    [Theory]
    [InlineData("standard")]
    [InlineData(" ")]
    [InlineData(null)]
    public async Task CreateAsync_WithoutANameOfItsOwn_IsRefused(string name)
    {
        // Act & Assert
        Assert.False((await _harness.Profiles.CreateAsync(name, null)).Succeeded);
        Assert.Single(await _harness.Profiles.ListAsync());
    }

    [Fact]
    public async Task DuplicateAsync_CopiesTheItems_WhichAreThenChangedApart()
    {
        // Arrange
        await _harness.SaveTemplateAsync("Menu", "<ul></ul>");

        // Act
        var copy = (await _harness.Profiles.DuplicateAsync(_harness.ProfileId, "Holiday", null)).Id;
        await _harness.CommitAsync();
        await _harness.SaveTemplateAsync("Menu", "<ul>holiday</ul>", copy);

        // Assert
        Assert.Equal("<ul></ul>", (await _harness.FindTemplateAsync("Menu")).Content);
        Assert.Equal("<ul>holiday</ul>", (await _harness.FindTemplateAsync("Menu", copy)).Content);
    }

    [Fact]
    public async Task DeleteAsync_ThePublishedProfile_IsRefusedUntilItIsUnpublished()
    {
        // Arrange
        await _harness.SaveTemplateAsync("Menu", "<ul></ul>");
        await _harness.PublishAsync();

        // Act
        var refused = await _harness.Profiles.DeleteAsync(_harness.ProfileId);
        await _harness.Publisher.UnpublishAsync();
        var accepted = await _harness.Profiles.DeleteAsync(_harness.ProfileId);
        await _harness.CommitAsync();

        // Assert
        Assert.False(refused.Succeeded);
        Assert.True(accepted.Succeeded);
        Assert.Empty(await _harness.Profiles.ListAsync());
    }

    [Fact]
    public async Task SetPreviewAsync_IsEachPersonsOwnChoice()
    {
        // Arrange
        await _harness.SaveTemplateAsync("Menu", "<ul>standard</ul>");
        await _harness.PublishAsync();
        var holiday = await _harness.CreateProfileAsync("Holiday");
        await _harness.SaveTemplateAsync("Menu", "<ul>holiday</ul>", holiday);

        // Act
        await _harness.Profiles.SetPreviewAsync(holiday);
        var mine = await _harness.Context.GetActiveAsync();
        _harness.SignInWith(ThemeDesignHarness.Everything, "designer-2");
        var theirs = await _harness.Context.GetActiveAsync();

        // Assert
        Assert.Equal(("Holiday", true), (mine.Name, mine.IsPreview));
        Assert.Equal(("Standard", false), (theirs.Name, theirs.IsPreview));
    }

    [Fact]
    public async Task GetActiveAsync_SomeoneWhoMayNoLongerDesign_SeesThePublishedSite()
    {
        // Arrange
        await _harness.SaveTemplateAsync("Menu", "<ul></ul>");
        await _harness.Profiles.SetPreviewAsync(_harness.ProfileId);
        _harness.SignInWith([]);

        // Act & Assert
        Assert.Null(await _harness.Context.GetActiveAsync());
    }

    [Fact]
    public async Task GetCurrentAsync_IsTheChosenOne_ElseThePublishedOne()
    {
        // Arrange
        await _harness.SaveTemplateAsync("Menu", "<ul></ul>");
        await _harness.PublishAsync();
        var holiday = await _harness.CreateProfileAsync("Holiday");

        // Act
        var chosen = await _harness.Profiles.GetCurrentAsync();
        _harness.SignInWith(ThemeDesignHarness.Everything, "designer-2");
        var fallback = await _harness.Profiles.GetCurrentAsync();

        // Assert
        Assert.Equal(holiday, chosen.ProfileId);
        Assert.Equal(_harness.ProfileId, fallback.ProfileId);
    }

    [Fact]
    public async Task UpdateAsync_ThePublishedProfile_RenamesItEverywhere()
    {
        // Arrange
        await _harness.SaveTemplateAsync("Menu", "<ul></ul>");
        await _harness.PublishAsync();

        // Act
        await _harness.Profiles.UpdateAsync(_harness.ProfileId, "Everyday", "The usual look");

        // Assert
        Assert.Equal("Everyday", (await _harness.Store.GetPublishedAsync()).ProfileName);
        Assert.False((await _harness.Profiles.GetSummaryAsync(_harness.ProfileId)).HasUnpublishedChanges);
    }

    [Fact]
    public async Task Everything_WithoutAPermission_IsRefused()
    {
        // Arrange
        _harness.SignInWith([ThemeDesignerPermissions.ManageTemplates]);

        // Act & Assert: templates need the permission for Liquid templates too.
        Assert.False(await _harness.Profiles.CanDesignAsync());
        Assert.False((await _harness.Profiles.CreateAsync("Holiday", null)).Succeeded);
        Assert.False((await _harness.Profiles.DeleteAsync(_harness.ProfileId)).Succeeded);
        Assert.Empty(await _harness.Items.ListAsync(_harness.ProfileId));
        Assert.Null(await _harness.Publisher.GetPlanAsync(_harness.ProfileId));
    }
}
