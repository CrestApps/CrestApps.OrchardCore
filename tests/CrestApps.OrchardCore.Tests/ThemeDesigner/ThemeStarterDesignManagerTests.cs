using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.ThemeDesigner;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using CrestApps.OrchardCore.ThemeDesigner.StarterDesigns;
using Moq;

namespace CrestApps.OrchardCore.Tests.ThemeDesigner;

public sealed class ThemeStarterDesignManagerTests
{
    [Fact]
    public async Task Apply_ToANewProfile_MakesEverythingTheDesignHasAsDrafts()
    {
        // Arrange
        await using var harness = await ThemeDesignHarness.CreateAsync();

        // Act
        var (result, plan) = await harness.StarterDesigns.ApplyAsync(new() { DesignName = "Hearth", NewProfileName = "Cafe", Settings = Values(("heroHeading", "Good <morning>")) }, TestContext.Current.CancellationToken);
        await harness.CommitAsync();

        // Assert
        Assert.Empty(result.Errors);
        var profile = await harness.Profiles.GetAsync(result.Id, TestContext.Current.CancellationToken);
        Assert.Equal("Cafe", profile.Name);
        Assert.Contains("Good &lt;morning&gt;", Find(profile, "Content").Content);
        Assert.Contains("\"Drink\" | content_cards: 6, \"ListOrder\"", Find(profile, "Content").Content);
        Assert.Equal(SiteResourcePlacement.Global, Find(profile, "site-design").Resource.Placement);
        Assert.DoesNotContain(profile.Items, item => (item.Content ?? item.Resource.Content).Contains("[[", StringComparison.Ordinal));
        Assert.Equal("hearth", profile.StarterDesign.Name);
        Assert.Equal(profile.Items.Count, profile.StarterDesign.Items.Count);
        Assert.Equal(profile.Items.Count, plan.Changes.Count);
        Assert.Null(harness.GetLiveTemplate("Layout"));
        Assert.Null((await harness.Store.GetPublishedAsync(TestContext.Current.CancellationToken)).ProfileId);
    }

    // A theme's template for one kind of content wins over a general one, and would draw it without its styles.
    [Fact]
    public async Task Apply_WhereTheThemeHasMoreSpecificTemplates_TakesTheirPlaceToo()
    {
        // Arrange
        await using var harness = await ThemeDesignHarness.CreateAsync();
        await harness.SetLiveTemplateAsync("Content__LandingPage", "<h1>Old</h1>");

        // Act
        var profile = await ApplyNewAsync(harness, keepSiteTemplates: false);

        // Assert
        Assert.Equal(Find(profile, "MenuItem").Content, Find(profile, "MenuItem__MainMenu").Content);
        Assert.Equal(Find(profile, "Content_Summary").Content, Find(profile, "Content_Summary__BlogPost").Content);
        Assert.Equal(Find(profile, "ListPart").Content, Find(profile, "Blog__ListPart").Content);
        Assert.Equal(Find(profile, "Content").Content, Find(profile, "Content__LandingPage").Content);
        Assert.Null(Find(profile, "Content_Summary__Product"));
        Assert.Null(Find(profile, "Widget__Paragraph"));
    }

