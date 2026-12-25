using System.Globalization;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.PlaywrightTests.Invoicing;

/// <summary>
/// The line items editor of estimates and invoices is drawn however the page arrives, as columns when it is wide and as one
/// stacked card per line when it is narrow.
/// </summary>
public sealed class DocumentLinesEditorTests
{
    // Loads the page in a frame, in two parts split just after each choice of the first line's kind, and returns the splits
    // whose lines are not drawn. Chromium left out the lines when such a split came while the editor was a size container.
    private const string SplitScript = """
        async () => {
            const html = await (await fetch(location.href)).text();
            const start = html.indexOf('<select', html.indexOf('data-line-row'));
            const end = html.indexOf('</select>', start);
            const missing = [];
            let splits = 0;

            for (let at = html.indexOf('</option>', start); at > 0 && at < end; at = html.indexOf('</option>', at + 1)) {
                const split = html.indexOf('<', at + '</option>'.length) - 4;
                const frame = document.createElement('iframe');
                frame.style.cssText = 'width: 100%; height: 900px';
                document.body.append(frame);
                const page = frame.contentDocument;

                page.open();
                page.write(html.slice(0, split));

                // The first part is laid out before the second arrives.
                await new Promise(resolve => {
                    const wait = () => page.styleSheets.length > 0 && page.querySelector('[data-line-row]')?.offsetHeight >= 0
                        ? setTimeout(resolve, 100)
                        : setTimeout(wait, 20);
                    wait();
                });

                const loaded = new Promise(resolve => frame.addEventListener('load', resolve, { once: true }));
                page.write(html.slice(split));
                page.close();
                await loaded;
                await new Promise(resolve => setTimeout(resolve, 50));

                splits++;

                if (![...page.querySelectorAll('[data-line-row]')].every(row => row.getBoundingClientRect().height > 0)) {
                    missing.push(html.slice(at - 20, at));
                }

                frame.remove();
            }

            return [String(splits), ...missing];
        }
        """;

    private readonly SiteFixture _site;

    public DocumentLinesEditorTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task TheLinesAreDrawn_WhenThePageArrivesInParts(string viewportName)
    {
        // Arrange
        await using var admin = await OpenEditorAsync(viewportName);

        // Act
        var result = await admin.Page.EvaluateAsync<string[]>(SplitScript);

        // Assert
        Assert.True(int.Parse(result[0], CultureInfo.InvariantCulture) >= 8, $"The page was split {result[0]} times.");
        Assert.Empty(result.Skip(1));
    }

    [Fact]
    public async Task TheLinesAreStacked_WhileTheEditorIsNarrow()
    {
        // Arrange
        await using var admin = await OpenEditorAsync(Viewport.Desktop.Name);
        var header = admin.Page.Locator("[data-document-lines] thead");

        // Act and assert: the editor follows its own width, both ways.
        await Assertions.Expect(header).ToBeVisibleAsync();
        await admin.ScreenshotAsync("Document-lines-columns");

        await admin.Page.SetViewportSizeAsync(Viewport.Phone.Width, Viewport.Phone.Height);
        await Assertions.Expect(header).ToBeHiddenAsync();
        await Assertions.Expect(admin.Page.Locator("[data-line-row] input[name$='.Name']")).ToBeVisibleAsync();
        await admin.ScreenshotAsync("Document-lines-stacked");

        await admin.Page.SetViewportSizeAsync(Viewport.Desktop.Width, Viewport.Desktop.Height);
        await Assertions.Expect(header).ToBeVisibleAsync();
        Assert.Empty(admin.Problems);
    }

    private async Task<SitePage> OpenEditorAsync(string viewportName)
    {
        if (_site.Host is null)
        {
            Assert.Skip("The test makes its estimate on the hosted site.");
        }

        var admin = await _site.OpenAsync(Viewport.Named(viewportName));

        await _site.Host.EnableFeaturesAsync(ShellSettings.DefaultShellName, InvoicingConstants.Features.Estimates);

        var path = $"Admin/estimates/Edit/{await CreateEstimateAsync()}";
        var response = await admin.GotoAsync(path);
        Assert.True(response?.Ok, $"{path} answered {response?.Status}.");

        return admin;
    }

    // A new estimate has no lines yet, so the page the server sends has one only for a saved draft.
    private Task<string> CreateEstimateAsync()
        => _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var manager = services.GetRequiredService<IEstimateManager>();
            var estimate = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            estimate.Currency = "USD";
            estimate.Lines = [new DocumentLine { Id = "setup", Name = "Setup", Quantity = 1m, UnitPrice = 500m }];
            await manager.CreateAsync(estimate, TestContext.Current.CancellationToken);

            return estimate.ItemId;
        });
}
