using CrestApps.OrchardCore.SiteResources;
using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.ThemeDesigner;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Moq;

namespace CrestApps.OrchardCore.Tests.ThemeDesigner;

/// <summary>
/// Changing the items of a profile. None of it changes what visitors see.
/// </summary>
public sealed class ThemeProfileItemManagerTests : IAsyncLifetime
{
    private ThemeDesignHarness _harness;

    public async ValueTask InitializeAsync()
        => _harness = await ThemeDesignHarness.CreateAsync();

    public ValueTask DisposeAsync()
        => _harness.DisposeAsync();

    [Fact]
    public async Task SaveAsync_PutsTheTemplateInTheProfileWithoutPublishingIt()
    {
        // Arrange
        await _harness.SaveTemplateAsync("Menu", "<ul>one</ul>");
        await _harness.PublishAsync();

        // Act
        var result = await _harness.SaveTemplateAsync("Menu", "<ul>two</ul>");

        // Assert
        Assert.True(result.Succeeded);
        Assert.Equal("<ul>two</ul>", (await _harness.FindTemplateAsync("Menu")).Content);
        Assert.Equal("<ul>one</ul>", await _harness.GetPublishedTemplateAsync("Menu"));
    }

    [Fact]
    public async Task ListVersionsAsync_AnItemThatWasTakenOut_CanBeTakenBack()
    {
        // Arrange: it was never published, so no published version has it either.
        var menu = (await _harness.SaveTemplateAsync("Menu", "<ul></ul>")).Id;
        Assert.Empty((await _harness.Items.RemoveAsync(_harness.ProfileId, menu, TestContext.Current.CancellationToken)).Errors);
        await _harness.CommitAsync();

        // Act
        var page = await _harness.Items.ListVersionsAsync(_harness.ProfileId, menu, 0, 10, TestContext.Current.CancellationToken);

        // Assert
        Assert.NotNull(page);
        Assert.False(Assert.Single(page.Versions).IsCurrent);
        Assert.Empty((await _harness.Items.RollBackAsync(page.Versions[0].VersionId, TestContext.Current.CancellationToken)).Errors);
        Assert.Equal("<ul></ul>", (await _harness.FindTemplateAsync("Menu")).Content);
    }

    /// <summary>
    /// Restoring a version takes out what was added since, which no page listed any more.
    /// </summary>
    [Fact]
    public async Task ListAsync_TakenOut_ListsWhatARestoreTookOutAsItWasLastSaved()
    {
        // Arrange
        await _harness.SaveTemplateAsync("Menu", "<ul></ul>");
        await _harness.PublishAsync();
        await _harness.SaveTemplateAsync("Footer", "<footer>one</footer>");
        var footer = (await _harness.SaveTemplateAsync("Footer", "<footer>two</footer>")).Id;
        await _harness.SetLiveTemplateAsync("Content", "<div></div>");
        await _harness.Items.HideAsync(_harness.ProfileId, ThemeProfileItemKinds.SiteTemplate, "Content", TestContext.Current.CancellationToken);
        await _harness.CommitAsync();
        var version = Assert.Single((await _harness.Publisher.ListVersionsAsync(_harness.ProfileId, 0, 10, TestContext.Current.CancellationToken)).Versions);
        Assert.Empty((await _harness.Publisher.RestoreAsync(version.VersionId, publish: false, cancellationToken: TestContext.Current.CancellationToken)).Errors);
        await _harness.CommitAsync();

        // Act
        var takenOut = await _harness.Items.ListAsync(_harness.ProfileId, show: ThemeProfileItemShow.TakenOut, cancellationToken: TestContext.Current.CancellationToken);
        var all = await _harness.Items.ListAsync(_harness.ProfileId, cancellationToken: TestContext.Current.CancellationToken);

        // Assert: leaving out the site's own template is nothing to take back.
        var row = Assert.Single(takenOut);
        Assert.Equal((footer, "<footer>two</footer>"), (row.Item.ItemId, row.Item.Content));
        Assert.True(row.IsTakenOut);
        Assert.True(row.CanManage);
        Assert.Null(row.Status);
        Assert.Equal(["Menu", "Content"], all.Select(other => other.Item.Name));
        Assert.DoesNotContain(all, other => other.IsTakenOut);
    }

