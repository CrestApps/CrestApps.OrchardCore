using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.ContactCenter;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Infrastructure;

/// <summary>
/// Admin pages whose script or button did nothing: an apostrophe in a text ended a string of the script, which took the
/// whole script with it, and a row button carried the words of a link that posts to its own address. The site is a tenant
/// of its own, so the soft phone these features add is not on the pages of the other tests.
/// </summary>
public sealed class AdminPageScriptTests
{
    private readonly SiteFixture _site;

    public AdminPageScriptTests(SiteFixture site)
    {
        _site = site;
    }

    [Fact]
    public async Task TheGreeting_TheProfileTasks_AndTheTimeCategories_DoWhatTheirButtonsSay()
    {
        if (_site.Host is null)
        {
            Assert.Skip("The test sets up a tenant on the hosted site.");
        }

        // Arrange
        var tenant = await _site.Host.CreateTenantAsync(
            OrchardTestHost.BlankRecipe,
            ContactCenterConstants.Feature.Agents,
            ContactCenterConstants.Feature.InboundVoice,
            AIConstants.Feature.Chat,
            TimeTrackerConstants.Features.TimeTracker,
            "OrchardCore.Media");

        await _site.Host.InTenantAsync(tenant.Name, async services =>
        {
            var categories = services.GetRequiredService<ITimeCategoryManager>();
            var category = await categories.NewAsync();

            category.Name = "Overnight work";
            category.Code = "NIGHT";
            await categories.CreateAsync(category);
        });

        await using var page = await _site.OpenAsync(tenant.BaseAddress, Viewport.Named("desktop"));

        await page.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);

        // Act and assert: an uploaded greeting is saved.
        await OpenAsync(page, "Admin/contact-center/my-voicemail-greeting");
        await page.Page.Locator("#vm-source-file").CheckAsync();
        await page.Page.Locator("[data-vm-file]").SetInputFilesAsync(new FilePayload { Name = "greeting.wav", MimeType = "audio/wav", Buffer = [82, 73, 70, 70] });
        await Assertions.Expect(page.Page.Locator("[data-vm-save]")).ToBeEnabledAsync();
        await page.Page.Locator("[data-vm-save]").ClickAsync();
        await Assertions.Expect(page.Page.GetByText("Your voicemail greeting was saved")).ToBeVisibleAsync();
        await page.ScreenshotAsync("voicemail-greeting");

        // A post-session task is added to an AI profile, with the hint whose text has apostrophes.
        await OpenAsync(page, "Admin/ai/profile/create");
        await page.Page.EvaluateAsync("() => document.querySelector(\"[id$='Tasks_add']\").click()");
        await Assertions.Expect(page.Page.Locator(".post-session-task-card")).ToHaveCountAsync(1);
        await Assertions.Expect(page.Page.Locator(".post-session-task-card")).ToContainTextAsync("'Predefined options'");

        // A time category is deleted once the question is answered.
        await OpenAsync(page, "Admin/time/settings/categories");

        var links = page.Page.Locator("a[href*='time/settings/categories/delete/']");
        var before = await links.CountAsync();
        var delete = page.Page.Locator("li, tr").Filter(new() { HasText = "Overnight work" }).Last.Locator("a[href*='time/settings/categories/delete/']");

        await delete.ClickAsync();
        await Assertions.Expect(page.Page.Locator(".modal.show .modal-body")).ToContainTextAsync("Delete this category?");
        await page.ScreenshotAsync("time-category-delete");
        await page.Page.Locator(".modal.show #modalOkButton").ClickAsync();
        await Assertions.Expect(links).ToHaveCountAsync(before - 1);
        await Assertions.Expect(page.Page.GetByText("Overnight work")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task TheValidValuesOfAField_AreShownAsText_OnTheImportPage()
    {
        if (_site.Host is null)
        {
            Assert.Skip("The test sets up a tenant on the hosted site.");
        }

        // Arrange
        const string option = "Bolts & <b data-from-option>nuts</b>";

        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, "OrchardCore.ContentFields", "CrestApps.OrchardCore.ContentTransfer");

        await _site.Host.InTenantAsync(tenant.Name, services => OrchardTestHost.RunRecipeAsync(services, new JsonObject
        {
            ["name"] = "SupplyType",
            ["steps"] = new JsonArray(new JsonObject
            {
                ["name"] = "ContentDefinition",
                ["ContentTypes"] = new JsonArray(new JsonObject
                {
                    ["Name"] = "Supply",
                    ["DisplayName"] = "Supply",
                    ["Settings"] = new JsonObject
                    {
                        ["ContentTypeSettings"] = new JsonObject { ["Creatable"] = true, ["Listable"] = true },
                        ["ContentTypeTransferSettings"] = new JsonObject { ["AllowBulkImport"] = true },
                    },
                    ["ContentTypePartDefinitionRecords"] = new JsonArray(new JsonObject { ["PartName"] = "Supply", ["Name"] = "Supply", ["Settings"] = new JsonObject() }),
                }),
                ["ContentParts"] = new JsonArray(new JsonObject
                {
                    ["Name"] = "Supply",
                    ["Settings"] = new JsonObject(),
                    ["ContentPartFieldDefinitionRecords"] = new JsonArray(new JsonObject
                    {
                        ["FieldName"] = "TextField",
                        ["Name"] = "Kind",
                        ["Settings"] = new JsonObject
                        {
                            ["ContentPartFieldSettings"] = new JsonObject { ["DisplayName"] = "Kind", ["Editor"] = "PredefinedList" },
                            ["TextFieldPredefinedListEditorSettings"] = new JsonObject
                            {
                                ["Options"] = new JsonArray(new JsonObject { ["name"] = "Bolts and nuts", ["value"] = option }),
                            },
                        },
                    }),
                }),
            }),
        }));

        await using var page = await _site.OpenAsync(tenant.BaseAddress, Viewport.Named("desktop"));

        await page.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);

        // Act
        await OpenAsync(page, "Admin/import/contents/Supply");

        // Assert
        await Assertions.Expect(page.Page.Locator("td code").Filter(new() { HasText = "Bolts" })).ToHaveTextAsync($"\"{option}\"");
        await Assertions.Expect(page.Page.Locator("[data-from-option]")).ToHaveCountAsync(0);
    }

    private static async Task OpenAsync(SitePage page, string path)
    {
        var response = await page.GotoAsync(path);

        Assert.True(response?.Ok, $"{path} answered {response?.Status} at {page.Page.Url}.");
        Assert.DoesNotContain(page.Problems, problem => problem.Contains("SyntaxError", StringComparison.Ordinal) || problem.Contains("Unexpected", StringComparison.Ordinal));
    }
}
