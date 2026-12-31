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
        Assert.False((await _harness.Profiles.CreateAsync(name, null, TestContext.Current.CancellationToken)).Succeeded);
        Assert.Single(await _harness.Profiles.ListAsync(cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task DuplicateAsync_CopiesTheItems_WhichAreThenChangedApart()
    {
        // Arrange
        await _harness.SaveTemplateAsync("Menu", "<ul></ul>");

        // Act
        var copy = (await _harness.Profiles.DuplicateAsync(_harness.ProfileId, "Holiday", null, TestContext.Current.CancellationToken)).Id;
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
        var refused = await _harness.Profiles.DeleteAsync(_harness.ProfileId, TestContext.Current.CancellationToken);
        await _harness.Publisher.UnpublishAsync(TestContext.Current.CancellationToken);
        var accepted = await _harness.Profiles.DeleteAsync(_harness.ProfileId, TestContext.Current.CancellationToken);
        await _harness.CommitAsync();

        // Assert
        Assert.False(refused.Succeeded);
        Assert.True(accepted.Succeeded);
        Assert.Empty(await _harness.Profiles.ListAsync(cancellationToken: TestContext.Current.CancellationToken));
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
        await _harness.Profiles.SetPreviewAsync(holiday, TestContext.Current.CancellationToken);
        var mine = await _harness.Context.GetActiveAsync(TestContext.Current.CancellationToken);
        _harness.SignInWith(ThemeDesignHarness.Everything, "designer-2");
        var theirs = await _harness.Context.GetActiveAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(("Holiday", true), (mine.Name, mine.IsPreview));
        Assert.Equal(("Standard", false), (theirs.Name, theirs.IsPreview));
    }

    [Fact]
    public async Task GetActiveAsync_SomeoneWhoMayNoLongerDesign_SeesThePublishedSite()
    {
        // Arrange
        await _harness.SaveTemplateAsync("Menu", "<ul></ul>");
        await _harness.Profiles.SetPreviewAsync(_harness.ProfileId, TestContext.Current.CancellationToken);
        _harness.SignInWith([]);

        // Act & Assert
        Assert.Null(await _harness.Context.GetActiveAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task GetCurrentAsync_IsTheChosenOne_ElseThePublishedOne()
    {
        // Arrange
        await _harness.SaveTemplateAsync("Menu", "<ul></ul>");
        await _harness.PublishAsync();
        var holiday = await _harness.CreateProfileAsync("Holiday");

        // Act
        var chosen = await _harness.Profiles.GetCurrentAsync(TestContext.Current.CancellationToken);
        _harness.SignInWith(ThemeDesignHarness.Everything, "designer-2");
        var fallback = await _harness.Profiles.GetCurrentAsync(TestContext.Current.CancellationToken);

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
        await _harness.Profiles.UpdateAsync(_harness.ProfileId, "Everyday", "The usual look", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("Everyday", (await _harness.Store.GetPublishedAsync(TestContext.Current.CancellationToken)).ProfileName);
        Assert.False((await _harness.Profiles.GetSummaryAsync(_harness.ProfileId, TestContext.Current.CancellationToken)).HasUnpublishedChanges);
    }

    [Fact]
    public async Task Everything_WithoutAPermission_IsRefused()
    {
        // Arrange
        _harness.SignInWith([ThemeDesignerPermissions.ManageTemplates]);

        // Act & Assert: templates need the permission for Liquid templates too.
        Assert.False(await _harness.Profiles.CanDesignAsync(TestContext.Current.CancellationToken));
        Assert.False((await _harness.Profiles.CreateAsync("Holiday", null, TestContext.Current.CancellationToken)).Succeeded);
        Assert.False((await _harness.Profiles.DeleteAsync(_harness.ProfileId, TestContext.Current.CancellationToken)).Succeeded);
        Assert.Empty(await _harness.Items.ListAsync(_harness.ProfileId, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Null(await _harness.Publisher.GetPlanAsync(_harness.ProfileId, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ListPageAsync_GivesOnePageOfWhatTheSearchFinds_AndCountsAll()
    {
        // Arrange
        await _harness.CreateProfileAsync("Holiday 1");
        await _harness.CreateProfileAsync("Holiday 2");
        await _harness.CreateProfileAsync("Holiday 3");

        // Act
        var page = await _harness.Profiles.ListPageAsync("holiday", 2, 2, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(3, page.TotalCount);
        Assert.Equal("Holiday 3", Assert.Single(page.Entries).Name);
    }

    [Fact]
    public async Task GetPublishedSummaryAsync_IsTheProfileEveryoneSees_OrNull()
    {
        // Arrange
        await _harness.SaveTemplateAsync("Menu", "<ul></ul>");
        var before = await _harness.Profiles.GetPublishedSummaryAsync(TestContext.Current.CancellationToken);
        await _harness.PublishAsync();

        // Act
        var published = await _harness.Profiles.GetPublishedSummaryAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(before);
        Assert.Equal(_harness.ProfileId, published.ProfileId);
        Assert.True(published.IsPublished);
    }
}
