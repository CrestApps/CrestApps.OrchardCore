using System.Net;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.ThemeDesigner;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using CrestApps.OrchardCore.ThemeDesigner.Storage;
using Microsoft.Extensions.DependencyInjection;
using YesSql;

namespace CrestApps.OrchardCore.SiteResources.IntegrationTests;

/// <summary>
/// The pages of the appearance profiles as a designer's browser asks for them: several at the same time, with forms that are
/// changed on the way, and with a profile that breaks the admin.
/// </summary>
public sealed class ThemeProfilePagesTests : IClassFixture<ThemeProfilePagesTests.Fixture>
{
    private readonly OrchardTestHost _host;

    public ThemeProfilePagesTests(Fixture fixture)
    {
        _host = fixture.Host;
    }

    // Opening a profile remembers it as the one the designer works on. That was saved in one document of all designers, and a
    // page that lost the race for it failed.
    [Fact]
    public async Task OpeningProfilesAtTheSameTime_AlwaysShowsThem()
    {
        // Arrange
        var tenant = await CreateSiteAsync();
        using var admin = await SignInAsync(tenant);
        var profiles = new List<string>();

        foreach (var name in new[] { "Standard", "Holiday", "Sale", "Night" })
        {
            profiles.Add(await ThemeProfilePages.AddProfileAsync(admin, name));
        }

        // Act
        var statuses = new List<HttpStatusCode>();

        for (var round = 0; round < 5; round++)
        {
            statuses.AddRange(await Task.WhenAll(profiles.Concat(profiles).Select(async profile =>
            {
                using var page = await admin.GetAsync(profile, TestContext.Current.CancellationToken);

                return page.StatusCode;
            })));
        }

        // Assert: the one that is opened last is the one the designer works on.
        Assert.All(statuses, status => Assert.Equal(HttpStatusCode.OK, status));
        await GetAsync(admin, profiles[2]);
        await _host.InTenantAsync(tenant.Name, async services =>
        {
            var state = Assert.Single(await services.GetRequiredService<ISession>().Query<ThemeDesignUserState>(collection: ThemeDesignerStorage.CollectionName).ListAsync(TestContext.Current.CancellationToken));

            Assert.EndsWith("/" + state.CurrentProfileId, profiles[2], StringComparison.Ordinal);
        });
    }

    // A stylesheet can hide every page of the admin. The one that takes the profile down again has to stay.
    [Fact]
    public async Task APublishedStylesheetThatHidesTheAdmin_IsNotOnThePagesThatManageTheProfiles()
    {
        // Arrange
        var tenant = await CreateSiteAsync();
        using var admin = await SignInAsync(tenant);
        var profile = await ThemeProfilePages.AddProfileAsync(admin, "Broken");
        await AddStylesheetAsync(admin, profile, "blank-admin", ("Target", "Admin"));

        // Act
        var review = await GetAsync(admin, profile + "/publish");
        await ThemeProfilePages.PublishAsync(admin, profile);

        // Assert
        Assert.Contains("data-appearance-publish-admin", review, StringComparison.Ordinal);
        Assert.Matches("<link[^>]*blank-admin", await GetAsync(admin, "Admin"));

        foreach (var address in new[] { ThemeProfilePages.List, profile + "/publish" })
        {
            Assert.DoesNotMatch("<link[^>]*blank-admin", await GetAsync(admin, address));
        }

        Assert.DoesNotContain("data-appearance-publish-changes", await GetAsync(admin, profile + "/publish"), StringComparison.Ordinal);
    }