    [Fact]
    public async Task ListVersionsAsync_AnItemThatWasTakenOut_NeedsThePermissionForItsKind()
    {
        // Arrange
        var menu = (await _harness.SaveTemplateAsync("Menu", "<ul></ul>")).Id;
        await _harness.Items.RemoveAsync(_harness.ProfileId, menu, TestContext.Current.CancellationToken);
        await _harness.CommitAsync();
        _harness.SignInWith([SiteResourcesPermissions.ManageSiteResources]);

        // Act & Assert
        Assert.Null(await _harness.Items.ListVersionsAsync(_harness.ProfileId, menu, 0, 10, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task RevertAsync_AnItemThatWasTakenOutAndAddedAgain_IsThePublishedOneAgain()
    {
        // Arrange
        var published = (await _harness.SaveTemplateAsync("Menu", "<ul>one</ul>")).Id;
        await _harness.PublishAsync();
        await _harness.Items.RemoveAsync(_harness.ProfileId, published, TestContext.Current.CancellationToken);
        await _harness.CommitAsync();
        var added = (await _harness.SaveTemplateAsync("Menu", "<ul>two</ul>")).Id;
        var row = Assert.Single(await _harness.Items.ListAsync(_harness.ProfileId, cancellationToken: TestContext.Current.CancellationToken));

        // Act
        var result = await _harness.Items.RevertAsync(_harness.ProfileId, added, TestContext.Current.CancellationToken);

        // Assert
        Assert.NotEqual(published, added);
        Assert.Equal(ThemeDesignChangeStatus.Changed, row.Status);
        Assert.Empty(result.Errors);
        var item = Assert.Single((await _harness.GetContentAsync()).Items);
        Assert.Equal((published, "<ul>one</ul>"), (item.ItemId, item.Content));
    }

    [Fact]
    public async Task RevertAsync_AnItemByTheOldNameOfARenamedOne_IsTakenOut()
    {
        // Arrange: the published menu has another name now, so it isn't what the new one replaced.
        var menu = (await _harness.SaveTemplateAsync("Menu", "<ul>one</ul>")).Id;
        await _harness.PublishAsync();
        await _harness.SaveAsync(new ThemeProfileItem { ItemId = menu, Kind = ThemeProfileItemKinds.SiteTemplate, Name = "Navigation", Content = "<ul>one</ul>" });
        var added = (await _harness.SaveTemplateAsync("Menu", "<ul>two</ul>")).Id;

        // Act
        var result = await _harness.Items.RevertAsync(_harness.ProfileId, added, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(result.Errors);
        Assert.Equal((menu, "Navigation"), (Assert.Single((await _harness.GetContentAsync()).Items).ItemId, (await _harness.GetContentAsync()).Items[0].Name));
    }

    [Fact]
    public async Task SaveAsync_WhenTheLiquidDoesNotParse_LeavesTheProfileAsItWas()
    {
        // Arrange
        IEnumerable<string> errors = ["Unexpected end of file"];
        _harness.Liquid.Setup(liquid => liquid.Validate("{% if %}", out errors)).Returns(false);

        // Act
        var result = await _harness.SaveTemplateAsync("Menu", "{% if %}");

        // Assert
        Assert.Contains("Unexpected end of file", string.Join(' ', result.Errors));
        Assert.Null(await _harness.FindTemplateAsync("Menu"));
    }

    [Theory]
    [InlineData(ThemeProfileItemKinds.SiteTemplate)]
    [InlineData(ThemeProfileItemKinds.AdminTemplate)]
    [InlineData(ThemeProfileItemKinds.Stylesheet)]
    [InlineData(ThemeProfileItemKinds.Script)]
    public async Task SaveAsync_WithoutThePermissionOfTheKind_IsRefused(string kind)
    {
        // Arrange: everything but one of the permissions the kind needs.
        var missing = kind switch
        {
            ThemeProfileItemKinds.SiteTemplate => ThemeDesignerPermissions.ManageTemplates,
            ThemeProfileItemKinds.AdminTemplate => ThemeDesignerPermissions.ManageAdminTemplates,
            _ => SiteResourcesPermissions.ManageSiteResources,
        };

        _harness.SignInWith([.. ThemeDesignHarness.Everything.Except([missing])]);

        // Act
        var result = await _harness.SaveAsync(new ThemeProfileItem { Kind = kind, Name = "Menu", Content = "a", Resource = new SiteResource { Name = "Menu", Content = "a{}" } });

        // Assert
        Assert.False(result.Succeeded);
        Assert.Empty((await _harness.GetContentAsync()).Items);
    }

    [Fact]
    public async Task SaveAsync_ATemplateWithoutManageLiquidTemplates_IsRefused()
    {
        // Arrange
        _harness.SignInWith([ThemeDesignerPermissions.ManageTemplates]);

        // Act & Assert
        Assert.False((await _harness.SaveTemplateAsync("Menu", "<ul></ul>")).Succeeded);
    }

    [Fact]
    public async Task SaveAsync_AKindNoFeatureBrings_IsRefused()
        => Assert.False((await _harness.SaveAsync(new ThemeProfileItem { Kind = "Gone", Name = "x" })).Succeeded);

    [Fact]
    public async Task SaveAsync_WithTheRevisionOfAnOlderVersion_DoesNotReplaceTheNewerChange()
    {
        // Arrange: two people open the same template, and the other one saves first.
        await _harness.SaveTemplateAsync("Menu", "<ul></ul>");
        var mine = await _harness.FindTemplateAsync("Menu");
        _harness.SignInWith(ThemeDesignHarness.Everything, "designer-2");
        await _harness.SaveTemplateAsync("Menu", "<ol></ol>");
        _harness.SignInWith(ThemeDesignHarness.Everything);

        // Act
        mine.Content = "<nav></nav>";
        var refused = await _harness.Items.SaveAsync(_harness.ProfileId, mine, mine.Revision, TestContext.Current.CancellationToken);
        var kept = (await _harness.FindTemplateAsync("Menu")).Content;
        var saved = await _harness.Items.SaveAsync(_harness.ProfileId, mine, (await _harness.FindTemplateAsync("Menu")).Revision, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(refused.IsConflict);
        Assert.Contains("designer-2", Assert.Single(refused.Errors));
        Assert.Equal("<ol></ol>", kept);
        Assert.True(saved.Succeeded);
    }

    [Fact]
    public async Task SaveAsync_AnotherItemByANameTheProfileHas_IsRefused()
    {
        // Arrange
        await _harness.SaveTemplateAsync("Menu", "<ul></ul>");

        // Act
        var result = await _harness.Items.SaveAsync(_harness.ProfileId, new ThemeProfileItem { Kind = ThemeProfileItemKinds.SiteTemplate, Name = "menu", Content = "<ol></ol>" }, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Single((await _harness.GetContentAsync()).Items);
    }

    [Fact]
    public async Task SaveAsync_AnItemUnderAnotherName_RenamesIt()
    {
        // Arrange
        var id = (await _harness.SaveTemplateAsync("Menu", "<ul></ul>")).Id;
        var item = await _harness.FindTemplateAsync("Menu");

        // Act
        item.Name = "Menu__main";
        var result = await _harness.SaveAsync(item);

        // Assert
        Assert.True(result.Succeeded);
        Assert.Equal((id, "Menu__main"), (Assert.Single((await _harness.GetContentAsync()).Items).ItemId, (await _harness.FindTemplateAsync("Menu__main")).Name));
    }

    [Fact]
    public async Task SaveAsync_ALayoutWithoutTheResourceTagsOrTheBody_IsRefused()
    {
        // Act
        var result = await _harness.SaveTemplateAsync("Layout", "<html><body>{% render_body %}</body></html>");

        // Assert
        var error = Assert.Single(result.Errors);
        Assert.Contains("FootScript", error);
        Assert.DoesNotContain("render_body", error);
        Assert.Null(await _harness.FindTemplateAsync("Layout"));
    }

    [Fact]
    public void GetMissingLayoutParts_ACompleteLayout_MissesNothing()
        => Assert.Empty(ThemeDesignChecks.GetMissingLayoutParts(ThemeDesignHarness.CompleteLayout));

    [Theory]
    [InlineData("Layout", true)]
    [InlineData("layout__home", true)]
    [InlineData("Content", false)]
    [InlineData("LayoutWidget", false)]
    public void IsLayout_RecognizesTheLayoutAndItsAlternates(string name, bool expected)
        => Assert.Equal(expected, ThemeDesignChecks.IsLayout(name));

    [Theory]
    [InlineData("Layout", true)]
    [InlineData("Content_Summary__BlogPost", true)]
    [InlineData("Content__Alias__about-us", true)]
    [InlineData("has space", false)]
    [InlineData("../Layout", false)]
    [InlineData("", false)]
    public void IsValidTemplateName_AcceptsShapeNamesOnly(string name, bool expected)
        => Assert.Equal(expected, ThemeDesignChecks.IsValidTemplateName(name));

    [Fact]
    public async Task SaveAsync_AScriptThatDoesNotParse_IsRefused()
        => Assert.False((await _harness.SaveResourceAsync(new SiteResource { Name = "brand", Type = SiteResourceType.Script, Content = "function (" })).Succeeded);

    [Theory]
    [InlineData("{% style name: \"brand\" %}", "stylesheet 'brand'")]
    [InlineData("{% script name: \"brand\" %}", "script 'brand'")]
    [InlineData("{% style name: \"site-colors\", version: \"2\" %}", "version 2 of 'site-colors'")]
    public async Task SaveAsync_ATemplateAskingForANameNothingDefines_IsRefused(string content, string expected)
    {
        // Arrange: site resources have no version, so asking for one never finds them.
        await _harness.SetLiveResourceAsync(new SiteResource { Name = "site-colors", Content = "a{}" });

        // Act
        var result = await _harness.SaveTemplateAsync("Content__BlogPost", content);

        // Assert
        Assert.Contains(expected, Assert.Single(result.Errors));
        Assert.Null(await _harness.FindTemplateAsync("Content__BlogPost"));
    }

    [Theory]
    [InlineData("{% style name: \"bootstrap\" %}")]
    [InlineData("{% style name: \"site-colors\" %}")]
    [InlineData("{% style name: \"brand\" %}")]
    [InlineData("{% style name: \"other\", src: \"/other.css\" %}{% style name: \"other\" %}")]
    [InlineData("{% comment %}{% style name: \"other\" %}{% endcomment %}")]
    public async Task SaveAsync_ATemplateAskingForWhatIsDefined_IsSaved(string content)
    {
        // Arrange: a module, the site and the profile each define one.
        await _harness.SetLiveResourceAsync(new SiteResource { Name = "site-colors", Content = "a{}", Enabled = false });
        await _harness.SaveStylesheetAsync("brand");

        // Act & Assert
        Assert.Empty((await _harness.SaveTemplateAsync("Content__BlogPost", content)).Errors);
    }

    [Fact]
    public async Task SaveAsync_ATemplateAskingForAStylesheetOfAnotherProfile_IsRefused()
    {
        // Arrange
        await _harness.SaveStylesheetAsync("brand");
        var holiday = await _harness.CreateProfileAsync("Holiday");

        // Act & Assert
        Assert.False((await _harness.SaveTemplateAsync("Menu", "{% style name: \"brand\" %}", holiday)).Succeeded);
    }

    [Fact]
    public async Task RemoveAsync_AStylesheetATemplateOfTheProfileAsksFor_IsRefusedUntilTheTemplateChanges()
    {
        // Arrange: without it, every page with that template would fail.
        var brand = (await _harness.SaveStylesheetAsync("brand")).Id;
        await _harness.SaveTemplateAsync("Content__BlogPost", "{% style name: \"brand\" %}");

        // Act
        var refused = await _harness.Items.RemoveAsync(_harness.ProfileId, brand, TestContext.Current.CancellationToken);
        await _harness.SaveTemplateAsync("Content__BlogPost", "<article></article>");
        var accepted = await _harness.Items.RemoveAsync(_harness.ProfileId, brand, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("'Content__BlogPost' asks for the stylesheet 'brand'", Assert.Single(refused.Errors));
        Assert.True(accepted.Succeeded);
    }

    [Fact]
    public async Task RemoveAsync_WhenTheLiveTemplateFailsAlready_TakesTheItemOut()
    {
        // Arrange: the site's own menu asks for a stylesheet that is gone, and the profile's doesn't.
        await _harness.SetLiveTemplateAsync("Menu", "{% style name: \"gone\" %}");
        await _harness.SaveTemplateAsync("Menu", "<ul></ul>");
        var menu = await _harness.FindTemplateAsync("Menu");

        // Act
        var result = await _harness.Items.RemoveAsync(_harness.ProfileId, menu.ItemId, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(result.Errors);
        Assert.Empty((await _harness.GetContentAsync()).Items);
    }

    [Fact]
    public async Task RemoveAsync_TheTemplateThatKeepsTheLiveSiteFromFailing_IsRefused()
    {
        // Arrange: visitors get the profile's menu, so taking it out would make their pages fail.
        await _harness.SetLiveTemplateAsync("Menu", "{% style name: \"gone\" %}");
        await _harness.SaveTemplateAsync("Menu", "<ul></ul>");
        await _harness.PublishAsync();
        var menu = await _harness.FindTemplateAsync("Menu");

        // Act
        var result = await _harness.Items.RemoveAsync(_harness.ProfileId, menu.ItemId, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("'gone'", Assert.Single(result.Errors));
    }

    [Fact]
    public async Task SaveAsync_AStylesheetWhoseSiteCopyWasRemovedAndAddedAgain_IsSaved()
    {
        // Arrange: the profile's copy was made from a stylesheet of the site that has another id by now.
        await _harness.SetLiveResourceAsync(new SiteResource { ItemId = "before", Name = "brand", Content = "a{}" });
        await _harness.Items.CopyFromSiteAsync(_harness.ProfileId, ThemeProfileItemKinds.Stylesheet, "brand", TestContext.Current.CancellationToken);
        await _harness.Items.RemoveFromSiteAsync(ThemeProfileItemKinds.Stylesheet, "brand", TestContext.Current.CancellationToken);
        await _harness.SetLiveResourceAsync(new SiteResource { ItemId = "after", Name = "brand", Content = "b{}" });
        var brand = (await _harness.GetContentAsync()).Find(ThemeProfileItemKinds.Stylesheet, "brand");

        // Act
        brand.Resource.Content = "a { color: blue; }";
        var result = await _harness.Items.SaveAsync(_harness.ProfileId, brand, brand.Revision, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(result.Errors);
        Assert.Equal("a { color: blue; }", (await _harness.GetContentAsync()).Find(ThemeProfileItemKinds.Stylesheet, "brand").Resource.Content);
        Assert.Equal("after", _harness.GetLiveResource("brand").ItemId);
    }

    [Fact]
    public async Task SaveAsync_AStylesheetTurnedIntoAScriptATemplateAsksForAsAStylesheet_IsRefused()
    {
        // Arrange
        await _harness.SaveStylesheetAsync("brand");
        await _harness.SaveTemplateAsync("Menu", "{% style name: \"brand\" %}");

        // Act & Assert
        Assert.False((await _harness.SaveResourceAsync(new SiteResource { Name = "brand", Type = SiteResourceType.Script, Content = "var a = 1;" })).Succeeded);
    }

    [Fact]
    public async Task SaveAsync_AStylesheetAnotherModulesRuleRefuses_IsNotSaved()
    {
        // Arrange
        _harness.AddedRule = resource => resource.Name == "brand" ? "Not on this site." : null;

        // Act & Assert
        Assert.Contains("Not on this site.", Assert.Single((await _harness.SaveStylesheetAsync("brand")).Errors));
    }

    [Fact]
    public async Task RevertAsync_TakesTheItemBackToHowItWasPublished_OrOutWhenItWasNotThere()
    {
        // Arrange
        var menu = (await _harness.SaveTemplateAsync("Menu", "<ul></ul>")).Id;
        await _harness.PublishAsync();
        await _harness.SaveTemplateAsync("Menu", "<ol></ol>");
        var content = (await _harness.SaveTemplateAsync("Content", "<div></div>")).Id;

        // Act
        await _harness.Items.RevertAsync(_harness.ProfileId, menu, TestContext.Current.CancellationToken);
        await _harness.Items.RevertAsync(_harness.ProfileId, content, TestContext.Current.CancellationToken);

        // Assert
        var item = Assert.Single((await _harness.GetContentAsync()).Items);
        Assert.Equal("<ul></ul>", item.Content);
        Assert.False((await _harness.Profiles.GetSummaryAsync(_harness.ProfileId, TestContext.Current.CancellationToken)).HasUnpublishedChanges);
    }

    [Fact]
    public async Task RevertAllAsync_TakesTheProfileBackToHowItWasPublished()
    {
        // Arrange
        var menu = (await _harness.SaveTemplateAsync("Menu", "<ul></ul>")).Id;
        await _harness.SaveStylesheetAsync("brand");
        await _harness.PublishAsync();
        await _harness.Items.RemoveAsync(_harness.ProfileId, menu, TestContext.Current.CancellationToken);
        await _harness.SaveStylesheetAsync("brand", "a { color: blue; }");
        await _harness.SaveTemplateAsync("Content", "<div></div>");

        // Act
        var result = await _harness.Items.RevertAllAsync(_harness.ProfileId, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded);
        Assert.Equal(["Menu", "brand"], (await _harness.GetContentAsync()).Items.Select(item => item.Name).OrderDescending(StringComparer.Ordinal).Reverse());
        Assert.False((await _harness.Profiles.GetSummaryAsync(_harness.ProfileId, TestContext.Current.CancellationToken)).HasUnpublishedChanges);
    }

    [Fact]
    public async Task RollBackAsync_AnItemThatWasTakenOutAndAddedAgain_TakesThePlaceOfTheNewOne()
    {
        // Arrange
        var first = (await _harness.SaveTemplateAsync("Menu", "<ul>one</ul>")).Id;
        await _harness.Items.RemoveAsync(_harness.ProfileId, first, TestContext.Current.CancellationToken);
        await _harness.CommitAsync();
        var second = (await _harness.SaveTemplateAsync("Menu", "<ul>two</ul>")).Id;
        var version = Assert.Single((await _harness.Items.ListVersionsAsync(_harness.ProfileId, first, 0, 10, TestContext.Current.CancellationToken)).Versions);

        // Act
        var result = await _harness.Items.RollBackAsync(version.VersionId, TestContext.Current.CancellationToken);
        await _harness.CommitAsync();

        // Assert: the one it replaces can be taken back in turn.
        Assert.Empty(result.Errors);
        Assert.NotEqual(first, second);

        var item = Assert.Single((await _harness.GetContentAsync()).Items);
        Assert.Equal((first, "<ul>one</ul>"), (item.ItemId, item.Content));

        var takenOut = Assert.Single(await _harness.Items.ListAsync(_harness.ProfileId, show: ThemeProfileItemShow.TakenOut, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal((second, "<ul>two</ul>"), (takenOut.Item.ItemId, takenOut.Item.Content));
    }

    [Fact]
    public async Task RollBackAsync_ChangesTheProfileOnly()
    {
        // Arrange
        var menu = (await _harness.SaveTemplateAsync("Menu", "<ul>one</ul>")).Id;
        await _harness.SaveTemplateAsync("Menu", "<ul>two</ul>");
        await _harness.PublishAsync();
        var versions = (await _harness.Items.ListVersionsAsync(_harness.ProfileId, menu, 0, 10, TestContext.Current.CancellationToken)).Versions;

        // Act
        var result = await _harness.Items.RollBackAsync(versions[1].VersionId, TestContext.Current.CancellationToken);
        await _harness.CommitAsync();

        // Assert
        Assert.True(result.Succeeded);
        Assert.Equal("<ul>one</ul>", (await _harness.FindTemplateAsync("Menu")).Content);
        Assert.Equal("<ul>two</ul>", await _harness.GetPublishedTemplateAsync("Menu"));

        versions = (await _harness.Items.ListVersionsAsync(_harness.ProfileId, menu, 0, 10, TestContext.Current.CancellationToken)).Versions;
        Assert.Equal(3, versions.Count);
        Assert.Equal(ThemeProfileItemVersionSource.RolledBack, versions[0].Source);
        Assert.Equal([true, false, false], versions.Select(version => version.IsCurrent));
    }

    [Fact]
    public async Task ListVersionsAsync_ManySaves_KeepsOnlyTheNewest()
    {
        // Act
        string id = null;

        for (var i = 1; i <= 55; i++)
        {
            id = (await _harness.SaveTemplateAsync("Menu", $"<ul>{i}</ul>")).Id;
        }

        // Assert
        var page = await _harness.Items.ListVersionsAsync(_harness.ProfileId, id, 0, 100, TestContext.Current.CancellationToken);
        Assert.Equal(50, page.TotalCount);
        Assert.Equal(DateTimeKind.Utc, page.Versions[0].RecordedUtc.Kind);
        Assert.Equal("<ul>55</ul>", (await _harness.Items.GetVersionAsync(page.Versions[0].VersionId, TestContext.Current.CancellationToken)).Item.Content);
    }

    [Fact]
    public async Task ListAsync_ShowsTheProfilesItemsAndTheSitesOwnUnderneath()
    {
        // Arrange: the site has a menu and a footer of its own, and the profile another menu.
        await _harness.SetLiveTemplateAsync("Menu", "<ul>site</ul>");
        await _harness.SetLiveTemplateAsync("Footer", "<footer></footer>");
        await _harness.SaveTemplateAsync("Menu", "<ul>profile</ul>");

        // Act
        var rows = await _harness.Items.ListAsync(_harness.ProfileId, cancellationToken: TestContext.Current.CancellationToken);
        var siteOnly = await _harness.Items.ListAsync(_harness.ProfileId, show: ThemeProfileItemShow.Site, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal([("Menu", true, true), ("Footer", false, true)], rows.Select(row => (row.Item.Name, row.IsInProfile, row.IsOnSite)));
        Assert.Equal("<ul>profile</ul>", rows[0].Item.Content);
        Assert.Equal("Footer", Assert.Single(siteOnly).Item.Name);
    }

    [Fact]
    public async Task ListAsync_SaysWhyNoPageGetsAnItem()
    {
        // Arrange
        await _harness.SaveResourceAsync(new SiteResource { Name = "off", Content = "a{}", Enabled = false });
        await _harness.SaveResourceAsync(new SiteResource { Name = "other", Content = "a{}", Themes = ["OtherTheme"] });
        await _harness.SaveResourceAsync(new SiteResource { Name = "used", Content = "a{}", Themes = ["SiteTheme"] });

        // Act
        var rows = await _harness.Items.ListAsync(_harness.ProfileId, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(
            [("off", ThemeDesignItemNotice.TurnedOff), ("other", ThemeDesignItemNotice.OtherTheme), ("used", ThemeDesignItemNotice.None)],
            rows.Select(row => (row.Item.Name, row.Notice)));
    }

    [Fact]
    public async Task CopyFromSiteAsync_LeavesTheSitesOwnAsItIs()
    {
        // Arrange
        await _harness.SetLiveTemplateAsync("Menu", "<ul>site</ul>");

        // Act
        var result = await _harness.Items.CopyFromSiteAsync(_harness.ProfileId, ThemeProfileItemKinds.SiteTemplate, "Menu", TestContext.Current.CancellationToken);
        await _harness.SaveTemplateAsync("Menu", "<ul>profile</ul>");
        var again = await _harness.Items.CopyFromSiteAsync(_harness.ProfileId, ThemeProfileItemKinds.SiteTemplate, "Menu", TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded);
        Assert.False(again.Succeeded);
        Assert.Equal("<ul>site</ul>", _harness.GetLiveTemplate("Menu"));
        Assert.Equal("<ul>profile</ul>", (await _harness.FindTemplateAsync("Menu")).Content);
    }

    [Fact]
    public async Task HideAsync_AStylesheetATemplateOfTheSiteAsksFor_IsRefusedUntilTheProfileReplacesTheTemplate()
    {
        // Arrange
        await _harness.SetLiveResourceAsync(new SiteResource { Name = "brand", Content = "a{}" });
        await _harness.SetLiveTemplateAsync("Menu", "{% style name: \"brand\" %}");

        // Act
        var refused = await _harness.Items.HideAsync(_harness.ProfileId, ThemeProfileItemKinds.Stylesheet, "brand", TestContext.Current.CancellationToken);
        await _harness.SaveTemplateAsync("Menu", "<ul></ul>");
        var accepted = await _harness.Items.HideAsync(_harness.ProfileId, ThemeProfileItemKinds.Stylesheet, "brand", TestContext.Current.CancellationToken);

        // Assert
        Assert.False(refused.Succeeded);
        Assert.True(accepted.Succeeded);
        Assert.NotNull(_harness.GetLiveResource("brand"));
    }

    [Fact]
    public async Task RemoveFromSiteAsync_AStylesheetAProfileAsksFor_IsRefused()
    {
        // Arrange: the profile isn't published, but would fail once it is.
        await _harness.SetLiveResourceAsync(new SiteResource { Name = "brand", Content = "a{}" });
        await _harness.SaveTemplateAsync("Menu", "{% style name: \"brand\" %}");

        // Act
        var refused = await _harness.Items.RemoveFromSiteAsync(ThemeProfileItemKinds.Stylesheet, "brand", TestContext.Current.CancellationToken);
        await _harness.SaveTemplateAsync("Menu", "<ul></ul>");
        var accepted = await _harness.Items.RemoveFromSiteAsync(ThemeProfileItemKinds.Stylesheet, "brand", TestContext.Current.CancellationToken);

        // Assert
        Assert.False(refused.Succeeded);
        Assert.True(accepted.Succeeded);
        Assert.Null(_harness.GetLiveResource("brand"));
    }

    [Fact]
    public async Task RemoveFromSiteAsync_ATemplate_ForgetsThatItWasCloned()
    {
        // Arrange
        await _harness.SetLiveTemplateAsync("Menu", "<ul></ul>");

        // Act
        await _harness.Items.RemoveFromSiteAsync(ThemeProfileItemKinds.SiteTemplate, "Menu", TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(_harness.GetLiveTemplate("Menu"));
        Assert.DoesNotContain("Menu", _harness.Overrides.Stored?.Overrides.Keys ?? Enumerable.Empty<string>());
    }

    [Theory]
    [InlineData(1, new[] { "Content", "Footer" })]
    [InlineData(2, new[] { "Menu" })]
    [InlineData(9, new[] { "Menu" })]
    public async Task ListPageAsync_APagePastTheLastOne_IsTheLastOne(int page, string[] names)
    {
        // Arrange
        await _harness.SaveTemplateAsync("Content", "<div></div>");
        await _harness.SaveTemplateAsync("Footer", "<footer></footer>");
        await _harness.SaveTemplateAsync("Menu", "<ul></ul>");

        // Act
        var rows = await _harness.Items.ListPageAsync(_harness.ProfileId, null, null, ThemeProfileItemShow.All, page, 2, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(3, rows.TotalCount);
        Assert.Equal(names, rows.Entries.Select(row => row.Item.Name));
    }

    [Fact]
    public async Task GetRowsAsync_FindsTheProfilesItemsAndTheSitesOwn_ByTheKeyOfTheirRow()
    {
        // Arrange
        var menu = (await _harness.SaveTemplateAsync("Menu", "<ul></ul>")).Id;
        await _harness.SaveTemplateAsync("Footer", "<footer></footer>");
        await _harness.SetLiveTemplateAsync("Content", "<div></div>");
        var site = (await _harness.Items.ListAsync(_harness.ProfileId, show: ThemeProfileItemShow.Site, cancellationToken: TestContext.Current.CancellationToken)).Single();

        // Act
        var rows = await _harness.Items.GetRowsAsync(_harness.ProfileId, [menu, site.Key.ToUpperInvariant(), "missing"], TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["Content", "Menu"], rows.Select(row => row.Item.Name).Order());
    }
}
