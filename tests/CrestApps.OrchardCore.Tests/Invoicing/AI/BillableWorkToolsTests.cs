using System.Text.Json;
using CrestApps.OrchardCore.Invoicing.AI;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Invoicing.AI;

/// <summary>
/// Unbilled charges and tracked time are listed first, added to a draft when chosen, and never on two invoices.
/// </summary>
public sealed class BillableWorkToolsTests
{
    private static readonly PartyRef _customer = new(PartyKinds.User, "user-1");

    private readonly InvoicingCreditToolContext _context = new();

    [Fact]
    public async Task ACharge_IsListed_AddedOnce_AndRefusedOnASecondInvoice()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var draft = await harness.CreateDraftAsync(BillToCustomer);
        var other = await harness.CreateDraftAsync(BillToCustomer);
        var parking = await AddChargeAsync(harness, "Parking", 12m);
        await AddChargeAsync(harness, "Permit", 40m);

        // Act
        var listed = await InvokeAsync(harness, new AddBillableChargesToInvoiceTool(), new() { ["invoice"] = draft.ItemId });
        var added = await InvokeAsync(harness, new AddBillableChargesToInvoiceTool(), new() { ["invoice"] = draft.ItemId, ["charges"] = new[] { parking.ItemId } });
        var twice = await _context.InvokeAsync(harness, new AddBillableChargesToInvoiceTool(), new() { ["invoice"] = other.ItemId, ["charges"] = new[] { parking.ItemId } });
        var rest = await InvokeAsync(harness, new AddBillableChargesToInvoiceTool(), new() { ["invoice"] = other.ItemId, ["all"] = true });

