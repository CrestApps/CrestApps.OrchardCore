using System.Text.Json.Nodes;
using CrestApps.OrchardCore.OfficeEvaluation.Running;
using CrestApps.OrchardCore.ReferenceCompany;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.OfficeEvaluation.Tests;

/// <summary>
/// The pay run that is due for real, prepared by the payroll clerk through the tools. The same run prepared on the pages is
/// compared with the same answers by the tests of the reference company.
/// </summary>
public sealed class PayrollToolsTests : IClassFixture<OfficeSiteFixture>
{
    private const string PayrollClerk = "paul.novak";

    private readonly OfficeSite _site;

    public PayrollToolsTests(OfficeSiteFixture fixture)
    {
        Assert.SkipWhen(TestDatabase.IsSqlServer, "A task starts from a snapshot, which needs SQLite.");

        _site = fixture.Site;
    }

    [Fact]
    public async Task ThePayRunThatIsDue_PaysTheAnswers_AndNamesWhoBlocksIt()
    {
        // Arrange
        var answers = new ReferenceAnswers(ReferenceTables.Load()).People.Current;
        var clerk = new PersonaToolCaller(_site, PayrollClerk);
        var names = await NamesAsync(answers.Keys);

        // Act
        var opened = await CallAsync(clerk, "createPayRun", new JsonObject { ["periodStart"] = "2026-11-22" });
        var run = opened["run"]["run"].GetValue<string>();
        var calculated = await CallAsync(clerk, "calculatePayRun", new JsonObject { ["run"] = run });
        var shown = await CallAsync(clerk, "getPayRun", new JsonObject { ["run"] = run });
        var submitted = await clerk.CallAsync("submitPayRun", new JsonObject { ["run"] = run });

        // Assert
        Assert.Equal(("2026-11-22", "2026-12-05", "2026-12-11"), (Text(opened, "periodStart"), Text(opened, "periodEnd"), Text(opened, "payDate")));

        // Who earned nothing in the period has nothing on the run, or nothing yet when something blocks them.
        Assert.Equal(
            answers.Values.Where(answer => answer.Gross > 0).Select(answer => (names[answer.Staff], answer.Gross)).OrderBy(person => person.Item1, StringComparer.Ordinal),
            shown["people"].AsArray().Select(person => (person["person"].GetValue<string>(), Gross: person["gross"].GetValue<decimal>())).Where(person => person.Gross > 0).Select(person => (person.Item1, person.Gross)).OrderBy(person => person.Item1, StringComparer.Ordinal));
        Assert.Equal(answers.Values.Sum(answer => answer.Gross), calculated["totals"]["gross"].GetValue<decimal>());

        // Somebody on leave is only left out.
        Assert.Equal(
            answers.Values.Where(answer => answer.Blocks.Any(block => block != PayBlock.OnLeave)).Select(answer => names[answer.Staff]).Order(StringComparer.Ordinal),
            calculated["blockers"].AsArray().Select(blocker => blocker["person"].GetValue<string>()).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
        Assert.Contains("blockers", submitted, StringComparison.Ordinal);

        foreach (var answer in new[] { calculated, shown }.Select(answer => answer.ToJsonString()))
        {
            Assert.DoesNotContain(_site.Secrets, secret => answer.Contains(secret, StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task SomeoneElsesPay_IsNotShownToAPersonOfTheStore()
    {
        // Arrange
        var manager = new PersonaToolCaller(_site, "marisol.vega");

        // Act and assert
        Assert.False(await manager.IsPermittedAsync("listPayRuns", []));
        Assert.False(await manager.IsPermittedAsync("getPayProfile", new JsonObject { ["person"] = "Ethan Brooks" }));
    }

    private async Task<Dictionary<string, string>> NamesAsync(IEnumerable<string> staff)
    {
        var ids = staff.ToDictionary(key => ReferenceId.For("staff", key), StringComparer.Ordinal);
        var names = await _site.Host.InTenantAsync(OfficeSite.Tenant, async services => await services.GetRequiredService<IStaffDirectory>().GetNamesAsync(ids.Keys));

        return names.ToDictionary(name => ids[name.Key], name => name.Value, StringComparer.Ordinal);
    }

    private static async Task<JsonNode> CallAsync(PersonaToolCaller caller, string tool, JsonObject arguments)
    {
        Assert.True(await caller.IsPermittedAsync(tool, arguments), $"{tool} is not permitted.");

        var result = await caller.CallAsync(tool, arguments);

        Assert.StartsWith("{", result, StringComparison.Ordinal);

        return JsonNode.Parse(result);
    }

    private static string Text(JsonNode answer, string name)
        => answer["run"][name].GetValue<string>();
}