    // The home page of a site is often drawn by a template of its own, with sections and a form the design knows nothing of.
    [Fact]
    public async Task Apply_WhereTheSiteHasATemplateOfItsOwn_AsksFirst_AndKeepsOrReplacesIt()
    {
        // Arrange
        await using var harness = await ThemeDesignHarness.CreateAsync();
        await harness.SetLiveTemplateAsync("Content__LandingPage", "<h1>Sections and a form</h1>");
        await harness.SetLiveTemplateAsync("Layout", ThemeDesignHarness.CompleteLayout);

        // Act
        var (asked, plan) = await harness.StarterDesigns.ApplyAsync(new() { DesignName = "hearth", NewProfileName = "Cafe" }, TestContext.Current.CancellationToken);
        var kept = await ApplyNewAsync(harness, keepSiteTemplates: true);

        // Assert
        Assert.Contains("Content__LandingPage", Assert.Single(asked.Errors), StringComparison.Ordinal);
        Assert.Equal(["Content__LandingPage"], plan.SiteTemplates);
        Assert.Equal(["Layout"], plan.ReplacedSiteTemplates);
        Assert.Null(plan.KeepsSiteTemplates);
        Assert.Null(Find(kept, "Content__LandingPage"));

        // Act: a change of a value leaves it as it was, and someone can still change their mind.
        var (_, again) = await harness.StarterDesigns.ApplyAsync(new() { DesignName = "hearth", ProfileId = kept.ProfileId, Settings = Values(("phone", "555 0100")) }, TestContext.Current.CancellationToken);
        await harness.CommitAsync();
        var (_, replaced) = await harness.StarterDesigns.ApplyAsync(new() { DesignName = "hearth", ProfileId = kept.ProfileId, KeepSiteTemplates = false }, TestContext.Current.CancellationToken);
        await harness.CommitAsync();
        var afterwards = await harness.StarterDesigns.PlanAsync(new() { DesignName = "hearth", ProfileId = kept.ProfileId }, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(again.KeepsSiteTemplates);
        Assert.Contains(replaced.Notes, note => note.Contains("Content__LandingPage", StringComparison.Ordinal));
        Assert.False(afterwards.KeepsSiteTemplates);
        Assert.NotNull(Find(await harness.Profiles.GetAsync(kept.ProfileId, TestContext.Current.CancellationToken), "Content__LandingPage"));
    }

    // The design's own template of a page stays when someone changed it, and is the one the page is drawn with.
    [Fact]
    public async Task Apply_KeepingAReplacedTemplateSomeoneChanged_DoesNotSayTheSitesOwnShows()
    {
        // Arrange
        await using var harness = await ThemeDesignHarness.CreateAsync();
        await harness.SetLiveTemplateAsync("Content__LandingPage", "<h1>Sections</h1>");
        var profile = await ApplyNewAsync(harness, keepSiteTemplates: false);
        var changed = Find(profile, "Content__LandingPage");
        changed.Content = "<h1>By hand</h1>";
        Assert.Empty((await harness.SaveAsync(changed, profile.ProfileId)).Errors);
        await harness.CommitAsync();

        // Act
        var (result, plan) = await harness.StarterDesigns.ApplyAsync(new() { DesignName = "hearth", ProfileId = profile.ProfileId, KeepSiteTemplates = true, ReplaceExisting = false }, TestContext.Current.CancellationToken);
        await harness.CommitAsync();

        // Assert
        Assert.Empty(result.Errors);
        Assert.Equal("<h1>By hand</h1>", Find(await harness.Profiles.GetAsync(profile.ProfileId, TestContext.Current.CancellationToken), "Content__LandingPage").Content);
        Assert.DoesNotContain(plan.Notes, note => note.Contains("show as they are in the layout", StringComparison.Ordinal));
    }

    // A color that is wrong is no reason to be asked twice.
    [Fact]
    public async Task Apply_WithAWrongValue_AsksAboutTheSitesTemplatesAtTheSameTime()
    {
        // Arrange
        await using var harness = await ThemeDesignHarness.CreateAsync();
        await harness.SetLiveTemplateAsync("Content__LandingPage", "<h1>Sections</h1>");

        // Act
        var (result, _) = await harness.StarterDesigns.ApplyAsync(new() { DesignName = "hearth", NewProfileName = "Cafe", Settings = Values(("phone", "call me")) }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(2, result.Errors.Count);
        Assert.Contains(result.Errors, error => error.Contains("Content__LandingPage", StringComparison.Ordinal));
    }

    // A path that is typed wrong shows a broken picture. One that was removed from the library later keeps nobody from
    // changing a color.
    [Fact]
    public async Task Apply_WithAPictureTheLibraryDoesNotHave_IsRefused_UnlessTheDesignHadIt()
    {
        // Arrange
        await using var harness = await ThemeDesignHarness.CreateAsync();
        harness.Pictures = new Mock<IStarterDesignPictures>();
        harness.Pictures.Setup(pictures => pictures.ExistsAsync("shop.jpg", It.IsAny<CancellationToken>())).ReturnsAsync(true);
        harness.SignInWith(ThemeDesignHarness.Everything);

        // Act
        var (refused, plan) = await harness.StarterDesigns.ApplyAsync(new() { DesignName = "hearth", NewProfileName = "Cafe", Settings = Values(("heroImage", "shpo.jpg")) }, TestContext.Current.CancellationToken);
        var profile = await ApplyNewAsync(harness, Values(("heroImage", "shop.jpg")));
        harness.Pictures.Setup(pictures => pictures.ExistsAsync("shop.jpg", It.IsAny<CancellationToken>())).ReturnsAsync(false);
        var later = await harness.StarterDesigns.PlanAsync(new() { DesignName = "hearth", ProfileId = profile.ProfileId, Settings = Values(("heroImage", "shop.jpg"), ("phone", "555 0100")) }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("shpo.jpg", Assert.Single(refused.Errors), StringComparison.Ordinal);
        Assert.Equal("heroImage", Assert.Single(plan.ValueErrors).Parameter);
        Assert.Empty(later.Errors);
        Assert.Contains(later.Notes, note => note.Contains("shop.jpg", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Apply_WhereSomethingIsInTheWay_AsksFirst_AndReplacesOrKeepsIt()
    {
        // Arrange
        await using var harness = await ThemeDesignHarness.CreateAsync();
        await harness.SaveTemplateAsync("Layout", ThemeDesignHarness.CompleteLayout);
        await harness.SaveTemplateAsync("Widget__Quote", "<blockquote></blockquote>");
        await harness.CommitAsync();
        var request = new ThemeStarterDesignRequest { DesignName = "meridian", ProfileId = harness.ProfileId };

        // Act
        var (refused, plan) = await harness.StarterDesigns.ApplyAsync(request, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("Layout", Assert.Single(refused.Errors));
        Assert.Equal(["Layout"], plan.InTheWay);
        Assert.Equal(2, (await harness.Profiles.GetAsync(harness.ProfileId, TestContext.Current.CancellationToken)).Items.Count);

        // Act
        request.ReplaceExisting = false;
        var (kept, _) = await harness.StarterDesigns.ApplyAsync(request, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(kept.Errors);
        Assert.Contains(kept.Warnings, note => note.Contains("Layout", StringComparison.Ordinal));
        Assert.Contains(kept.Warnings, note => note.Contains("Widget__Quote", StringComparison.Ordinal));
        Assert.Equal(ThemeDesignHarness.CompleteLayout, Find(await harness.Profiles.GetAsync(harness.ProfileId, TestContext.Current.CancellationToken), "Layout").Content);

        // Act
        request.ReplaceExisting = true;
        var (replaced, _) = await harness.StarterDesigns.ApplyAsync(request, TestContext.Current.CancellationToken);
        await harness.CommitAsync();

        // Assert: what it was can be brought back.
        Assert.Empty(replaced.Errors);
        var layout = Find(await harness.Profiles.GetAsync(harness.ProfileId, TestContext.Current.CancellationToken), "Layout");
        Assert.Contains("sd-header", layout.Content);
        var versions = await harness.Items.ListVersionsAsync(harness.ProfileId, layout.ItemId, 0, 10, TestContext.Current.CancellationToken);
        Assert.Equal(ThemeProfileItemVersionSource.StarterDesign, versions.Versions[0].Source);
        Assert.Equal(2, versions.TotalCount);
        Assert.NotNull(Find(await harness.Profiles.GetAsync(harness.ProfileId, TestContext.Current.CancellationToken), "Widget__Quote"));
    }

    [Fact]
    public async Task Apply_AgainWithOtherValues_KeepsTheEarlierOnes_AndWhatSomeoneChanged()
    {
        // Arrange
        await using var harness = await ThemeDesignHarness.CreateAsync();
        var profile = await ApplyNewAsync(harness, Values(("phone", "555 0100"), ("accent", "#7a1f1f")));
        Assert.Empty((await harness.SaveTemplateAsync("HttpError__NotFound", "<h1>Lost?</h1>", profile.ProfileId)).Errors);
        await harness.CommitAsync();

        // Act
        var (result, plan) = await harness.StarterDesigns.ApplyAsync(new() { DesignName = "hearth", ProfileId = profile.ProfileId, Settings = Values(("hours", "Daily, 8 to 5")) }, TestContext.Current.CancellationToken);
        await harness.CommitAsync();

        // Assert
        Assert.Empty(result.Errors);
        Assert.Equal(["HttpError__NotFound"], plan.InTheWay);
        profile = await harness.Profiles.GetAsync(profile.ProfileId, TestContext.Current.CancellationToken);
        Assert.Equal("<h1>Lost?</h1>", Find(profile, "HttpError__NotFound").Content);
        Assert.Contains("555 0100", Find(profile, "Layout").Content);
        Assert.Contains("Daily, 8 to 5", Find(profile, "Layout").Content);
        Assert.Contains("#7a1f1f", Find(profile, "site-design").Resource.Content);
        Assert.Equal(["Content", "Layout"], plan.Changes.Select(change => change.Name).Order(StringComparer.Ordinal));

        // Act: with nothing new, nothing changes, and the changed template is still someone's own.
        (result, plan) = await harness.StarterDesigns.ApplyAsync(new() { DesignName = "hearth", ProfileId = profile.ProfileId }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(result.Errors);
        Assert.Empty(plan.Changes);
        Assert.Equal(["HttpError__NotFound"], plan.InTheWay);
    }

    // The values of a design are in its stylesheet, so a profile that lost it shows pages without a design whatever it is given.
    [Theory]
    [InlineData(".mine { color: red; }", true, null, true)]
    [InlineData(null, false, null, true)]
    [InlineData(".mine { color: red; }", true, false, false)]
    [InlineData("+", true, null, false)]
    public async Task Apply_Again_BringsBackAStylesheetThatIsNoLongerTheDesigns(string content, bool enabled, bool? replace, bool isRestored)
    {
        // Arrange
        await using var harness = await ThemeDesignHarness.CreateAsync();
        var profile = await ApplyNewAsync(harness);
        var item = Find(profile, "site-design");
        var made = item.Resource.Content;
        item.Resource.Content = content switch { null => made, "+" => made + ".mine { color: red; }", _ => content };
        item.Resource.Enabled = enabled;
        var changed = item.Resource.Content;
        Assert.Empty((await harness.Items.SaveAsync(profile.ProfileId, item, null, TestContext.Current.CancellationToken)).Errors);
        await harness.CommitAsync();

        // Act
        var (result, plan) = await harness.StarterDesigns.ApplyAsync(new() { DesignName = "hearth", ProfileId = profile.ProfileId, ReplaceExisting = replace }, TestContext.Current.CancellationToken);
        await harness.CommitAsync();

        // Assert
        Assert.Empty(result.Errors);
        Assert.Equal(["site-design"], plan.InTheWay);
        item = Find(await harness.Profiles.GetAsync(profile.ProfileId, TestContext.Current.CancellationToken), "site-design");
        Assert.Equal(isRestored ? made : changed, item.Resource.Content);
        Assert.Equal(isRestored || enabled, item.Resource.Enabled);
        Assert.Contains(isRestored ? "as the design makes it again" : "stay as they are", Assert.Single(plan.Notes), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Apply_WithThePageOfAList_ShowsWhatTheListHolds()
    {
        // Arrange
        await using var harness = await ThemeDesignHarness.CreateAsync();
        harness.SectionSource.Setup(service => service.ListHeldTypesAsync("MenuPage", It.IsAny<CancellationToken>())).ReturnsAsync(["Drink"]);
        harness.SectionSource.Setup(service => service.ListHeldTypesAsync("Everything", It.IsAny<CancellationToken>())).ReturnsAsync(["Drink", "Gig"]);
        var settings = new ThemeStarterDesignSettings
        {
            Sections =
            [
                new() { ContentType = "MenuPage", Heading = "On the menu", Show = ThemeStarterDesignSectionOrder.ListOrder, Count = 1 },
                new() { ContentType = "Everything", Count = 4 },
            ],
        };

        // Act
        var plan = await harness.StarterDesigns.PlanAsync(new() { DesignName = "hearth", NewProfileName = "Cafe", Settings = settings }, TestContext.Current.CancellationToken);

        // Assert: each once, and the one page the list has is not how many drinks are shown.
        Assert.Empty(plan.Errors);
        Assert.Equal(
            [("Drink", "On the menu", ThemeStarterDesignSection.DefaultCount), ("Gig", null, 4)],
            plan.Settings.Sections.Select(section => (section.ContentType, section.Heading, section.Count)));
        Assert.Contains(plan.Notes, note => note.Contains("'MenuPage' is the page of a list", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Apply_AnotherDesign_TakesTheTextsAlong_AndTheColorsNot()
    {
        // Arrange
        await using var harness = await ThemeDesignHarness.CreateAsync();
        var profile = await ApplyNewAsync(harness, Values(("phone", "555 0100"), ("accent", "#7a1f1f")));

        // Act
        var (result, plan) = await harness.StarterDesigns.ApplyAsync(new() { DesignName = "marquee", ProfileId = profile.ProfileId }, TestContext.Current.CancellationToken);
        await harness.CommitAsync();

        // Assert: what the first design made and nobody changed is in nobody's way.
        Assert.Empty(result.Errors);
        Assert.Empty(plan.InTheWay);
        profile = await harness.Profiles.GetAsync(profile.ProfileId, TestContext.Current.CancellationToken);
        Assert.Contains("555 0100", Find(profile, "Layout").Content);
        Assert.DoesNotContain("#7a1f1f", Find(profile, "site-design").Resource.Content);
        Assert.Equal("marquee", profile.StarterDesign.Name);
    }

    [Fact]
    public async Task Apply_AnotherDesign_TakesOutWhatOnlyTheFirstOneHas()
    {
        // Arrange
        await using var harness = await ThemeDesignHarness.CreateAsync();
        var provider = new Mock<IThemeStarterDesignProvider>();
        provider.Setup(service => service.GetDesignsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new ThemeStarterDesign { Name = "one", DisplayName = "One", Templates = { ["Menu"] = "<ul></ul>", ["Widget__Hero"] = "<p></p>", ["Widget__Band"] = "<p></p>" } },
            new ThemeStarterDesign { Name = "two", DisplayName = "Two", Templates = { ["Menu"] = "<ol></ol>" } },
        ]);
        harness.DesignProvider = provider.Object;
        harness.SignInWith(ThemeDesignHarness.Everything);
        var (first, _) = await harness.StarterDesigns.ApplyAsync(new() { DesignName = "one", NewProfileName = "New" }, TestContext.Current.CancellationToken);
        await harness.CommitAsync();
        await harness.SaveTemplateAsync("Widget__Band", "<p>Mine</p>", first.Id);
        await harness.CommitAsync();

        // Act
        var (result, plan) = await harness.StarterDesigns.ApplyAsync(new() { DesignName = "two", ProfileId = first.Id, ReplaceExisting = false }, TestContext.Current.CancellationToken);
        await harness.CommitAsync();

        // Assert
        Assert.Empty(result.Errors);
        Assert.Equal(["Widget__Band"], plan.InTheWay);
        Assert.Equal(["Menu", "Widget__Band"], (await harness.Profiles.GetAsync(first.Id, TestContext.Current.CancellationToken)).Items.Select(item => item.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Apply_WithAValueThatIsWrong_AddsNoProfile()
    {
        // Arrange
        await using var harness = await ThemeDesignHarness.CreateAsync();

        // Act
        var (result, _) = await harness.StarterDesigns.ApplyAsync(new() { DesignName = "hearth", NewProfileName = "Cafe", Settings = Values(("heroLink", "javascript:alert(1)")) }, TestContext.Current.CancellationToken);
        await harness.CommitAsync();

        // Assert: a person reads the label of the field.
        Assert.StartsWith("Address of the main button takes", Assert.Single(result.Errors), StringComparison.Ordinal);
        Assert.Single(await harness.Profiles.ListAsync(cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Apply_WhenAFileIsRefused_LeavesNoProfileBehind()
    {
        // Arrange
        await using var harness = await ThemeDesignHarness.CreateAsync();
        var provider = new Mock<IThemeStarterDesignProvider>();
        provider.Setup(service => service.GetDesignsAsync(It.IsAny<CancellationToken>())).ReturnsAsync([new ThemeStarterDesign { Name = "broken", DisplayName = "Broken", Templates = { ["Layout"] = "<html></html>" } }]);
        harness.DesignProvider = provider.Object;
        harness.SignInWith(ThemeDesignHarness.Everything);

        // Act
        var (result, _) = await harness.StarterDesigns.ApplyAsync(new() { DesignName = "broken", NewProfileName = "Cafe" }, TestContext.Current.CancellationToken);
        await harness.CommitAsync();

        // Assert
        Assert.NotEmpty(result.Errors);
        Assert.Single(await harness.Profiles.ListAsync(cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Apply_WithoutThePermissionForAllOfIt_IsRefused()
    {
        // Arrange
        await using var harness = await ThemeDesignHarness.CreateAsync();
        harness.SignInWith([ThemeDesignerPermissions.ManageTemplates]);

        // Act
        var (result, _) = await harness.StarterDesigns.ApplyAsync(new() { DesignName = "hearth", ProfileId = harness.ProfileId }, TestContext.Current.CancellationToken);

        // Assert
        Assert.NotEmpty(result.Errors);
        Assert.False(await harness.StarterDesigns.CanApplyAsync(TestContext.Current.CancellationToken));
        Assert.Empty((await harness.Store.FindAsync(harness.ProfileId, TestContext.Current.CancellationToken)).Items);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    [InlineData("standard")]
    public async Task Plan_WithANameThatCannotBe_SaysSoWithEverythingElse(string name)
    {
        // Arrange
        await using var harness = await ThemeDesignHarness.CreateAsync();
        await harness.Profiles.CreateAsync("Standard", null, TestContext.Current.CancellationToken);
        await harness.CommitAsync();

        // Act
        var plan = await harness.StarterDesigns.PlanAsync(new() { DesignName = "hearth", NewProfileName = name, Settings = Values(("accent", "red")) }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(2, plan.Errors.Count);
        Assert.Contains("red", plan.Errors[1]);
        Assert.NotEmpty(plan.Settings.Values);
    }

    [Fact]
    public async Task Apply_Again_LeavesOutASectionWhoseTypeIsGone()
    {
        // Arrange
        await using var harness = await ThemeDesignHarness.CreateAsync();
        var profile = await ApplyNewAsync(harness);
        Assert.NotEmpty(profile.StarterDesign.Settings.Sections);
        harness.SectionSource.Setup(source => source.ListTypesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new Dictionary<string, string>());

        // Act
        var (result, plan) = await harness.StarterDesigns.ApplyAsync(new() { DesignName = "hearth", ProfileId = profile.ProfileId, Settings = Values(("accent", "#7a1f1f")) }, TestContext.Current.CancellationToken);
        var (asked, _) = await harness.StarterDesigns.ApplyAsync(new() { DesignName = "hearth", ProfileId = profile.ProfileId, Settings = new() { Sections = [new() { ContentType = "Drink" }] } }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(result.Errors);
        Assert.Contains(plan.Notes, note => note.Contains("Drink", StringComparison.Ordinal));
        Assert.Empty(plan.Settings.Sections);
        Assert.Contains("Drink", Assert.Single(asked.Errors));
    }

    [Fact]
    public async Task Restore_BringsBackTheValuesTheVersionHad_SoTheDesignCanBeAppliedAgain()
    {
        // Arrange
        await using var harness = await ThemeDesignHarness.CreateAsync();
        var profile = await ApplyNewAsync(harness);
        Assert.Empty((await harness.Publisher.PublishAsync(profile.ProfileId, cancellationToken: TestContext.Current.CancellationToken)).Errors);
        await harness.CommitAsync();
        var first = (await harness.Profiles.GetAsync(profile.ProfileId, TestContext.Current.CancellationToken)).LastPublishedVersionId;
        var before = profile.StarterDesign.Settings.Values["accent"];
        await harness.StarterDesigns.ApplyAsync(new() { DesignName = "hearth", ProfileId = profile.ProfileId, Settings = Values(("accent", "#123456")) }, TestContext.Current.CancellationToken);
        await harness.CommitAsync();

        // Act
        Assert.Empty((await harness.Publisher.RestoreAsync(first, publish: false, cancellationToken: TestContext.Current.CancellationToken)).Errors);
        await harness.CommitAsync();
        var restored = await harness.Profiles.GetAsync(profile.ProfileId, TestContext.Current.CancellationToken);
        var (_, plan) = await harness.StarterDesigns.ApplyAsync(new() { DesignName = "hearth", ProfileId = profile.ProfileId, Settings = Values(("phone", "555 0100")) }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(before, restored.StarterDesign.Settings.Values["accent"]);
        Assert.Empty(plan.InTheWay);
    }

    // A section that would show less than the person expects says why.
    [Theory]
    [InlineData(null, false, 3, 3, 0, "no field for a date")]
    [InlineData("DateTime", true, 3, 2, 0, "can't be read in 2 of 3 items")]
    [InlineData("Starts", false, 3, 1, 0, "have no date in Starts")]
    [InlineData("Starts", false, 3, 0, 3, "is over")]
    [InlineData("Starts", false, 3, 0, 1, null)]
    [InlineData("DateTime", true, 0, 0, 0, null)]
    public async Task Plan_WithASectionOfWhatComesNext_SaysWhatItsDatesLack(string field, bool isText, int items, int undated, int over, string expected)
    {
        // Arrange
        await using var harness = await ThemeDesignHarness.CreateAsync();
        harness.SectionSource.Setup(service => service.ReadDatesAsync("Gig", It.IsAny<CancellationToken>())).ReturnsAsync(new StarterDesignDates(field, isText, items, undated, over));
        var settings = new ThemeStarterDesignSettings { Sections = [new() { ContentType = "Gig", Show = ThemeStarterDesignSectionOrder.Upcoming }] };

        // Act
        var plan = await harness.StarterDesigns.PlanAsync(new() { DesignName = "hearth", NewProfileName = "Club", Settings = settings }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(plan.Errors);

        if (expected is null)
        {
            Assert.DoesNotContain(plan.Notes, note => note.Contains("Gig", StringComparison.Ordinal));
        }
        else
        {
            Assert.Contains(expected, Assert.Single(plan.Notes, note => note.Contains("Gig", StringComparison.Ordinal)), StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("hearth", null, "var(--sd-page)", "var(--sd-text)")]
    [InlineData("hearth", "true", "var(--sd-band)", "var(--sd-on-band)")]
    [InlineData("meridian", null, "var(--sd-band)", "var(--sd-on-band)")]
    [InlineData("meridian", "false", "var(--sd-page)", "var(--sd-text)")]
    public async Task Apply_GivesTheHeaderAColor_AndTheOneThatIsReadOnIt(string design, string headerBand, string background, string text)
    {
        // Arrange
        await using var harness = await ThemeDesignHarness.CreateAsync();

        // Act
        var (result, _) = await harness.StarterDesigns.ApplyAsync(new() { DesignName = design, NewProfileName = "Cafe", Settings = headerBand is null ? new() : Values(("headerBand", headerBand)) }, TestContext.Current.CancellationToken);
        await harness.CommitAsync();

        // Assert
        Assert.Empty(result.Errors);
        var stylesheet = Find(await harness.Profiles.GetAsync(result.Id, TestContext.Current.CancellationToken), "site-design").Resource.Content;
        Assert.Contains($"--sd-header: {background};", stylesheet, StringComparison.Ordinal);
        Assert.Contains($"--sd-on-header: {text};", stylesheet, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Plan_ChangesNothing_AndSaysWhatItChose()
    {
        // Arrange
        await using var harness = await ThemeDesignHarness.CreateAsync();
        harness.SectionSource.Setup(service => service.CountWidgetsAsync("Footer", It.IsAny<CancellationToken>())).ReturnsAsync(2);

        // Act
        var plan = await harness.StarterDesigns.PlanAsync(new() { DesignName = "hearth", ProfileId = harness.ProfileId, NamesParameters = true }, TestContext.Current.CancellationToken);
        var forAPerson = await harness.StarterDesigns.PlanAsync(new() { DesignName = "hearth", ProfileId = harness.ProfileId }, TestContext.Current.CancellationToken);

        // Assert
        Assert.DoesNotContain(forAPerson.Notes, note => note.Contains("footerWidgets", StringComparison.Ordinal));
        Assert.Contains(forAPerson.Notes, note => note.Contains("Show the widgets in the Footer zone", StringComparison.Ordinal));
        Assert.Empty(plan.Errors);
        Assert.Contains(plan.Notes, note => note.Contains("Drink", StringComparison.Ordinal));
        Assert.Contains(plan.Notes, note => note.Contains("footerWidgets", StringComparison.Ordinal));
        Assert.NotEmpty(plan.Changes);
        Assert.Empty((await harness.Profiles.GetAsync(harness.ProfileId, TestContext.Current.CancellationToken)).Items);
        Assert.Contains("marquee", Assert.Single((await harness.StarterDesigns.PlanAsync(new() { DesignName = "nothing" }, TestContext.Current.CancellationToken)).Errors));
    }

    [Fact]
    public async Task Apply_OnASiteWithoutContent_StillWorks()
    {
        // Arrange
        await using var harness = await ThemeDesignHarness.CreateAsync();
        harness.HasContents = false;
        harness.SignInWith(ThemeDesignHarness.Everything);

        // Act and assert
        Assert.DoesNotContain("content_cards", Find(await ApplyNewAsync(harness), "Content").Content);
    }

    // A profile that is copied, exported or restored can still be changed by the design it came from.
    [Fact]
    public async Task Duplicate_KeepsTheDesign()
    {
        // Arrange
        await using var harness = await ThemeDesignHarness.CreateAsync();
        var profile = await ApplyNewAsync(harness);

        // Act
        var copy = await harness.Profiles.DuplicateAsync(profile.ProfileId, "Copy", null, TestContext.Current.CancellationToken);
        await harness.CommitAsync();
        var plan = await harness.StarterDesigns.PlanAsync(new() { DesignName = "hearth", ProfileId = copy.Id, Settings = Values(("phone", "555 0100")) }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(plan.InTheWay);
        Assert.NotEmpty(plan.Changes);
    }

    [Theory]
    [InlineData("Content__Blog", "Content", true)]
    [InlineData("Content_Summary__BlogPost", "Content_Summary", true)]
    [InlineData("Content_Summary__BlogPost", "Content", false)]
    [InlineData("Content_SummaryAdmin", "Content_Summary", false)]
    [InlineData("Blog__ListPart", "ListPart", true)]
    [InlineData("ListPart__Blog", "ListPart", false)]
    [InlineData("MenuItem__MainMenu", "MenuItem", true)]
    [InlineData("MenuItemLink__LinkMenuItem", "MenuItem", false)]
    [InlineData("Layout__HomePage", "Layout", false)]
    public void IsMoreSpecific_KnowsWhichTemplatesDrawTheSame(string other, string name, bool expected)
        => Assert.Equal(expected, ThemeStarterDesignManager.IsMoreSpecific(other, name));

    private static async Task<ThemeProfile> ApplyNewAsync(ThemeDesignHarness harness, ThemeStarterDesignSettings settings = null, bool? keepSiteTemplates = null)
    {
        var (result, _) = await harness.StarterDesigns.ApplyAsync(new() { DesignName = "hearth", NewProfileName = "Cafe", Settings = settings ?? new(), KeepSiteTemplates = keepSiteTemplates });

        Assert.Empty(result.Errors);
        await harness.CommitAsync();

        return await harness.Profiles.GetAsync(result.Id);
    }

    private static ThemeProfileItem Find(ThemeProfile profile, string name)
        => profile.Items.FirstOrDefault(item => string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase));

    private static ThemeStarterDesignSettings Values(params (string Name, string Value)[] values)
        => new() { Values = values.ToDictionary(value => value.Name, value => value.Value, StringComparer.OrdinalIgnoreCase) };
}