        // Assert
        Assert.Equal((0, 2), (listed.GetProperty("added").GetInt32(), listed.GetProperty("unbilled").GetArrayLength()));
        Assert.Equal((1, 112m), (added.GetProperty("added").GetInt32(), added.GetProperty("total").GetDecimal()));
        Assert.StartsWith("Nothing was added: Nothing chosen is unbilled any more.", twice, StringComparison.Ordinal);
        Assert.Equal((1, 140m), (rest.GetProperty("added").GetInt32(), rest.GetProperty("total").GetDecimal()));
        Assert.Equal(["Consulting", "Parking"], (await harness.FindInvoiceAsync(draft.ItemId)).Lines.Select(line => line.Name));
        Assert.Equal(["Consulting", "Permit"], (await harness.FindInvoiceAsync(other.ItemId)).Lines.Select(line => line.Name));
    }

    [Fact]
    public async Task TrackedTime_IsAddedAtTheRate_AndSaysWhatCouldNotBe()
    {
        // Arrange
        var time = new FakeTimeSource("entry-1", "entry-2");
        await using var harness = await InvoicingTestHarness.CreateAsync(configureServices: services => services.AddScoped<IBillableSource>(_ => time));
        var draft = await harness.CreateDraftAsync(BillToCustomer);
        var other = await harness.CreateDraftAsync(BillToCustomer);

        // Act
        var noRate = await _context.InvokeAsync(harness, new AddTimeToInvoiceTool(), new() { ["invoice"] = draft.ItemId, ["userId"] = "tech-1", ["hourlyRate"] = 0 });
        var added = await InvokeAsync(harness, new AddTimeToInvoiceTool(), new() { ["invoice"] = draft.ItemId, ["userId"] = "tech-1", ["hourlyRate"] = 80, ["from"] = "2026-11-01", ["through"] = "2026-11-10", ["entries"] = new[] { "entry-1" } });
        var mixed = await InvokeAsync(harness, new AddTimeToInvoiceTool(), new() { ["invoice"] = other.ItemId, ["userId"] = "tech-1", ["hourlyRate"] = 80, ["entries"] = new[] { "entry-1", "entry-2" } });

        // Assert
        Assert.Equal("Nothing was added: give hourlyRate as a number above zero.", noRate);
        Assert.Equal((1, 2m, 260m), (added.GetProperty("added").GetInt32(), added.GetProperty("addedQuantity").GetDecimal(), added.GetProperty("total").GetDecimal()));
        Assert.Equal((1, "entry-1"), (mixed.GetProperty("added").GetInt32(), Assert.Single(mixed.GetProperty("notAdded").EnumerateArray()).GetString()));
        Assert.Equal(["entry-1", "entry-2"], time.Billed);
    }

    [Fact]
    public async Task MoreThanOneCallAdds_IsSaid_AndAddedByTheNext()
    {
        // Arrange
        var time = new FakeTimeSource([.. Enumerable.Range(1, 260).Select(index => $"entry-{index}")]);
        await using var harness = await InvoicingTestHarness.CreateAsync(configureServices: services => services.AddScoped<IBillableSource>(_ => time));
        var draft = await harness.CreateDraftAsync(BillToCustomer);
        var arguments = new Dictionary<string, object> { ["invoice"] = draft.ItemId, ["userId"] = "tech-1", ["hourlyRate"] = 80, ["all"] = true };

        // Act
        var first = await InvokeAsync(harness, new AddTimeToInvoiceTool(), arguments);
        var second = await InvokeAsync(harness, new AddTimeToInvoiceTool(), arguments);
        var third = await _context.InvokeAsync(harness, new AddTimeToInvoiceTool(), arguments);

        // Assert
        Assert.Equal((200, 60), (first.GetProperty("added").GetInt32(), first.GetProperty("leftUnbilled").GetInt32()));
        Assert.Equal(60, second.GetProperty("added").GetInt32());
        Assert.StartsWith("Nothing was added: there is nothing unbilled.", third, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnIssuedInvoice_OrBothChosenAndAll_AddNothing()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var issued = await InvoicingCreditToolContext.IssueInvoiceAsync(harness);
        var draft = await harness.CreateDraftAsync(BillToCustomer);

        // Act
        var onIssued = await _context.InvokeAsync(harness, new AddBillableChargesToInvoiceTool(), new() { ["invoice"] = issued.Number, ["all"] = true });
        var both = await _context.InvokeAsync(harness, new AddBillableChargesToInvoiceTool(), new() { ["invoice"] = draft.ItemId, ["charges"] = new[] { "a" }, ["all"] = true });
        var empty = await _context.InvokeAsync(harness, new AddBillableChargesToInvoiceTool(), new() { ["invoice"] = draft.ItemId, ["charges"] = Array.Empty<string>() });

        // Assert
        Assert.StartsWith($"Nothing was added: invoice {issued.Number} was issued", onIssued, StringComparison.Ordinal);
        Assert.Equal("Nothing was added: give either charges, or all as true.", both);
        Assert.Equal("Nothing was added: give charges as a list of 1 to 200 ids.", empty);
    }

    private static void BillToCustomer(Invoice invoice)
        => invoice.BillTo.Party = _customer;

    private static Task<BillableItem> AddChargeAsync(InvoicingTestHarness harness, string description, decimal cost)
        => harness.InScopeAsync(async services =>
        {
            var manager = services.GetRequiredService<IBillableItemManager>();
            var item = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            item.Party = _customer;
            item.PartyName = "Fabrikam Ltd.";
            item.Description = description;
            item.Date = new DateOnly(2026, 11, 5);
            item.UnitCost = cost;
            item.Currency = "USD";

            await manager.CreateAsync(item, TestContext.Current.CancellationToken);

            return item;
        });

    private async Task<JsonElement> InvokeAsync(InvoicingTestHarness harness, AIFunction tool, Dictionary<string, object> values)
    {
        var answer = await _context.InvokeAsync(harness, tool, values);

        Assert.True(answer.StartsWith('{'), answer);

        return JsonSerializer.Deserialize<JsonElement>(answer);
    }

    private sealed class FakeTimeSource : IBillableSource
    {
        private readonly string[] _entries;

        public FakeTimeSource(params string[] entries)
        {
            _entries = entries;
        }

        public List<string> Billed { get; } = [];

        public string Type => "time";

        public Task<IReadOnlyList<BillableCandidate>> ListUnbilledAsync(BillableQuery query, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<BillableCandidate>>(query.UserId == "tech-1" && query.HourlyRate is > 0m
                ? [.. _entries.Except(Billed).Select(id => new BillableCandidate { Source = Type, Id = id, Date = new DateOnly(2026, 11, 5), Kind = DocumentLineKind.Time, Description = "Site visit", Quantity = 2m, Unit = "hours", UnitPrice = query.HourlyRate.Value, Currency = query.Currency })]
                : []);

        public Task<string> MarkBilledAsync(string id, string invoiceId, string lineId, CancellationToken cancellationToken = default)
        {
            Billed.Add(id);

            return Task.FromResult<string>(null);
        }

        public Task ReleaseAsync(string id, CancellationToken cancellationToken = default)
        {
            Billed.Remove(id);

            return Task.CompletedTask;
        }
    }
}
