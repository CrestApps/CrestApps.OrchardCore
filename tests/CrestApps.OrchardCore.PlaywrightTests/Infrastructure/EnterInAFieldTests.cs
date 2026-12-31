using CrestApps.OrchardCore.MailingLists.Mailchimp.Models;
using CrestApps.OrchardCore.MailingLists.Mailchimp.Services;
using CrestApps.OrchardCore.MailingLists.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Plaid.Models;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.PlaywrightTests.Infrastructure;

/// <summary>
/// Enter in a field presses the first submit button of the field's form. A card's own button came before Save, so Enter
/// replaced a webhook's secret, showed a full tax ID, paid a garnishment again or tested a connection, and saved nothing;
/// in the note of a decision it approved. Enter saves an editor now and approves nothing, and each of those buttons does
/// its work only when it is pressed itself, once however often it is pressed.
/// </summary>
public sealed class EnterInAFieldTests : IClassFixture<EnterInAFieldSite>
{
    private readonly EnterInAFieldSite _site;

    public EnterInAFieldTests(EnterInAFieldSite site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AWebhook_IsSavedByEnter_AndGetsOneNewSecretFromItsButton(string viewportName)
    {
        // Arrange
        await using var page = await _site.OpenAsync(viewportName);
        var editor = $"Admin/webhooks/edit/{await _site.AddWebhookAsync()}";
        var secret = page.Page.Locator("#webhook-secret");

        await OpenAsync(page, editor);
        await CheckAsync(page, "webhook-edit");
        var before = await secret.InputValueAsync();

        // Act
        await Field(page, "Name").FillAsync("Warehouse and stock");
        await Field(page, "Name").PressAsync("Enter");

        // Assert
        await Assertions.Expect(Said(page, "The webhook was saved.")).ToBeVisibleAsync();
        await OpenAsync(page, editor);
        await Assertions.Expect(Field(page, "Name")).ToHaveValueAsync("Warehouse and stock");
        await Assertions.Expect(secret).ToHaveValueAsync(before);

        // Act
        var posts = await Presses.TwiceAsync(page, page.Page.GetByRole(AriaRole.Button, new() { Name = "New secret" }));

        // Assert
        Assert.Contains("rotatesecret", Assert.Single(posts), StringComparison.OrdinalIgnoreCase);
        await Assertions.Expect(Said(page, "The webhook has a new signing secret.")).ToBeVisibleAsync();
        await Assertions.Expect(secret).Not.ToHaveValueAsync(before);
        Assert.Empty(page.Problems);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task APayProfile_IsSavedByEnter_AndShowsTheTaxIdOnlyFromItsButton(string viewportName)
    {
        // Arrange
        await using var page = await _site.OpenAsync(viewportName);
        var (profileId, _, _) = await _site.AddPayrollAsync();

        await OpenAsync(page, $"Admin/payroll/employees/edit/{profileId}");
        await CheckAsync(page, "pay-profile-edit");

        // Act
        await Field(page, "LegalName").FillAsync("Lee J Park");
        await Field(page, "LegalName").PressAsync("Enter");

        // Assert
        await Assertions.Expect(Said(page, "The pay profile has been updated.")).ToBeVisibleAsync();
        await Assertions.Expect(Field(page, "LegalName")).ToHaveValueAsync("Lee J Park");
        await Assertions.Expect(page.Page.GetByText("900-12-3456")).ToHaveCountAsync(0);

        // Act
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Show the full number" }).ClickAsync();

        // Assert
        await Assertions.Expect(page.Page.GetByText("900-12-3456")).ToBeVisibleAsync();
        Assert.Empty(page.Problems);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AGarnishment_IsSavedByEnter_AndPaysAgainOnceFromItsButton(string viewportName)
    {
        // Arrange
        await using var page = await _site.OpenAsync(viewportName);
        var (_, _, orderId) = await _site.AddPayrollAsync();

        await OpenAsync(page, $"Admin/payroll/garnishments/edit/{orderId}");
        await CheckAsync(page, "garnishment-edit");

        // Act
        await Field(page, "CaseNumber").FillAsync("CS-119");
        await Field(page, "CaseNumber").PressAsync("Enter");

        // Assert
        await page.Page.WaitForURLAsync(url => !url.Contains("/edit/", StringComparison.OrdinalIgnoreCase));
        var saved = await FindGarnishmentAsync(orderId);
        Assert.Equal("CS-119", saved.CaseNumber);
        Assert.Equal((0, null), (saved.Remittances.Single().Attempt, saved.Remittances.Single().ReferenceId));

        // Act
        await OpenAsync(page, $"Admin/payroll/garnishments/edit/{orderId}");
        var posts = await Presses.TwiceAsync(page, page.Page.GetByRole(AriaRole.Button, new() { Name = "Send again" }));

        // Assert
        Assert.Contains("/garnishments/retry/", Assert.Single(posts), StringComparison.OrdinalIgnoreCase);
        await Assertions.Expect(Said(page, "The payment to the payee has been sent.")).ToBeVisibleAsync();
        Assert.Equal(1, (await FindGarnishmentAsync(orderId)).Remittances.Single().Attempt);
        Assert.Empty(page.Problems);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task TheMailchimpSettings_AreSavedByEnter_AndTestedFromTheirButton(string viewportName)
    {
        // Arrange: the page is Orchard Core's, so the button's form is in the layout's footer.
        await _site.SaveProviderSettingsAsync();
        await using var page = await _site.OpenAsync(viewportName);
        var test = page.Page.GetByRole(AriaRole.Button, new() { Name = "Test the connection" });
        var serverPrefix = Field(page, "ServerPrefix");

        await OpenAsync(page, "Admin/Settings/mailing-lists");
        await CheckAsync(page, "mailchimp-settings");

        // Act
        await serverPrefix.FillAsync("us14");
        await serverPrefix.PressAsync("Enter");

        // Assert
        await Assertions.Expect(Said(page, "Site settings updated successfully.")).ToBeVisibleAsync();
        Assert.Equal("us14", await ReadAsync(settings => settings.GetOrCreate<MailchimpSettings>().ServerPrefix));
        await ExpectOwnFormAsync(page, test);

        // Act: a refused save shows the page again.
        await serverPrefix.FillAsync("not one");
        await serverPrefix.PressAsync("Enter");
        await Assertions.Expect(page.Page.Locator(".field-validation-error, .validation-summary-errors").First).ToContainTextAsync("Enter the server prefix");
        await ExpectOwnFormAsync(page, test);

        var posts = await Presses.TwiceAsync(page, test);

        // Assert
        Assert.EndsWith("/mailing-lists/mailchimp/test", Assert.Single(posts), StringComparison.Ordinal);
        await Assertions.Expect(Said(page, "the settings work")).ToBeVisibleAsync();
        Assert.Empty(page.Problems);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ThePlaidSettings_AreSavedByEnter_AndTestedFromTheirButton(string viewportName)
    {
        // Arrange: the page is Orchard Core's, so the button's form is in the layout's footer.
        await _site.SaveProviderSettingsAsync();
        await using var page = await _site.OpenAsync(viewportName);
        var test = page.Page.GetByRole(AriaRole.Button, new() { Name = "Test the connection" });

        await OpenAsync(page, "Admin/Settings/plaid");
        await CheckAsync(page, "plaid-settings");

        // Act
        await Field(page, "ClientId").FillAsync("contoso-2027");
        await Field(page, "ClientId").PressAsync("Enter");

        // Assert
        await Assertions.Expect(Said(page, "Site settings updated successfully.")).ToBeVisibleAsync();
        Assert.Equal("contoso-2027", await ReadAsync(settings => settings.GetOrCreate<PlaidSettings>().ClientId));

        // Act
        await ExpectOwnFormAsync(page, test);
        var posts = await Presses.TwiceAsync(page, test);

        // Assert
        Assert.EndsWith("/plaid/test", Assert.Single(posts), StringComparison.Ordinal);
        await Assertions.Expect(Said(page, "Plaid answered")).ToBeVisibleAsync();
        Assert.Empty(page.Problems);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AMailchimpList_IsSavedByEnter_AndRegistersOneWebhookFromItsButton(string viewportName)
    {
        // Arrange: the Mailchimp card is a guest in the mailing list's editor, so its form is in the layout's footer.
        await _site.SaveProviderSettingsAsync();
        await using var page = await _site.OpenAsync(viewportName);
        var listId = await _site.AddMailchimpListAsync($"journey-{viewportName}");
        var editor = $"Admin/mailing-lists/edit/{listId}";
        var register = page.Page.GetByRole(AriaRole.Button, new() { Name = "Register the webhook" });

        await OpenAsync(page, editor);
        await CheckAsync(page, "mailchimp-list-edit");

        // Act
        await Field(page, "DisplayText").FillAsync("Weekly newsletter");
        await Field(page, "DisplayText").PressAsync("Enter");

        // Assert
        await page.Page.WaitForURLAsync(url => !url.Contains("/edit/", StringComparison.OrdinalIgnoreCase));
        await _site.InTenantAsync(async services =>
        {
            var list = await services.GetRequiredService<IMailingListManager>().FindByIdAsync(listId);

            Assert.Equal("Weekly newsletter", list.DisplayText);
            Assert.False(list.GetMailchimpSettings().HasWebhook());
        });

        // Act: a refused save shows the page again.
        await OpenAsync(page, editor);
        await ExpectOwnFormAsync(page, register);
        await Field(page, "Name").FillAsync("1 not a technical name");
        await Field(page, "Name").PressAsync("Enter");
        await Assertions.Expect(page.Page.Locator(".validation-summary-errors, .field-validation-error").First).ToContainTextAsync("The technical name may hold");
        await ExpectOwnFormAsync(page, register);

        var posts = await Presses.TwiceAsync(page, register);

        // Assert
        Assert.Contains($"/mailing-lists/mailchimp/{listId}/webhook", Assert.Single(posts), StringComparison.Ordinal);
        await Assertions.Expect(Said(page, "The webhook is registered.")).ToBeVisibleAsync();
        Assert.Empty(page.Problems);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task APayRun_IsNotApprovedByEnterInItsNote(string viewportName)
    {
        // Arrange
        await using var page = await _site.OpenAsync(viewportName);
        var (_, runId, _) = await _site.AddPayrollAsync();
        var note = page.Page.GetByLabel("Note", new() { Exact = true }).First;

        await OpenAsync(page, $"Admin/payroll/pay-runs/{runId}");
        await CheckAsync(page, "pay-run-decide");

        // Act
        await WriteTwoLinesAsync(page, note);

        // Assert
        Assert.Equal(PayRunStatus.PendingApproval, await StatusAsync());

        // Act
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Approve", Exact = true }).ClickAsync();

        // Assert
        await Assertions.Expect(Said(page, "Your approval has been recorded.")).ToBeVisibleAsync();
        Assert.Equal(PayRunStatus.Approved, await StatusAsync());
        Assert.Empty(page.Problems);

        Task<PayRunStatus> StatusAsync()
            => _site.InTenantAsync(async services => (await services.GetRequiredService<IPayRunManager>().FindByIdAsync(runId)).Status);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task TimeOff_IsNotApprovedByEnterInItsNote(string viewportName)
    {
        // Arrange
        await using var page = await _site.OpenAsync(viewportName);
        var requestId = await _site.AddTimeOffRequestAsync();

        await OpenAsync(page, $"Admin/workforce/time-off/requests/{requestId}");
        await CheckAsync(page, "time-off-decide");

        // Act
        await WriteTwoLinesAsync(page, page.Page.GetByLabel("Note", new() { Exact = true }));

        // Assert
        Assert.Equal(TimeOffRequestStatus.Pending, (await FindAsync()).Status);

        // Act
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Approve", Exact = true }).ClickAsync();

        // Assert
        await Assertions.Expect(Said(page, "The time off has been approved.")).ToBeVisibleAsync();
        var approved = await FindAsync();
        Assert.Equal(TimeOffRequestStatus.Approved, approved.Status);
        Assert.Equal("Checked the overtime.\nAsk Sam.", approved.DecisionNote.ReplaceLineEndings("\n"));

        // The approved request asks for a note as well, before it is canceled.
        await WriteTwoLinesAsync(page, page.Page.GetByLabel("Note", new() { Exact = true }));
        Assert.Equal(TimeOffRequestStatus.Approved, (await FindAsync()).Status);
        await CheckAsync(page, "time-off-approved");

        Task<TimeOffRequest> FindAsync()
            => _site.InTenantAsync(services => services.GetRequiredService<ITimeOffRequestService>().FindAsync(requestId));
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AnOrder_IsNotApprovedByEnterInItsNote(string viewportName)
    {
        // Arrange
        var buyer = $"buyer-{viewportName}";
        var orderId = await _site.AddOrderToApproveAsync(buyer);
        await using var page = await _site.OpenAsync(viewportName, buyer);

        await OpenAsync(page, "account/business");
        await CheckAsync(page, "business-order-decide");

        // Act
        await WriteTwoLinesAsync(page, page.Page.GetByLabel("Note to the buyer"));

        // Assert
        Assert.Equal(OrderApprovalStatus.Pending, (await FindAsync()).Status);

        // Act
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Approve", Exact = true }).ClickAsync();

        // Assert
        await Assertions.Expect(Said(page, "You approved order SO-10042.")).ToBeVisibleAsync();
        var approval = await FindAsync();
        Assert.Equal(OrderApprovalStatus.Approved, approval.Status);
        Assert.Equal("Checked the overtime.\nAsk Sam.", approval.Note.ReplaceLineEndings("\n"));
        Assert.Empty(page.Problems);

        Task<OrderApproval> FindAsync()
            => _site.InTenantAsync(async services => (await services.GetRequiredService<IOrderStore>().FindByIdAsync(orderId, TestContext.Current.CancellationToken)).Approval);
    }

    private static ILocator Field(SitePage page, string name)
        => page.Page.Locator($"input[name='{name}'], input[name$='.{name}']").First;

    private static ILocator Said(SitePage page, string text)
        => page.Page.GetByText(text).First;

    private static async Task OpenAsync(SitePage page, string path)
    {
        var response = await page.GotoAsync(path);
        Assert.True(response?.Ok, $"{path} answered {response?.Status}.");

        // A page that shows pay asks for the password again first, and then opens.
        if (page.Page.Url.Contains("confirm-password", StringComparison.OrdinalIgnoreCase))
        {
            await page.Page.Locator("input[type='password']").FillAsync(TestSiteLogin.Password);
            await page.Page.Locator("input[type='password']").PressAsync("Enter");
            await page.Page.WaitForURLAsync(url => url.EndsWith(path, StringComparison.OrdinalIgnoreCase));
            await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        }
    }

    // Two lines, with Enter between them: the page stays, and so does what was typed.
    private static async Task WriteTwoLinesAsync(SitePage page, ILocator note)
    {
        var address = page.Page.Url;

        await note.FillAsync("Checked the overtime.");
        await note.PressAsync("End");
        await note.PressAsync("Enter");
        await note.PressSequentiallyAsync("Ask Sam.", new() { Timeout = 10_000 });

        await Assertions.Expect(note).ToHaveValueAsync("Checked the overtime.\nAsk Sam.");
        Assert.Equal(address, page.Page.Url);
    }

    // A button whose form is not on the page does nothing, without a message, and two forms with one id share its press.
    private static async Task ExpectOwnFormAsync(SitePage page, ILocator button)
    {
        var id = await button.GetAttributeAsync("form");

        Assert.False(string.IsNullOrEmpty(id), "The button belongs to the editor's form.");
        await Assertions.Expect(page.Page.Locator($"form[id='{id}']")).ToHaveCountAsync(1);
        Assert.Equal(id, await button.EvaluateAsync<string>("button => button.form?.id"));
        Assert.True(await button.EvaluateAsync<bool>("button => Boolean(button.form.elements['__RequestVerificationToken']?.value)"), "The button's form has no antiforgery token.");
    }

    private static async Task CheckAsync(SitePage page, string name)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();

        await page.ScreenshotAsync(name);
        PageAssert.NoFindings(name, page, accessibility, ux);
    }

    private Task<GarnishmentOrder> FindGarnishmentAsync(string orderId)
        => _site.InTenantAsync(async services => await services.GetRequiredService<IGarnishmentOrderManager>().FindByIdAsync(orderId));

    private Task<T> ReadAsync<T>(Func<ISite, T> read)
        => _site.InTenantAsync(async services => read(await services.GetRequiredService<ISiteService>().GetSiteSettingsAsync()));
}