    // Someone who is signed out comes back through the sign-in page, which is drawn with the admin's theme but is none of its
    // pages, so a stylesheet for every page hides it too.
    [Fact]
    public async Task APublishedStylesheetThatHidesEveryPage_IsNotOnTheSignInPageThatLeadsToTheProfiles()
    {
        // Arrange
        var tenant = await CreateSiteAsync();
        using var admin = await SignInAsync(tenant);
        var profile = await ThemeProfilePages.AddProfileAsync(admin, "Broken");
        await AddStylesheetAsync(admin, profile, "blank-site", ("Target", "Everywhere"));
        await ThemeProfilePages.PublishAsync(admin, profile);
        using var visitor = await _host.CreateClientAsync(tenant.BaseAddress, cancellationToken: TestContext.Current.CancellationToken);

        // Act
        using var refused = await visitor.GetAsync(ThemeProfilePages.List, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.Redirect, refused.StatusCode);
        Assert.Matches("<link[^>]*blank-site", await GetAsync(visitor, "Login"));
        Assert.DoesNotMatch("<link[^>]*blank-site", await GetAsync(visitor, refused.Headers.Location.PathAndQuery));
    }

    // 'Add stylesheet' had a choice of type, and so could save a script.
    [Fact]
    public async Task AddingAStylesheet_NeverSavesAScript()
    {
        // Arrange
        var tenant = await CreateSiteAsync();
        using var admin = await SignInAsync(tenant);
        var profile = await ThemeProfilePages.AddProfileAsync(admin, "Standard");

        // Act
        var page = await AddStylesheetAsync(admin, profile, "brand", ("Type", "Script"));

        // Assert
        Assert.DoesNotContain("Script (JavaScript)", page, StringComparison.Ordinal);
        await _host.InTenantAsync(tenant.Name, async services =>
        {
            var items = (await services.GetRequiredService<ThemeProfileStore>().FindAsync(profile[(profile.LastIndexOf('/') + 1)..], TestContext.Current.CancellationToken)).Items;

            Assert.Equal("Stylesheet", Assert.Single(items).Kind);
        });
    }

    private static async Task<string> AddStylesheetAsync(HttpClient admin, string profile, string name, params (string Name, string Value)[] values)
    {
        var page = await GetAsync(admin, profile + "/add/Stylesheet");
        var address = profile + "/add/Stylesheet";

        // The form posts to the page it is on, so it doesn't say where to.
        var (action, form) = TestForm.Read(page.Replace("<form method=\"post\" enctype", $"<form action=\"{address}\" method=\"post\" enctype", StringComparison.Ordinal), address);
        var fields = form.ToList();

        foreach (var (field, value) in values.Append(("Name", name)).Append(("Content", "body { display: none !important; }")))
        {
            foreach (var posted in fields.Where(entry => entry.Key == field || entry.Key.EndsWith("." + field, StringComparison.Ordinal)).ToArray())
            {
                fields.Remove(posted);
                fields.Add(KeyValuePair.Create(posted.Key, value));
            }
        }

        using var content = new FormUrlEncodedContent(fields);
        using var saved = await admin.PostAsync(action, content, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);

        return page;
    }

    private async Task<TestTenant> CreateSiteAsync()
        => await _host.CreateTenantAsync(OrchardTestHost.BlankRecipe, ThemeDesignerFeatures.ThemeDesigner);

    private async Task<HttpClient> SignInAsync(TestTenant tenant)
        => await _host.CreateClientAsync(tenant.BaseAddress, TestSiteLogin.UserName, cancellationToken: TestContext.Current.CancellationToken);

    private static async Task<string> GetAsync(HttpClient client, string address)
    {
        using var response = await client.GetAsync(address, TestContext.Current.CancellationToken);
        var page = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{address} answers {(int)response.StatusCode}.");

        return page;
    }

    /// <summary>
    /// A host that refuses a document someone else changed since it was read, as every site does.
    /// </summary>
    public sealed class Fixture : IAsyncLifetime
    {
        public OrchardTestHost Host { get; private set; }

        public async ValueTask InitializeAsync()
        {
            var options = new OrchardTestHostOptions
            {
                ApplicationAssembly = typeof(Fixture).Assembly,
                Name = "theme-profile-pages",
                RunBackgroundTasks = false,
            };

            options.Configuration["OrchardCore:OrchardCore_Documents:CheckConcurrency"] = bool.TrueString;

            Host = await OrchardTestHost.StartAsync(options);
        }

        public async ValueTask DisposeAsync()
        {
            if (Host is not null)
            {
                await Host.DisposeAsync();
            }
        }
    }
}
