using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.TenantHierarchy.Core.Models;
using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using CrestApps.OrchardCore.Testing;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using MimeKit;
using OrchardCore;
using OrchardCore.Entities;
using OrchardCore.Environment.Shell;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.TenantHierarchy.IntegrationTests;

/// <summary>
/// Invites the first administrator of a child tenant of a real parent, whose e-mails are kept in a folder, and follows the link.
/// The tests use a parent of their own.
/// </summary>
[Collection(TenantHierarchyCollection.Name)]
public sealed partial class ChildTenantAdministratorTests : IAsyncLifetime
{
    private const string Parent = "ownerparent";
    private const string NewPassword = "Chosen-by-me-1!";

    private static readonly HierarchyActor _actor = new(null, "Checkout");
    private static readonly SemaphoreSlim _parentLock = new(1, 1);
    private static bool _parentReady;

    private readonly TenantHierarchyFixture _fixture;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChildTenantAdministratorTests"/> class.
    /// </summary>
    /// <param name="fixture">The shared hierarchy.</param>
    public ChildTenantAdministratorTests(TenantHierarchyFixture fixture)
    {
        _fixture = fixture;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
    {
        await _parentLock.WaitAsync(Token);

        try
        {
            if (!_parentReady)
            {
                await CreateParentAsync();
                _parentReady = true;
            }
        }
        finally
        {
            _parentLock.Release();
        }
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
        => ValueTask.CompletedTask;

    [Fact]
    public async Task AnInvitedAdministrator_ChoosesAPasswordOnce_AndAdministersThatSiteOnly()
    {
        // Arrange
        var entry = await CreateChildAsync();
        var email = NewEmail();
        var invited = await EnsureInvitedAsync(entry, email);
        Assert.True(invited.Succeeded, invited.Error);
        var link = Assert.Single(FindLinks(email));
        using var browser = new TestBrowser(_fixture.Host.Port);

        // Act: a mail program that opens the link uses nothing up.
        using var opened = await browser.GetAsync(link);
        var different = await AcceptAsync(browser, link, NewPassword, NewPassword + "x");
        var weak = await AcceptAsync(browser, link, "a", "a");
        var accepted = await AcceptAsync(browser, link, NewPassword, NewPassword);
        using var admin = await browser.NavigateAsync($"http://{entry.Host}/Admin");
        using var again = await new TestBrowser(_fixture.Host.Port).GetAsync(link);

        // Assert
        var state = (await GetEntryAsync(entry)).Administrator;
        var events = await AuditTrailHelper.GetEventsAsync(_fixture.Host, Parent, entry.EntryId);

        Assert.Equal(HttpStatusCode.OK, opened.StatusCode);
        Assert.Equal("no-referrer", Assert.Single(opened.Headers.GetValues("Referrer-Policy")));
        Assert.Equal("noindex", Assert.Single(opened.Headers.GetValues("X-Robots-Tag")));
        Assert.True(opened.Headers.CacheControl.NoStore);
        Assert.Equal(HttpStatusCode.OK, different.StatusCode);
        Assert.Equal(HttpStatusCode.OK, weak.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, accepted.StatusCode);
        Assert.Equal(HttpStatusCode.OK, admin.StatusCode);
        Assert.Equal(new Uri($"http://{entry.Host}/Admin"), browser.LastHops[^1]);
        Assert.Equal(HttpStatusCode.NotFound, again.StatusCode);
        Assert.Equal(email, state.Email);
        Assert.NotNull(state.AcceptedUtc);
        Assert.Contains(events, item => item.Data?.Name == HierarchyAuditEventNames.AdministratorInvited);
        Assert.Contains(events, item => item.Data?.Name == HierarchyAuditEventNames.AdministratorAccepted);

        // The link is in the e-mail only.
        var secret = link[(link.LastIndexOf('.') + 1)..];
        Assert.DoesNotContain(secret, JsonSerializer.Serialize(await GetEntryAsync(entry)), StringComparison.Ordinal);
        Assert.DoesNotContain(events, item => item.Event.Properties.ToJsonString().Contains(secret, StringComparison.Ordinal));

        // An administrator of the child tenant, and nobody in the parent.
        Assert.True(await _fixture.Host.InTenantAsync(entry.TenantName, async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();

            return await users.IsInRoleAsync(await users.FindByEmailAsync(email), OrchardCoreConstants.Roles.Administrator);
        }));
        Assert.Null(await _fixture.Host.InTenantAsync(Parent, async services => await services.GetRequiredService<UserManager<IUser>>().FindByEmailAsync(email)));

        // An accepted invitation is not repeated.
        Assert.True((await EnsureInvitedAsync(entry, email)).Succeeded);
        Assert.Single(FindLinks(email));
    }

    [Fact]
    public async Task ANewInvitation_EndsTheEarlierOne_AndMovesTheAccountToTheNewAddress()
    {
        // Arrange
        var entry = await CreateChildAsync();
        var (wrong, right) = (NewEmail(), NewEmail());
        Assert.True((await EnsureInvitedAsync(entry, wrong)).Succeeded);

        // Act
        var resent = await _fixture.Host.InTenantAsync(Parent, services => services.GetRequiredService<ChildTenantAdministratorService>()
            .InviteAsync(entry.EntryId, new ChildAdministratorRequest(right, null), again: true, Token));

        // Assert
        using var browser = new TestBrowser(_fixture.Host.Port);
        using var old = await browser.GetAsync(Assert.Single(FindLinks(wrong)));
        using var current = await browser.GetAsync(Assert.Single(FindLinks(right)));
        var accounts = await _fixture.Host.InTenantAsync(entry.TenantName, async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();

            return (Wrong: await users.FindByEmailAsync(wrong), WrongName: await users.FindByNameAsync(wrong), Right: await users.FindByEmailAsync(right));
        });

        Assert.True(resent.Succeeded, resent.Error);
        Assert.Equal(HttpStatusCode.NotFound, old.StatusCode);
        Assert.Equal(HttpStatusCode.OK, current.StatusCode);
        Assert.Null(accounts.Wrong);
        Assert.Null(accounts.WrongName);
        Assert.NotNull(accounts.Right);
    }

