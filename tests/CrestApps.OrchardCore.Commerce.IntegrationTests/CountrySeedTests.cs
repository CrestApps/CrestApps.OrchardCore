using System.Net;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Addresses;
using CrestApps.OrchardCore.Products.Core;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Locking.Distributed;
using OrchardCore.Title.Models;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// The Address Countries feature fills the site's countries once its own tables and those of every feature enabled with
/// it exist, so enabling features together always works (#1783).
/// </summary>
public sealed class CountrySeedTests : IClassFixture<CountrySeedFixture>
{
    private readonly CountrySeedFixture _fixture;

    public CountrySeedTests(CountrySeedFixture fixture)
    {
        _fixture = fixture;
        _fixture.ResetHandlers();
    }

    [Fact]
    public async Task EnablingCountriesWithOtherFeatures_KeepsTheSiteWorking_AndSeedsEveryCountryOnce()
    {
        // Arrange and act: the features of #1783, in one step.
        var tenant = await _fixture.Host.CreateTenantAsync(
            OrchardTestHost.BlankRecipe,
            AddressConstants.Feature.Countries,
            ProductConstants.Feature.Bundles,
            "OrchardCore.Workflows",
            "OrchardCore.Sitemaps");

        // Assert: signing in and the pages of the features enabled together answer.
        using var http = await _fixture.Host.CreateClientAsync(tenant.BaseAddress, TestSiteLogin.UserName, cancellationToken: TestContext.Current.CancellationToken);

        foreach (var path in new[] { "Admin/Workflows/Types", "Admin/Sitemaps/List", "Admin/Contents/ContentItems/Country" })
        {
            using var page = await http.GetAsync(path, TestContext.Current.CancellationToken);

            Assert.True(page.StatusCode == HttpStatusCode.OK, $"{path} answered {(int)page.StatusCode}.");
        }

        // The countries are there at once.
        var countries = await _fixture.GetCountryItemsAsync(tenant);

        Assert.Equal(
            CountryProvider.GetCountries().Select(country => (country.Code, country.Name)).Order(),
            countries.Select(country => (country.GetCountryCode(), country.DisplayText)).Order());
        Assert.All(countries, country => Assert.Equal(country.DisplayText, country.GetOrCreate<TitlePart>().Title));

        // The background task finds nothing left to do.
        await _fixture.RunStepsAsync(tenant);

        Assert.Equal(countries.Count, (await _fixture.GetCountryItemsAsync(tenant)).Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AHandlerThatFailsForEveryCountry_IsCalledForOneCountryARun(bool beforeSaving)
    {
        // Arrange and act: the handler fails while a recipe enables the feature, and in the background.
        var tenant = await CreateTenantWhoseSeedFailsAsync(beforeSaving);
        await RunStepsAsync(tenant, 3);

        // Assert
        Assert.Equal(AllCodes().Take(4), _fixture.HandledCountries);
        Assert.Equal(4, _fixture.SeedErrors.Count);
        Assert.Empty(await _fixture.GetCountryItemsAsync(tenant));

        // Act: the handler works again.
        _fixture.ResetHandlers();
        await _fixture.RunStepsAsync(tenant);

        // Assert
        Assert.Equal(AllCodes().Order(), await GetCodesAsync(tenant));
    }

    [Fact]
    public async Task ACountryThatKeepsFailing_DoesNotHoldUpTheOthers_OrBringRefusedAndRemovedOnesBack()
    {
        // Arrange
        _fixture.CreatingCountry = (context, _) =>
        {
            context.Cancel = context.ContentItem.GetCountryCode() == "KP";

            return Task.CompletedTask;
        };
        _fixture.CreatedCountry = (context, session) => context.ContentItem.GetCountryCode() == "DE"
            ? CountrySeedFixture.FailAsync(session)
            : Task.CompletedTask;
        var tenant = await _fixture.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, AddressConstants.Feature.Countries);

        // Act: the next run seeds the countries after Germany, and the one after it tries only Germany.
        await _fixture.RunStepsAsync(tenant);
        Assert.Equal(AllCodes().Except(["DE", "KP"]).Order(), await GetCodesAsync(tenant));

        await RemoveCountryAsync(tenant, "FR");
        _fixture.HandledCountries.Clear();
        await RunStepsAsync(tenant, 8);

        // Assert: Germany is tried again in the runs 1, 3 and 7, less and less often.
        Assert.Equal(["DE", "DE", "DE"], _fixture.HandledCountries);
        Assert.Equal(AllCodes().Except(["DE", "FR", "KP"]).Order(), await GetCodesAsync(tenant));
        Assert.Equal(AllCodes().Except(["FR", "KP"]).Order(), await GetOfferedCodesAsync(tenant));
    }

    [Fact]
    public async Task AHandlerThatCommits_DoesNotStopTheSeed()
    {
        // Arrange: a workflow with a 'Commit Transaction' task does this.
        _fixture.CreatedCountry = (_, session) => session.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var tenant = await _fixture.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, AddressConstants.Feature.Countries);

        // Assert
        Assert.Equal(AllCodes().Order(), await GetCodesAsync(tenant));
        Assert.Equal(AllCodes(), _fixture.HandledCountries);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WorkAHandlerLeftForLaterThatFails_DoesNotStopTheSeed(bool timesOut)
    {
        // Arrange: the country is saved already when this runs. A request that times out throws a TaskCanceledException.
        _fixture.CreatedCountry = (_, _) =>
        {
            ShellScope.RegisterBeforeDispose(_ => throw (timesOut ? new TaskCanceledException() : new InvalidOperationException()));

            return Task.CompletedTask;
        };

        // Act
        var tenant = await _fixture.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, AddressConstants.Feature.Countries);

        // Assert
        Assert.Equal(AllCodes().Order(), await GetCodesAsync(tenant));
        Assert.Equal(AllCodes(), _fixture.HandledCountries);
    }

