using System.Text.Json.Nodes;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.OpenAI.Core;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Testing.Simulation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.AI;

/// <summary>
/// Before an assistant issues an invoice, the chat shows a card that says in a sentence what will happen: to whom, how
/// much and where it is e-mailed. The person answers with the keyboard: Deny leaves the draft alone, Allow issues it.
/// The model is a script.
/// </summary>
public sealed class AIApprovalCardTests
{
    private const string ProfileName = "OfficeAssistant";
    private const string Sentence = "Issue the draft invoice for Northwest Clinic of $1,284.00 USD and e-mail it to billing@example.com. They owe it from then on.";

    // The chat's own stylesheet, from the @crestapps/ai-chat-ui package: a later version writes Deny in the body color.
    private const string PaleDeny = "contrast: button.btn.btn-sm \"Deny\"";

    private static readonly string[] _features =
    [
        AIFeatureIds.Agent,
        AIConstants.Feature.Chat,
        AIConstants.Feature.ConnectionManagement,
        OpenAIConstants.Feature.Area,
        InvoicingConstants.Features.Area,
    ];

    private readonly SiteFixture _site;

    public AIApprovalCardTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task TheCard_SaysWhatTheCallDoes_AndIsAnsweredWithTheKeyboard(string viewportName)
    {
        // Arrange
        if (_site.Host is null)
        {
            Assert.Skip(_site.SkipReason ?? "The journey sets up a tenant of its own on the hosted site.");
        }

        var invoiceId = string.Empty;
        await using var model = await ScriptedModel.StartAsync(request => Answer(request, invoiceId));
        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, _features);
        await _site.Host.RunRecipeAsync(tenant.Name, new JsonObject { ["name"] = "ScriptedModel", ["steps"] = model.CreateRecipeSteps() });
        await _site.Host.RunRecipeAsync(tenant.Name, new JsonObject
        {
            ["name"] = "OfficeAssistant",
            ["steps"] = new JsonArray(new JsonObject
            {
                ["name"] = "CreateAIProfileFromTemplate",
                ["Profiles"] = new JsonArray(new JsonObject { ["TemplateId"] = "office-assistant", ["Name"] = ProfileName }),
            }),
        });
        invoiceId = await CreateDraftAsync(tenant.Name);

        var profileId = await _site.Host.InTenantAsync(tenant.Name, async services =>
            (await services.GetRequiredService<IAIProfileManager>().FindByNameAsync(ProfileName, TestContext.Current.CancellationToken)).ItemId);

        await using var page = await _site.OpenAsync(tenant.BaseAddress, Viewport.Named(viewportName));
        await page.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);
        await page.GotoAsync($"Admin/ai/chat/session/{profileId}", LoadState.Load);

        // Act: ask, and deny.
        await AskAsync(page);
        var card = page.Page.Locator(".ai-chat-agui-tool-awaitingApproval");

        // Assert: the sentence stands on the card, and both buttons can be reached.
        await Assertions.Expect(card.Locator(".ai-chat-agui-tool-approval-summary")).ToHaveTextAsync(Sentence, new() { Timeout = 30_000 });
        await CheckAsync(page, "ai-approval-card");

        await PressAsync(card, "Deny");
        await Assertions.Expect(card).ToHaveCountAsync(0, new() { Timeout = 30_000 });
        await Assertions.Expect(Messages(page)).ToContainTextAsync("Nothing was issued.", new() { Timeout = 30_000 });
        Assert.Equal(InvoiceStatus.Draft, await GetStatusAsync(tenant.Name, invoiceId));

        // Act: ask again, and allow.
        await AskAsync(page);
        await Assertions.Expect(card.Locator(".ai-chat-agui-tool-approval-summary")).ToHaveTextAsync(Sentence, new() { Timeout = 30_000 });
        await PressAsync(card, "Allow");

        // Assert
        await Assertions.Expect(Messages(page)).ToContainTextAsync("The invoice was issued.", new() { Timeout = 30_000 });
        Assert.Equal(InvoiceStatus.Open, await GetStatusAsync(tenant.Name, invoiceId));
        await CheckAsync(page, "ai-approval-card-allowed");
    }

    // The assistant hands the job to the invoicing agent, which issues the invoice and says how that went.
    private static ScriptedAnswer Answer(JsonObject request, string invoiceId)
    {
        var offered = ScriptedModel.GetToolNames(request);

        if (ScriptedModel.GetLastRole(request) == "tool")
        {
            var result = ScriptedModel.GetLastText(request);

            return new ScriptedAnswer(!offered.Contains("issueInvoice")
                ? result
                : result.Contains("was issued", StringComparison.Ordinal) && !result.StartsWith("Nothing", StringComparison.Ordinal)
                    ? "The invoice was issued."
                    : "Nothing was issued.");
        }

        if (offered.Contains("issueInvoice"))
        {
            return new ScriptedAnswer(null, "issueInvoice", new JsonObject { ["invoice"] = invoiceId, ["send"] = true });
        }

        return offered.Contains("invoicing-agent")
            ? new ScriptedAnswer(null, "invoicing-agent", new JsonObject { ["prompt"] = "Issue the invoice of Northwest Clinic and e-mail it." })
            : new ScriptedAnswer("Northwest Clinic");
    }

    private static async Task AskAsync(SitePage page)
    {
        await page.Page.GetByRole(AriaRole.Textbox, new() { Name = "Message AI chat" }).FillAsync("Please issue the invoice of Northwest Clinic and e-mail it.");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Send" }).ClickAsync();
    }

    private static async Task PressAsync(ILocator card, string answer)
    {
        var button = card.GetByRole(AriaRole.Button, new() { Name = answer, Exact = true });

        await button.FocusAsync();
        await Assertions.Expect(button).ToBeFocusedAsync();
        await button.PressAsync("Enter");
    }

    private static ILocator Messages(SitePage page)
        => page.Page.Locator(".ai-chat-messages").First;

    private Task<InvoiceStatus> GetStatusAsync(string tenantName, string invoiceId)
        => _site.Host.InTenantAsync(tenantName, async services =>
            (await services.GetRequiredService<IInvoiceManager>().FindByIdAsync(invoiceId, TestContext.Current.CancellationToken)).Status);

    private Task<string> CreateDraftAsync(string tenantName)
        => _site.Host.InTenantAsync(tenantName, async services =>
        {
            var manager = services.GetRequiredService<IInvoiceManager>();
            var invoice = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            invoice.Currency = "USD";
            invoice.BillTo = new DocumentParty { Contact = new ContactInfo { Name = "Northwest Clinic", Email = "billing@example.com" } };
            invoice.Lines.Add(new DocumentLine { Id = "line-1", Name = "Copier service, November", Quantity = 1m, UnitPrice = 1284m });
            invoice.Totals = new DocumentTotals { Subtotal = 1284m, Total = 1284m };

            await manager.CreateAsync(invoice, TestContext.Current.CancellationToken);

            return invoice.ItemId;
        });

    private static async Task CheckAsync(SitePage page, string name)
    {
        await page.ScreenshotAsync(name);
        PageAssert.NoFindings(name, page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync(), [PaleDeny]);
    }
}