    [Fact]
    public async Task AnInvitation_StopsWorking_WhenItEnds()
    {
        // Arrange
        var entry = await CreateChildAsync();
        var email = NewEmail();
        Assert.True((await EnsureInvitedAsync(entry, email)).Succeeded);
        await _fixture.Host.InTenantAsync(entry.TenantName, async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();
            var user = (User)await users.FindByEmailAsync(email);
            Assert.True(user.TryGet<SiteAdministratorInvitation>(out var invitation));
            Assert.InRange(invitation.ExpiresUtc, DateTime.UtcNow.AddDays(6.9), DateTime.UtcNow.AddDays(7));
            invitation.ExpiresUtc = DateTime.UtcNow.AddSeconds(-1);
            user.Put(invitation);
            await users.UpdateAsync(user);
        });
        using var browser = new TestBrowser(_fixture.Host.Port);
        var link = Assert.Single(FindLinks(email));

        // Act
        using var opened = await browser.GetAsync(link);
        var acceptance = await _fixture.Host.InTenantAsync(entry.TenantName, services => services.GetRequiredService<SiteAdministratorInvitations>()
            .AcceptAsync(link[(link.LastIndexOf('/') + 1)..], NewPassword));

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, opened.StatusCode);
        Assert.False(acceptance.Succeeded);
    }

    [Fact]
    public async Task ThePage_OfTheParent_InvitesAndNeverShowsTheLink()
    {
        // Arrange
        var entry = await CreateChildAsync();
        var email = NewEmail();
        var page = $"http://{Parent}.localhost/Admin/children/{entry.EntryId}/administrator";
        using var browser = new TestBrowser(_fixture.Host.Port);
        using var anonymous = await browser.GetAsync(page);
        await browser.SignInAsync($"http://{Parent}.localhost", "manager", _fixture.Password);

        // Act
        var token = await browser.GetAntiforgeryTokenAsync(page);
        using var sent = await browser.PostAsync(page, new Dictionary<string, string> { ["Name"] = "Pat", ["Email"] = email, ["__RequestVerificationToken"] = token });
        using var shown = await browser.GetAsync(page);
        var html = await shown.Content.ReadAsStringAsync(Token);

        // Assert
        var link = Assert.Single(FindLinks(email));

        Assert.NotEqual(HttpStatusCode.OK, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, sent.StatusCode);
        Assert.Contains(email, html, StringComparison.Ordinal);
        Assert.Contains("Send again", html, StringComparison.Ordinal);
        Assert.DoesNotContain(link[(link.LastIndexOf('.') + 1)..], html, StringComparison.Ordinal);
    }

    private static async Task<HttpResponseMessage> AcceptAsync(TestBrowser browser, string link, string password, string confirmation)
        => await browser.PostAsync(link, new Dictionary<string, string>
        {
            ["Password"] = password,
            ["PasswordConfirmation"] = confirmation,
            ["__RequestVerificationToken"] = await browser.GetAntiforgeryTokenAsync(link),
        });

    private Task<TenantHierarchyResult> EnsureInvitedAsync(ChildTenantEntry entry, string email)
        => _fixture.Host.InTenantAsync(Parent, services => services.GetRequiredService<IChildTenantProvisioner>()
            .EnsureAdministratorInvitedAsync(entry.EntryId, new ChildAdministratorRequest(email, "Pat"), _actor, Token));

    private Task<ChildTenantEntry> GetEntryAsync(ChildTenantEntry entry)
        => _fixture.Host.InTenantAsync(Parent, async services => (await services.GetRequiredService<ITenantHierarchyBroker>().GetChildAsync(entry.EntryId)).Entry);

    private List<string> FindLinks(string email)
        => [.. Directory.EnumerateFiles(Path.Combine(_fixture.Host.ContentRootPath, "Sites", Parent, "Emails", "outbox"), "*.eml")
            .Select(file => MimeMessage.Load(file, Token))
            .Where(message => message.To.Mailboxes.Any(mailbox => mailbox.Address == email))
            .Select(message => Link().Match(message.TextBody).Value)];

    private async Task<ChildTenantEntry> CreateChildAsync()
    {
        var created = await _fixture.Host.InTenantAsync(Parent, services => services.GetRequiredService<IChildTenantProvisioner>().EnsureCreatedAsync(
            new CreateChildTenantRequest { DisplayName = "Shop", Slug = $"shop{Guid.NewGuid().ToString("N")[..8]}", RecipeName = "Blank", CreationKey = Guid.NewGuid().ToString("N") },
            _actor,
            Token));
        Assert.True(created.Result.Succeeded, created.Result.Error);

        return created.Entry;
    }

    private async Task CreateParentAsync()
    {
        await _fixture.Host.CreateTenantAsync(Parent, $"{Parent}.localhost");
        await _fixture.Host.SetupTenantAsync(Parent, "Blank", "manager", _fixture.Password);
        await _fixture.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var (made, errors) = await services.GetRequiredService<TenantHierarchyPlatformService>().MakeParentAsync(Parent, Parent, "Owner Parent", new ParentTenantPolicy());
            Assert.True(made.Succeeded, $"{made.Error} {string.Join(' ', errors.Values)}");
        });
        await _fixture.Host.InTenantAsync(Parent, async services =>
        {
            var features = services.GetRequiredService<IShellFeaturesManager>();
            string[] wanted = ["OrchardCore.Email.Smtp", "OrchardCore.Recipes.Core"];
            await features.EnableFeaturesAsync((await features.GetAvailableFeaturesAsync()).Where(feature => wanted.Contains(feature.Id)), force: true);
        });
        await _fixture.Host.InTenantAsync(Parent, services => OrchardTestHost.RunRecipeAsync(services, new JsonObject
        {
            ["name"] = "Mail",
            ["steps"] = new JsonArray(new JsonObject
            {
                ["name"] = "Settings",
                ["EmailSettings"] = new JsonObject { ["DefaultProviderName"] = "SMTP" },
                ["SmtpSettings"] = new JsonObject { ["IsEnabled"] = true, ["DefaultSender"] = "seller@example.com", ["Host"] = "localhost", ["DeliveryMethod"] = "SpecifiedPickupDirectory", ["PickupDirectoryLocation"] = "outbox" },
            }),
        }));
    }

    private static string NewEmail()
        => $"pat{Guid.NewGuid().ToString("N")[..8]}@example.com";

    [GeneratedRegex(@"https?://\S+/site-administrator/\S+")]
    private static partial Regex Link();
}
