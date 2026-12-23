using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.PlaywrightTests.Surveys;

/// <summary>
/// A button beside Save that asks first does what it says. The confirm dialog submits the form of a button to the address
/// of the form, so Delete saved the question bank until it became a link that posts to its own address.
/// </summary>
public sealed class QuestionBankDeleteTests
{
    private readonly SiteFixture _site;

    public QuestionBankDeleteTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Delete_AsksAndThenDeletesTheQuestionBank(string viewportName)
    {
        // Arrange
        var id = await AddBankAsync("confirmed-delete-" + viewportName);

        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));
        var response = await page.GotoAsync($"Admin/surveys/banks/{id}/edit");

        Assert.True(response?.Ok, $"The page answered {response?.Status}.");

        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();

        await page.ScreenshotAsync("question-bank-edit");
        PageAssert.NoFindings("question-bank-edit", page, accessibility, ux, []);

        // Act
        var delete = page.Page.Locator(".action-bar-bottom").GetByText("Delete", new() { Exact = true });

        if (!await delete.IsVisibleAsync())
        {
            await page.Page.Locator(".action-bar-bottom [data-bs-toggle='dropdown']").First.ClickAsync();
        }

        await delete.ClickAsync();
        await Assertions.Expect(page.Page.Locator(".modal.show .modal-body")).ToContainTextAsync("Delete this question bank and its questions?");
        await page.Page.Locator(".modal.show #modalOkButton").ClickAsync();

        // Assert
        await Assertions.Expect(page.Page.GetByText("The question bank was deleted.")).ToBeVisibleAsync();
        Assert.False(await ExistsAsync(id));
    }

    private async Task<string> AddBankAsync(string name)
    {
        if (_site.Host is null)
        {
            Assert.Skip("The test adds its question bank on the hosted site.");
        }

        await _site.Host.EnableFeaturesAsync(ShellSettings.DefaultShellName, SurveysConstants.Features.Surveys);

        return await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var manager = services.GetRequiredService<IQuestionBankManager>();
            var bank = await manager.NewBankAsync();

            bank.Name = name;
            bank.Title = name;

            Assert.True((await manager.SaveBankAsync(bank, isNew: true)).Succeeded);

            return bank.ItemId;
        });
    }

    private Task<bool> ExistsAsync(string id)
        => _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
            (await services.GetRequiredService<IQuestionBankQueries>().ListBanksAsync(null, 0, 100)).Items.Any(bank => bank.ItemId == id));
}
