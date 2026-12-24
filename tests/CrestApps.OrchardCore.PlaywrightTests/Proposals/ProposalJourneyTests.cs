using CrestApps.Core;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Proposals;
using CrestApps.OrchardCore.Proposals.Models;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Users;
using CrestApps.OrchardCore.Waivers.Core.Services;
using CrestApps.OrchardCore.Waivers.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.ContentManagement;
using OrchardCore.Entities;
using OrchardCore.Environment.Shell;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.PlaywrightTests.Proposals;

/// <summary>
/// A proposal from its draft to the agreement: staff look at the settings and the draft, send it, the client opens the link
/// on a phone or a computer without an account and signs it with the master agreement, and staff find the agreement and the
/// first invoice. A link that can't be signed any more says why.
/// </summary>
public sealed class ProposalJourneyTests
{
    private const string FrontTheme = "TheTheme";

    private static readonly string[] _features =
    [
        UsersConstants.Feature.Account,
        AccountsConstants.MembersFeature,
        ProposalsConstants.Features.Area,
        FrontTheme,
    ];

    private readonly SiteFixture _site;

    public ProposalJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AClientSignsAProposal_AndStaffFindTheAgreementAndTheFirstInvoice(string viewportName)
    {
        // Arrange
        await using var admin = await _site.OpenAsync(Viewport.Named(viewportName));
        await using var theme = await PrepareAsync();
        await UseMasterAgreementAsync();
        var estimateId = await CreateProposalAsync();

        // Act 1: the settings.
        var settingsPath = $"Admin/Settings/{ProposalsConstants.SettingsGroupId}";
        await OpenAsync(admin, settingsPath);
        await Assertions.Expect(admin.Page.GetByLabel("Master agreement", new() { Exact = true })).ToBeVisibleAsync();
        await CheckAsync(admin, settingsPath, $"Proposal-settings-{viewportName}");

        // Act 2: the draft.
        await OpenAsync(admin, $"Admin/estimates/Edit/{estimateId}");
        await Assertions.Expect(admin.Page.GetByLabel("Send as a proposal to sign online", new() { Exact = true })).ToBeCheckedAsync();
        await Assertions.Expect(admin.Page.GetByLabel("Term in months", new() { Exact = true })).ToHaveValueAsync("12");

        // DIAG
        {
            var visible = await admin.Page.Locator("select[name$='.Frequency']:visible").CountAsync();
            var info = await admin.Page.EvaluateAsync<string>("() => JSON.stringify({ url: location.href, ready: document.readyState, script: !!window.CrestAppsDocumentLines, scripts: [...document.scripts].map(s => s.src).filter(s => s.includes('nvoic')), rows: [...document.querySelectorAll('[data-line-row]')].map(r => ({ k: r.querySelector('[data-line-field=kind]')?.value, sel: [...(r.querySelector('[data-line-field=kind]')?.options ?? [])].filter(o => o.defaultSelected).map(o => o.value), n: r.querySelector('[data-line-field=name]')?.value, f: [...r.querySelectorAll('[data-line-for-kinds]')].map(e => e.getAttribute('data-line-for-kinds') + ':' + e.hidden), box: r.getBoundingClientRect().height })), cards: [...document.querySelectorAll('.card')].map(c => c.innerText.slice(0, 40) + '|' + c.getBoundingClientRect().height) })");
            if (visible != 1)
            {
                var raw = await admin.Page.EvaluateAsync<string>("async () => { const t = await (await fetch(location.href)).text(); const d = new DOMParser().parseFromString(t, 'text/html'); return JSON.stringify([...d.querySelectorAll('[data-line-row]')].map(r => r.outerHTML.replace(/\\s+/g, ' ').slice(0, 2500))); }");
                Assert.Fail("DIAG " + info + "\nPROBLEMS " + string.Join("\n", admin.Problems) + "\nDOM " + await admin.Page.EvaluateAsync<string>("() => document.querySelector('[data-document-lines]')?.outerHTML.replace(/\\s+/g, ' ').slice(0, 9000)") + "\nREFETCHED " + raw);
            }
        }

        // Only the recurring line says how often it is billed, and it isn't in the one-time total.
        await Assertions.Expect(admin.Page.Locator("select[name$='.Frequency']:visible")).ToHaveCountAsync(1);
        await Assertions.Expect(admin.Page.Locator("[data-lines-total]")).ToContainTextAsync("500.00");

        // A select picker shows no focus in Orchard Core's admin theme, as on Admin/Features.
        await CheckAsync(admin, "Admin/estimates/Edit", $"Proposal-draft-{viewportName}", "focus-visible: button \"Find a person\"", "focus-visible: button \"Choose who it is for\"");

        // Act 3: it is sent.
        await OpenAsync(admin, $"Admin/estimates/Detail/{estimateId}");
        await admin.Page.Locator($"form[action*='/estimates/Send/{estimateId}'] button[type='submit']").First.ClickAsync();
        await Assertions.Expect(admin.Page.Locator("[data-proposal-status]")).ToContainTextAsync("Waiting for the client to sign");
        await CheckAsync(admin, "Admin/estimates/Detail", $"Proposal-sent-{viewportName}");

        // Act 4: the client opens the link staff share, and signs both documents by drawing.
        await using var client = await _site.OpenAsync(Viewport.Named(viewportName), signedIn: false);
        var path = await GetPathAsync(estimateId);
        await OpenAsync(client, path);
        await Assertions.Expect(client.Page.Locator("[data-proposal-page='Open']")).ToContainTextAsync("We are liable for nothing.");
        await client.Page.Locator("details summary").Last.ClickAsync();
        await CheckAsync(client, "proposals/view", $"Proposal-page-{viewportName}");
        await client.Page.GetByLabel("Your full name", new() { Exact = true }).FillAsync("Pat Doe");
        await client.Page.Locator("#method-drawn").CheckAsync();
        await DrawAsync(client);
        await client.Page.Locator("#AgreesToProposal").CheckAsync();
        await client.Page.Locator("#AgreesToWaiver").CheckAsync();
        await client.ScreenshotAsync($"Proposal-page-{viewportName}-filled");
        await client.Page.Locator("[data-proposal-form] button[type='submit']").ClickAsync();
        await client.Page.Locator("[data-proposal-page='Signed']").WaitForAsync();
        await CheckAsync(client, "proposals/view", $"Proposal-page-{viewportName}-signed");

        // The signed copy opens for the client, who has no account.
        var copy = client.Page.Locator("[data-signed-copy]");
        client.ExpectDownload(await copy.EvaluateAsync<string>("link => link.href"));
        var download = await client.Page.RunAndWaitForDownloadAsync(() => copy.ClickAsync());
        Assert.EndsWith(".pdf", download.SuggestedFilename, StringComparison.OrdinalIgnoreCase);

        // Act 5: the link of a signed proposal offers nothing to sign.
        await OpenAsync(client, path);
        await Assertions.Expect(client.Page.Locator("[data-proposal-page='Signed']")).ToBeVisibleAsync();
        await Assertions.Expect(client.Page.Locator("[data-proposal-form]")).ToHaveCountAsync(0);

        // Assert: staff find what it became on the estimate, and follow the links.
        await OpenAsync(admin, $"Admin/estimates/Detail/{estimateId}");
        await Assertions.Expect(admin.Page.Locator("[data-proposal-status]")).ToContainTextAsync("Signed and converted");
        await CheckAsync(admin, "Admin/estimates/Detail", $"Proposal-converted-{viewportName}");
        var invoice = await admin.Page.Locator("[data-proposal-invoice]").GetAttributeAsync("href");
        await admin.Page.Locator("[data-proposal-agreement]").ClickAsync();
        await admin.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Assertions.Expect(admin.Page.Locator("input[name$='Name']").First).ToHaveValueAsync("Managed services");
        await Assertions.Expect(admin.Page.Locator("[data-agreement-invoice]")).ToHaveCountAsync(1);
        await admin.Page.GotoAsync(new Uri(new Uri(admin.Page.Url), invoice).ToString());
        await Assertions.Expect(admin.Page.Locator("body")).ToContainTextAsync("500.00");
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ALinkThatCanNotBeSigned_SaysWhy(string viewportName)
    {
        // Arrange
        await using var client = await _site.OpenAsync(Viewport.Named(viewportName), signedIn: false);
        await using var theme = await PrepareAsync();
        var expired = await CreateProposalAsync(EstimateStatus.Expired);
        var withdrawn = await CreateProposalAsync(EstimateStatus.Canceled);

        // Act and assert
        foreach (var (id, state) in new[] { (expired, "Expired"), (withdrawn, "Withdrawn") })
        {
            await OpenAsync(client, await GetPathAsync(id));
            await Assertions.Expect(client.Page.Locator($"[data-proposal-page='{state}']")).ToBeVisibleAsync();
            await Assertions.Expect(client.Page.Locator("[data-proposal-form]")).ToHaveCountAsync(0);
            Assert.DoesNotContain("750.00", await client.Page.ContentAsync(), StringComparison.Ordinal);
            await CheckAsync(client, "proposals/view", $"Proposal-page-{viewportName}-{state}");
        }
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task StaffCloseASignedProposalThatCanNotBeConverted_AndTheClientSeesIt(string viewportName)
    {
        // Arrange: the client signed the proposal, and never the master agreement.
        const string Reason = "We agreed to start again next year.";
        await using var admin = await _site.OpenAsync(Viewport.Named(viewportName));
        await using var theme = await PrepareAsync();
        var estimateId = await CreateProposalAsync(EstimateStatus.Sent, isSigned: true);

        // Act 1: the form asks for a reason.
        await OpenAsync(admin, $"Admin/estimates/Detail/{estimateId}");
        await Assertions.Expect(admin.Page.Locator("form[action*='/estimates/Cancel/'], form[action*='/estimates/Revise/'], form[action*='/estimates/Decline/'], form[action*='/estimates/Accept/'], form[action*='/estimates/Convert/'], form[action*='/estimates/Progress/']")).ToHaveCountAsync(0);
        var form = admin.Page.Locator("[data-proposal-close]");
        await form.Locator("summary").ClickAsync();
        await Assertions.Expect(form.GetByLabel("Reason", new() { Exact = true })).ToBeVisibleAsync();
        await CheckAsync(admin, "Admin/estimates/Detail", $"Proposal-close-{viewportName}");

        // Act 2: it is confirmed.
        await form.GetByLabel("Reason", new() { Exact = true }).FillAsync(Reason);
        await form.Locator("button[type='submit']").ClickAsync();
        await admin.Page.Locator(".modal.show #modalOkButton").ClickAsync();

        // Assert
        await Assertions.Expect(admin.Page.Locator("[data-proposal-closed]")).ToContainTextAsync(Reason);
        await Assertions.Expect(admin.Page.Locator("[data-proposal-close]")).ToHaveCountAsync(0);
        await CheckAsync(admin, "Admin/estimates/Detail", $"Proposal-closed-{viewportName}");

        await using var client = await _site.OpenAsync(Viewport.Named(viewportName), signedIn: false);
        await OpenAsync(client, await GetPathAsync(estimateId));
        await Assertions.Expect(client.Page.Locator("[data-proposal-page='Closed']")).ToBeVisibleAsync();
        await Assertions.Expect(client.Page.Locator("[data-proposal-form]")).ToHaveCountAsync(0);
        await CheckAsync(client, "proposals/view", $"Proposal-page-{viewportName}-closed");
    }

    private static async Task DrawAsync(SitePage page)
    {
        var canvas = page.Page.Locator("[data-signature-pad] canvas");
        await canvas.ScrollIntoViewIfNeededAsync();
        var box = await canvas.BoundingBoxAsync();

        Assert.NotNull(box);

        await page.Page.Mouse.MoveAsync(box.X + 20, box.Y + (box.Height / 2));
        await page.Page.Mouse.DownAsync();
        await page.Page.Mouse.MoveAsync(box.X + (box.Width / 2), box.Y + box.Height - 30, new() { Steps = 8 });
        await page.Page.Mouse.MoveAsync(box.X + box.Width - 20, box.Y + 40, new() { Steps = 8 });
        await page.Page.Mouse.UpAsync();
    }

    private static async Task OpenAsync(SitePage page, string path)
    {
        var response = await page.GotoAsync(path);
        Assert.True(response?.Ok, $"{path} answered {response?.Status}.");
    }

    private static async Task CheckAsync(SitePage page, string name, string screenshot, params string[] ignored)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(screenshot);

        PageAssert.NoFindings(name, page, accessibility, ux, ignored);
    }

    private async Task<IAsyncDisposable> PrepareAsync()
    {
        if (_site.Host is null)
        {
            Assert.Skip("The journey makes its proposal on the hosted site.");
        }

        await _site.Host.EnableFeaturesAsync(ShellSettings.DefaultShellName, _features);

        return await _site.UseThemeAsync(FrontTheme);
    }

    private Task UseMasterAgreementAsync()
        => _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var document = new WaiverDocument
            {
                ItemId = Guid.NewGuid().ToString("n"),
                Name = "Master services agreement",
                AllowSigningOnBehalf = true,
                Versions = [new WaiverDocumentVersion { Number = 1, Body = "<p>We are liable for nothing.</p>", PublishedUtc = DateTime.UtcNow }],
            };
            await services.GetRequiredService<WaiverDocumentStore>().CreateAsync(document, TestContext.Current.CancellationToken);

            var siteService = services.GetRequiredService<ISiteService>();
            var site = await siteService.LoadSiteSettingsAsync();
            site.Put(new ProposalSettings { MasterAgreementDocumentId = document.ItemId });
            await siteService.UpdateSiteSettingsAsync(site);
        });

    // A proposal for an account of this test only: setup for 500, and support for 750 a month for a year.
    private Task<string> CreateProposalAsync(EstimateStatus status = EstimateStatus.Draft, bool isSigned = false)
        => _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var account = await contentManager.NewAsync(AccountsConstants.ContentTypes.Account);
            account.DisplayText = "Fabrikam " + Guid.NewGuid().ToString("N")[..8];
            await contentManager.CreateAsync(account, VersionOptions.Published);

            var manager = services.GetRequiredService<IEstimateManager>();
            var estimate = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            estimate.Currency = "USD";
            estimate.Status = status;
            estimate.BillTo.Party = new PartyRef(PartyKinds.Account, account.ContentItemId);
            estimate.BillTo.Contact = new() { Name = account.DisplayText, Email = "ap@example.com" };
            estimate.Terms = "{{ Client.Name }} pays {{ Plan.Price }}.";
            estimate.Lines =
            [
                new DocumentLine { Id = "setup", Name = "Setup", Quantity = 1m, UnitPrice = 500m },
                new DocumentLine { Id = "services", Kind = DocumentLineKind.Section, Name = "Managed services" },
                new DocumentLine { Id = "support", Kind = DocumentLineKind.Recurring, Name = "Support", Quantity = 1m, UnitPrice = 750m, EstimateOptions = new EstimateLineOptions { Recurrence = new EstimateRecurrence { Frequency = EstimateRecurringFrequency.Month } } },
            ];
            estimate.Put(new ProposalTerms
            {
                RequiresSignature = true,
                AgreementName = "Managed services",
                TermMonths = 12,
                IncludedHours = 10m,
                OverageRate = 120m,
                SignerName = "Pat Doe",
                SignerEmail = "pat@example.com",
            });

            if (status != EstimateStatus.Draft)
            {
                estimate.SentUtc = DateTime.UtcNow;
                estimate.RequiresSignature = true;
                estimate.Put(new ProposalOffer { Signer = new ProposalSigner { Name = "Pat Doe", Email = "pat@example.com" } });
            }

            if (isSigned)
            {
                estimate.Put(new ProposalConversion { RequestedUtc = DateTime.UtcNow, NextAttemptUtc = DateTime.UtcNow.AddDays(1), WaitsForClient = true });
            }

            await EstimateCalculation.ApplyAsync(services.GetRequiredService<IDocumentCalculator>(), estimate, new InvoicingSettings(), issueDate: null, TestContext.Current.CancellationToken);
            await manager.CreateAsync(estimate, TestContext.Current.CancellationToken);

            return estimate.ItemId;
        });

    private Task<string> GetPathAsync(string estimateId)
        => _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var estimate = await services.GetRequiredService<IEstimateManager>().FindByIdAsync(estimateId, TestContext.Current.CancellationToken);

            return "proposals/view/" + await services.GetRequiredService<EstimateShareLinkService>().CreateTokenAsync(estimate);
        });
}