    [Fact]
    public async Task ASlowSeed_LetsTheTenantStart_AndGoesOnInTheBackground()
    {
        // Arrange: a handler takes 6 seconds a country, and a run at most 10 or so.
        _fixture.CreatedCountry = (_, _) =>
        {
            _fixture.Time.Advance(TimeSpan.FromSeconds(6));

            return Task.CompletedTask;
        };

        // Act
        var tenant = await _fixture.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, AddressConstants.Feature.Countries);
        var codes = await GetCodesAsync(tenant);
        _fixture.CreatedCountry = null;

        // Assert
        Assert.Equal(AllCodes().Take(2).Order(), codes);
        Assert.Equal(AllCodes().Order(), await GetOfferedCodesAsync(tenant));

        await _fixture.RunStepsAsync(tenant);

        Assert.Equal(AllCodes().Order(), await GetCodesAsync(tenant));
    }

    [Fact]
    public async Task ASeedTheSiteStoppedHalfWay_AddsNoSecondCountry_WhenItRunsAgain()
    {
        // Arrange: the site shuts down while the third country is saved, so nothing tells which countries are done.
        var tenant = await CreateTenantWhoseSeedFailsAsync();
        _fixture.ResetHandlers();
        using var stopping = new CancellationTokenSource();
        _fixture.CreatedCountry = async (_, _) =>
        {
            if (_fixture.HandledCountries.Count == 3)
            {
                await stopping.CancelAsync();
            }
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _fixture.RunStepsUntilStoppedAsync(tenant, stopping.Token));

        var before = await _fixture.GetCountryItemsAsync(tenant);
        Assert.Equal(2, before.Count);
        _fixture.ResetHandlers();

        // Act
        await _fixture.RunStepsAsync(tenant);

        // Assert: the two countries of the first run are the same items, and no handler was called for them again.
        var after = await _fixture.GetCountryItemsAsync(tenant);

        Assert.Equal(AllCodes().Order(), after.Select(country => country.GetCountryCode()).Order());
        Assert.Subset(after.Select(country => country.ContentItemId).ToHashSet(), before.Select(country => country.ContentItemId).ToHashSet());
        Assert.Empty(_fixture.HandledCountries.Intersect(before.Select(country => country.GetCountryCode())));
    }

    [Fact]
    public async Task ACountryAddedBeforeTheSeed_IsKept_AndTheSiteOffersTheWholeListMeanwhile()
    {
        // Arrange
        var tenant = await CreateTenantWhoseSeedFailsAsync();
        _fixture.ResetHandlers();
        await _fixture.Host.InTenantAsync(tenant.Name, services => CreateCountryAsync(services, "us", "The States"));

        // The site keeps versions of its countries, and an administrator gives two of them a wrong code at first. That leaves
        // old versions with the codes of Germany and Finland, which are still to be seeded.
        await _fixture.Host.InTenantAsync(tenant.Name, services => services.GetRequiredService<IContentDefinitionManager>()
            .AlterTypeDefinitionAsync(AddressConstants.Country, type => type.Versionable()));
        await AddCountryWithAWrongCodeAsync(tenant, "Denmark", wrongCode: "DE", code: "DK");
        await AddCountryWithAWrongCodeAsync(tenant, "Norway", wrongCode: "FI", code: "NO");

        // Someone has not published Iraq yet.
        await _fixture.Host.InTenantAsync(tenant.Name, services => CreateCountryAsync(services, "IQ", "Iraq", VersionOptions.Draft));

        // The site had these three, and doesn't serve them any more.
        await _fixture.Host.InTenantAsync(tenant.Name, services => CreateCountryAsync(services, "CU", "Cuba"));
        await _fixture.Host.InTenantAsync(tenant.Name, services => CreateCountryAsync(services, "IR", "Iran"));
        await RemoveCountryAsync(tenant, "CU");
        await RemoveCountryAsync(tenant, "NO");
        await UnpublishCountryAsync(tenant, "IR");

        // Act
        var meanwhile = await _fixture.GetOfferedCountriesAsync(tenant);
        await _fixture.RunStepsAsync(tenant);
        var seeded = await _fixture.GetOfferedCountriesAsync(tenant);

        // Assert
        var expected = CountryProvider.GetCountries()
            .Where(country => country.Code is not ("CU" or "IQ" or "IR" or "NO"))
            .Select(country => (country.Code, Name: country.Code == "US" ? "The States" : country.Name))
            .Order();

        Assert.Equal(expected, meanwhile.Select(country => (country.Code, country.Name)).Order());
        Assert.Equal(expected, seeded.Select(country => (country.Code, country.Name)).Order());
        Assert.Single(await _fixture.GetCountryItemsAsync(tenant), country => string.Equals(country.GetCountryCode(), "US", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ACountryTheSiteRefusesOrRemoves_StaysAway()
    {
        // Arrange: a content handler of the site refuses one country and removes another one.
        _fixture.CreatingCountry = (context, _) =>
        {
            context.Cancel = context.ContentItem.GetCountryCode() == "JP";

            return Task.CompletedTask;
        };
        _fixture.CreatedCountry = (context, _) =>
        {
            if (context.ContentItem.GetCountryCode() == "KP")
            {
                // What removing a content item stores.
                context.ContentItem.Published = false;
                context.ContentItem.Latest = false;
            }

            return Task.CompletedTask;
        };
        var tenant = await _fixture.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, AddressConstants.Feature.Countries);

        // Act: an administrator removes a third one.
        await RemoveCountryAsync(tenant, "FR");
        await _fixture.RunStepsAsync(tenant);

        // Assert
        var expected = AllCodes().Except(["JP", "KP", "FR"]).Order();

        Assert.Equal(expected, await GetCodesAsync(tenant));
        Assert.Equal(expected, await GetOfferedCodesAsync(tenant));
    }

    [Fact]
    public async Task ACountryTheSiteRemovedBeforeTheSeed_IsNotOffered_WhenItHasNoOther()
    {
        // Arrange
        var tenant = await CreateTenantWhoseSeedFailsAsync();
        _fixture.ResetHandlers();
        await _fixture.Host.InTenantAsync(tenant.Name, services => CreateCountryAsync(services, "CU", "Cuba"));
        await RemoveCountryAsync(tenant, "CU");

        // Act
        var offered = await _fixture.GetOfferedCountriesAsync(tenant);

        // Assert
        Assert.Equal(AllCodes().Except(["CU"]).Order(), offered.Select(country => country.Code).Order());
    }

    [Fact]
    public async Task OnceSeeded_TheSiteOffersExactlyItsOwnCountries_AndTheWholeListWhenNoneIsLeft()
    {
        // Arrange: the site refuses all countries but three, which makes the seed short. It has done its work after this.
        _fixture.CreatingCountry = (context, _) =>
        {
            context.Cancel = context.ContentItem.GetCountryCode() is not ("DE" or "FR" or "JP");

            return Task.CompletedTask;
        };
        var tenant = await _fixture.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, AddressConstants.Feature.Countries);

        Assert.Equal(["DE", "FR", "JP"], await GetOfferedCodesAsync(tenant));

        // Act and assert: an administrator unpublishes and removes them, one after the other.
        await UnpublishCountryAsync(tenant, "DE");
        Assert.Equal(["FR", "JP"], await GetOfferedCodesAsync(tenant));

        await RemoveCountryAsync(tenant, "FR");
        Assert.Equal(["JP"], await GetOfferedCodesAsync(tenant));

        // Without any country no address could be entered, so the site offers the ISO list.
        await UnpublishCountryAsync(tenant, "JP");
        Assert.Equal(AllCodes().Order(), await GetOfferedCodesAsync(tenant));

        // The background task doesn't bring the site's own back.
        await _fixture.RunStepsAsync(tenant);
        Assert.Empty(await _fixture.GetCountryItemsAsync(tenant));
    }

    [Fact]
    public async Task ASiteThatRefusesEveryCountry_OffersTheWholeList()
    {
        // Arrange
        _fixture.CreatingCountry = (context, _) =>
        {
            context.Cancel = true;

            return Task.CompletedTask;
        };

        // Act
        var tenant = await _fixture.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, AddressConstants.Feature.Countries);

        // Assert: the seed is done, because it asked for every country once and doesn't ask again.
        await _fixture.RunStepsAsync(tenant);

        Assert.Equal(AllCodes(), _fixture.HandledCountries);
        Assert.Empty(await _fixture.GetCountryItemsAsync(tenant));
        Assert.Equal(AllCodes().Order(), await GetOfferedCodesAsync(tenant));
    }

    [Fact]
    public async Task WhileTheSeedIsPending_ASiteWithoutCountriesOffersTheWholeList()
    {
        // Arrange and act
        var tenant = await CreateTenantWhoseSeedFailsAsync();

        // Assert
        Assert.Empty(await _fixture.GetCountryItemsAsync(tenant));
        Assert.Equal(AllCodes().Order(), await GetOfferedCodesAsync(tenant));
    }

    [Fact]
    public async Task WhileTheSeedIsPending_ASiteWithNoCountryLeftToOffer_OffersTheWholeList()
    {
        // Arrange: the site refuses all countries but Germany, which keeps failing. An administrator adds it as a draft.
        _fixture.CreatingCountry = (context, _) =>
        {
            context.Cancel = context.ContentItem.GetCountryCode() != "DE";

            return Task.CompletedTask;
        };
        _fixture.CreatedCountry = (_, session) => CountrySeedFixture.FailAsync(session);
        var tenant = await _fixture.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, AddressConstants.Feature.Countries);
        await _fixture.RunStepsAsync(tenant);
        Assert.Equal(["DE"], await GetOfferedCodesAsync(tenant));
        _fixture.ResetHandlers();

        // Act
        await _fixture.Host.InTenantAsync(tenant.Name, services => CreateCountryAsync(services, "DE", "Germany", VersionOptions.Draft));

        // Assert
        Assert.Equal(AllCodes().Order(), await GetOfferedCodesAsync(tenant));
    }

    [Fact]
    public async Task ACountryAddedWhileItIsSeeded_IsTheOneThatStays()
    {
        // Arrange: an administrator saves Germany while the seed is creating it, and Zimbabwe before it gets there. Another
        // one adds Zambia and removes it again.
        var tenant = await CreateTenantWhoseSeedFailsAsync();
        _fixture.ResetHandlers();
        var added = false;
        _fixture.CreatedCountry = async (context, _) =>
        {
            if (!added && context.ContentItem.GetCountryCode() == "DE")
            {
                added = true;
                await _fixture.Host.InTenantAsync(tenant.Name, services => CreateCountryAsync(services, "DE", "Deutschland"));
                await _fixture.Host.InTenantAsync(tenant.Name, services => CreateCountryAsync(services, "ZW", "Zimbabwe"));
                await _fixture.Host.InTenantAsync(tenant.Name, services => CreateCountryAsync(services, "ZM", "Zambia"));
                await RemoveCountryAsync(tenant, "ZM");
            }
        };

        // Act
        await _fixture.RunStepsAsync(tenant);

        // Assert
        Assert.True(added);
        Assert.Equal(AllCodes().Except(["ZM"]).Order(), await GetCodesAsync(tenant));
        Assert.Equal("Deutschland", Assert.Single(await _fixture.GetOfferedCountriesAsync(tenant), country => country.Code == "DE").Name);

        // The site's handlers heard of Zimbabwe from the administrator only.
        Assert.Single(_fixture.HandledCountries, code => code == "ZW");
    }

    [Fact]
    public async Task TurningTheFeatureOffDuringTheSeed_LeavesNoCountryTheSiteDoesNotKnow()
    {
        // Arrange: an administrator turns the feature off while the seed is creating the first country.
        var tenant = await CreateTenantWhoseSeedFailsAsync();
        _fixture.ResetHandlers();
        _fixture.CreatedCountry = async (_, _) =>
        {
            _fixture.CreatedCountry = null;
            await _fixture.Host.InTenantAsync(tenant.Name, async services =>
            {
                var features = services.GetRequiredService<IShellFeaturesManager>();
                var enabled = await features.GetEnabledFeaturesAsync();
                await features.DisableFeaturesAsync(enabled.Where(feature => feature.Id == AddressConstants.Feature.Countries), force: true);
            });
        };

        // Act: it is turned on again later.
        await _fixture.RunStepsAsync(tenant);
        await _fixture.Host.EnableFeaturesAsync(tenant.Name, AddressConstants.Feature.Countries);
        await RunStepsAsync(tenant, 2);

        // Assert: only the country that failed before all this went last. The one the seed stopped at kept its place, and
        // turning the feature off is no error.
        Assert.Equal(AllCodes().Order(), await GetCodesAsync(tenant));
        Assert.Equal([.. AllCodes().Skip(1), AllCodes().First()], _fixture.HandledCountries);
        Assert.Empty(_fixture.SeedErrors);
    }

    [Fact]
    public async Task ASeedAnotherProcessIsRunning_IsNotRunTwice()
    {
        // Arrange: another process holds the seed's lock.
        var tenant = await CreateTenantWhoseSeedFailsAsync();
        _fixture.ResetHandlers();

        // Act
        await _fixture.Host.InTenantAsync(tenant.Name, async services =>
        {
            var (locker, locked) = await services.GetRequiredService<IDistributedLock>().TryAcquireLockAsync("ADDRESSES_COUNTRY_SEED", TimeSpan.FromSeconds(1));
            Assert.True(locked);

            await using (locker)
            {
                await _fixture.RunStepsAsync(tenant);
            }
        });

        // Assert: this run left the countries to the other process, and the next one checks that they are there.
        Assert.Empty(_fixture.HandledCountries);

        await _fixture.RunStepsAsync(tenant);

        Assert.Equal(AllCodes().Order(), await GetCodesAsync(tenant));
    }

    private static IEnumerable<string> AllCodes()
        => CountryProvider.GetCountries().Select(country => country.Code);

    private async Task<List<string>> GetCodesAsync(TestTenant tenant)
        => (await _fixture.GetCountryItemsAsync(tenant)).Select(country => country.GetCountryCode()).Order().ToList();

    private async Task<List<string>> GetOfferedCodesAsync(TestTenant tenant)
        => (await _fixture.GetOfferedCountriesAsync(tenant)).Select(country => country.Code).Order().ToList();

    private async Task<TestTenant> CreateTenantWhoseSeedFailsAsync(bool beforeSaving = false)
    {
        var tenant = await _fixture.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe);

        if (beforeSaving)
        {
            _fixture.CreatingCountry = (_, session) => CountrySeedFixture.FailAsync(session);
        }
        else
        {
            _fixture.CreatedCountry = (_, session) => CountrySeedFixture.FailAsync(session);
        }

        await _fixture.Host.RunRecipeAsync(tenant.Name, new JsonObject
        {
            ["name"] = "Countries",
            ["steps"] = new JsonArray(new JsonObject
            {
                ["name"] = "feature",
                ["enable"] = new JsonArray(AddressConstants.Feature.Countries),
            }),
        });

        // The feature's migration and the first seed run when the tenant is next used.
        await _fixture.Host.InTenantAsync(tenant.Name, _ => Task.CompletedTask);

        return tenant;
    }

    private async Task RunStepsAsync(TestTenant tenant, int times)
    {
        for (var run = 0; run < times; run++)
        {
            await _fixture.RunStepsAsync(tenant);
        }
    }

    private async Task RemoveCountryAsync(TestTenant tenant, string code)
    {
        var country = Assert.Single(await _fixture.GetCountryItemsAsync(tenant), country => country.GetCountryCode() == code);

        await _fixture.Host.InTenantAsync(tenant.Name, async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            await contentManager.RemoveAsync(await contentManager.GetAsync(country.ContentItemId));
        });
    }

    private async Task UnpublishCountryAsync(TestTenant tenant, string code)
    {
        var country = Assert.Single(await _fixture.GetCountryItemsAsync(tenant), country => country.GetCountryCode() == code);

        await _fixture.Host.InTenantAsync(tenant.Name, async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            await contentManager.UnpublishAsync(await contentManager.GetAsync(country.ContentItemId));
        });
    }

    private async Task AddCountryWithAWrongCodeAsync(TestTenant tenant, string name, string wrongCode, string code)
    {
        await _fixture.Host.InTenantAsync(tenant.Name, services => CreateCountryAsync(services, wrongCode, name));
        await _fixture.Host.InTenantAsync(tenant.Name, async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var country = (await _fixture.GetCountryItemsAsync(tenant)).Single(country => country.GetCountryCode() == wrongCode);
            var version = await contentManager.GetAsync(country.ContentItemId, VersionOptions.DraftRequired);
            version.SetCountryCode(code);
            await contentManager.UpdateAsync(version);
            await contentManager.PublishAsync(version);
        });
    }

    private static async Task CreateCountryAsync(IServiceProvider services, string code, string name, VersionOptions version = null)
    {
        var contentManager = services.GetRequiredService<IContentManager>();
        var country = await contentManager.NewAsync(AddressConstants.Country);

        country.DisplayText = name;
        country.Alter<TitlePart>(part => part.Title = name);
        country.SetCountryCode(code);

        await contentManager.CreateAsync(country, version ?? VersionOptions.Published);
    }
}
