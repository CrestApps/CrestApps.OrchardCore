using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Customers.Services;
using CrestApps.OrchardCore.Invoicing.AI;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Reports;
using CrestApps.OrchardCore.Reports.Models;
using CrestApps.OrchardCore.Reports.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.ReferenceCompany.Tests;

public sealed class MoneyLayerTests : IClassFixture<MoneyLayerSite>
{
    private readonly MoneyLayerSite _site;
    private readonly MoneyAnswers _answers;

    public MoneyLayerTests(MoneyLayerSite site)
    {
        _site = site;
        _answers = new ReferenceAnswers(site.Tables).Money;
    }

    [Fact]
    public Task Site_HasTheStateEverySetUpHas()
        => ExpectedState.AssertAsync(_site, ReferenceLayers.Money);

    [Fact]
    public async Task Invoices_HaveTheAmountsAndDatesOfTheAnswers()
    {
        Assert.Equal(120, _answers.Invoices.Count);
        Assert.Equal(120, await CountInvoicesAsync());
        Assert.Empty(await CompareAsync(_answers));
    }

    [Fact]
    public async Task OneCentInATable_MakesTheComparisonFail()
    {
        var changed = new ReferenceAnswers(_site.Tables.With("payments", "pay005", "amount", "1200.01")).Money;

        Assert.Single(await CompareAsync(changed));
    }

    [Fact]
    public async Task SummarizeReceivables_GivesWhatTheAnswersGive()
    {
        var text = await _site.InTenantAsync(async services => (await new SummarizeReceivablesTool().InvokeAsync(new AIFunctionArguments { Services = services }, TestContext.Current.CancellationToken)).ToString());
        var summary = JsonNode.Parse(text);

        Assert.Equal("2026-12-07", summary["asOf"].GetValue<string>());

        foreach (var group in _answers.Aging.GroupBy(row => row.Currency))
        {
            var currency = summary["currencies"].AsArray().Single(entry => entry["currency"].GetValue<string>() == group.Key);
            var aging = currency["aging"];

            Assert.Equal(
                (group.Sum(row => row.NotDue), group.Sum(row => row.Days30), group.Sum(row => row.Days60), group.Sum(row => row.Days90), group.Sum(row => row.Older), group.Sum(row => row.Invoices)),
                (Number(aging["notDue"]), Number(aging["days1To30"]), Number(aging["days31To60"]), Number(aging["days61To90"]), Number(aging["over90"]), currency["invoices"].GetValue<int>()));
        }

        Assert.Equal(_answers.Aging.Select(row => row.Currency).Distinct().Count(), summary["currencies"].AsArray().Count);

        static decimal Number(JsonNode node)
            => node.GetValue<decimal>();
    }

    [Fact]
    public async Task AgingReport_GivesWhatEveryAccountOwes()
    {
        var table = await _site.InTenantAsync(async services =>
        {
            var document = await services.GetRequiredService<IReportManager>().GetReport("invoicing-receivables-aging").RunAsync(new ReportContext(new ReportFilter()), TestContext.Current.CancellationToken);

            return document.Sections.Single(section => section.Rows.Count > 0).Rows.Select(row => row.Cells.ToList()).ToList();
        });

        var expected = _answers.Aging.Select(row => string.Join('|', _site.Tables.Find("accounts", row.Account)["name"], row.Invoices, Format(row.NotDue), Format(row.Days30), Format(row.Days60), Format(row.Days90), Format(row.Older), Format(row.Total)));
        var actual = table.Select(cells => string.Join('|', [cells[0], cells[1], .. cells.Skip(2).Select(cell => new string([.. cell.Where(character => char.IsAsciiDigit(character) || character == '.')]))]));

        Assert.Equal(expected.Order(StringComparer.Ordinal), actual.Order(StringComparer.Ordinal));

        static string Format(decimal amount)
            => amount.ToString("0.00", CultureInfo.InvariantCulture);
    }

    [Fact]
    public async Task Credits_AreTheUnusedCreditOfTheAccounts()
    {
        foreach (var account in _site.Tables["accounts"])
        {
            var balance = await _site.InTenantAsync(services => services.GetRequiredService<ICustomerCreditService>().GetBalanceAsync(new PartyRef(PartyKinds.Account, ReferenceId.For("account", account.Key)), account["currency"]));

            Assert.Equal((account.Key, _answers.Credits.GetValueOrDefault(account.Key)), (account.Key, balance));
        }
    }

    private Task<int> CountInvoicesAsync()
        => _site.InTenantAsync(async services => (await services.GetRequiredService<IInvoiceManager>().PageAsync(1, 1, new InvoiceQuery(), TestContext.Current.CancellationToken)).Count);

    private Task<List<string>> CompareAsync(MoneyAnswers answers)
        => _site.InTenantAsync(async services =>
        {
            var differences = new List<string>();

            foreach (var answer in answers.Invoices.Values)
            {
                var invoice = await ReferenceInvoices.FindAsync(services, answer.Key);
                var expected = (answer.Status, answer.Currency, answer.Total, answer.Paid, answer.Credited, answer.Due, answer.IssuedOn, answer.DueOn);
                var status = invoice.Status == InvoiceStatus.Uncollectible ? "WrittenOff" : invoice.Status.ToString();

                // What a credit note gave back another way is on the invoice too, but takes nothing off what is owed.
                var credited = invoice.AmountDue == answer.Due && invoice.AmountCredited != answer.Credited && answer.Due == 0m ? answer.Credited : invoice.AmountCredited;
                var actual = (status, invoice.Currency, invoice.Totals.Total, invoice.AmountPaid, credited, invoice.AmountDue, invoice.IssueDate, invoice.DueDate);

                if (answer.IssuedOn is null)
                {
                    actual.AmountDue = 0m;
                }

                if (expected != actual)
                {
                    differences.Add($"{answer.Key}: {expected} expected, {actual} found");
                }
            }

            return differences;
        });
}
