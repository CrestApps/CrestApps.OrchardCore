using System.Text.Json;
using CrestApps.OrchardCore.Invoicing.AI;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Invoicing.AI;

/// <summary>
/// The billing tools do what the billing pages do: a deposit is drafted for part of a draft invoice, unbilled charges are
/// listed and added to a draft, usage is recorded once per event id and read back by customer, and a late fee is charged
/// only with Issue invoices and only when one is due.
/// </summary>
public sealed class BillingWorkToolsTests
{
    private static readonly PartyRef _customer = new(PartyKinds.User, "user-1");

    private readonly InvoicingCreditToolContext _context = new();

    [Fact]
    public async Task RequestInvoiceDeposit_DraftsADepositInvoice_AndDeductListsNoneUnpaid()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var draft = await harness.CreateDraftAsync(BillToCustomer);

        // Act
        var both = await _context.InvokeAsync(harness, new RequestInvoiceDepositTool(), new() { ["invoice"] = draft.ItemId, ["percent"] = 50m, ["amount"] = 10m });
        var asked = await _context.InvokeAsync(harness, new RequestInvoiceDepositTool(), new() { ["invoice"] = draft.ItemId, ["percent"] = 50m });
        var deducted = await _context.InvokeAsync(harness, new DeductInvoiceDepositTool(), new() { ["invoice"] = draft.ItemId });

        // Assert
        var deposit = await harness.FindInvoiceAsync(JsonElement.Parse(asked).GetProperty("depositInvoiceId").GetString());

        Assert.Equal("Nothing was drafted: give either percent or amount, as a number.", both);
        Assert.Equal((InvoiceStatus.Draft, 50m), (deposit.Status, deposit.Totals.Total));
        Assert.False(JsonElement.Parse(deducted).GetProperty("deducted").GetBoolean());
    }

    [Fact]
    public async Task AddBillableChargesToInvoice_ListsTheCustomersCharges_ThenAddsTheChosenOne()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var draft = await harness.CreateDraftAsync(BillToCustomer);
        var charge = await AddChargeAsync(harness, "Parking", 12m);

        // Act
        var listed = await _context.InvokeAsync(harness, new AddBillableChargesToInvoiceTool(), new() { ["invoice"] = draft.ItemId });
        var added = await _context.InvokeAsync(harness, new AddBillableChargesToInvoiceTool(), new() { ["invoice"] = draft.ItemId, ["charges"] = new[] { charge.ItemId } });

        // Assert
        var stored = await harness.FindInvoiceAsync(draft.ItemId);

        Assert.Equal(charge.ItemId, Assert.Single(JsonElement.Parse(listed).GetProperty("charges").EnumerateArray()).GetProperty("id").GetString());
        Assert.Equal(1, JsonElement.Parse(added).GetProperty("added").GetInt32());
        Assert.Contains(stored.Lines, line => line.Name == "Parking");
    }

    [Fact]
    public async Task RecordMeterUsage_RecordsOncePerEventId_AndGetMeterUsageSumsItByCustomer()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        await harness.InScopeAsync(async services =>
        {
            var meters = services.GetRequiredService<IUsageMeterManager>();
            var meter = await meters.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            meter.Name = "API calls";
            meter.Code = "api-calls";
            await meters.CreateAsync(meter, TestContext.Current.CancellationToken);

            return meter;
        });

        var usage = new Dictionary<string, object> { ["meter"] = "api-calls", ["customer"] = _customer.ToString(), ["quantity"] = 40m, ["eventId"] = "evt-1" };

        // Act
        var first = await _context.InvokeAsync(harness, new RecordMeterUsageTool(), usage);
        var again = await _context.InvokeAsync(harness, new RecordMeterUsageTool(), usage);
        var read = await _context.InvokeAsync(harness, new GetMeterUsageTool(), new() { ["meter"] = "api-calls" });

        // Assert
        var byCustomer = Assert.Single(JsonElement.Parse(read).GetProperty("byCustomer").EnumerateArray());

        Assert.True(JsonElement.Parse(first).GetProperty("recorded").GetBoolean());
        Assert.False(JsonElement.Parse(again).GetProperty("recorded").GetBoolean());
        Assert.Equal((_customer.ToString(), 40m), (byCustomer.GetProperty("customer").GetString(), byCustomer.GetProperty("quantity").GetDecimal()));
    }

    [Fact]
    public async Task AssessLateFee_NeedsIssueInvoices_AndSaysWhenNoFeeIsDue()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var issued = await InvoicingCreditToolContext.IssueInvoiceAsync(harness);

        // Act
        var denied = await _context.InvokeAsync(harness, new AssessLateFeeTool(), new() { ["invoice"] = issued.Number }, InvoicingCreditToolContext.AllBut(InvoicingPermissions.IssueInvoices));
        var answer = await _context.InvokeAsync(harness, new AssessLateFeeTool(), new() { ["invoice"] = issued.Number });

        // Assert
        Assert.Contains("not allowed", denied, StringComparison.Ordinal);
        Assert.False(JsonElement.Parse(answer).GetProperty("charged").GetBoolean());
    }

    [Fact]
    public async Task AddTimeToInvoice_AddsThePersonsUnbilledTimeInTheRange_AtTheRate()
    {
        // Arrange
        var time = new FakeTimeSource();
        await using var harness = await InvoicingTestHarness.CreateAsync(configureServices: services => services.AddScoped<IBillableSource>(_ => time));
        var draft = await harness.CreateDraftAsync(BillToCustomer);

        // Act
        var noRate = await _context.InvokeAsync(harness, new AddTimeToInvoiceTool(), new() { ["invoice"] = draft.ItemId, ["userId"] = "tech-1", ["hourlyRate"] = 0m });
        var answer = await _context.InvokeAsync(harness, new AddTimeToInvoiceTool(), new() { ["invoice"] = draft.ItemId, ["userId"] = "tech-1", ["from"] = "2026-11-01", ["through"] = "2026-11-10", ["hourlyRate"] = 80m });

        // Assert
        var stored = await harness.FindInvoiceAsync(draft.ItemId);

        Assert.StartsWith("Nothing was added: give the user's id and an hourly rate", noRate);
        Assert.Equal(1, JsonElement.Parse(answer).GetProperty("added").GetInt32());
        Assert.Contains(stored.Lines, line => line.Name == "Site visit" && line.Quantity == 2m && line.UnitPrice == 80m);
        Assert.Equal(["entry-1"], time.Billed);
        Assert.Equal(("tech-1", 80m), (time.LastQuery.UserId, time.LastQuery.HourlyRate));
    }

    [Fact]
    public async Task AddTimeToInvoice_SaysHowManyEntriesItLeftOut_AndAddsThemWhenCalledAgain()
    {
        // Arrange
        var time = new FakeTimeSource { Entries = [.. Enumerable.Range(1, 260).Select(index => $"entry-{index}")] };
        await using var harness = await InvoicingTestHarness.CreateAsync(configureServices: services => services.AddScoped<IBillableSource>(_ => time));
        var draft = await harness.CreateDraftAsync(BillToCustomer);
        var arguments = new Dictionary<string, object> { ["invoice"] = draft.ItemId, ["userId"] = "tech-1", ["hourlyRate"] = 80m };

        // Act
        var first = JsonElement.Parse(await _context.InvokeAsync(harness, new AddTimeToInvoiceTool(), arguments));
        var second = JsonElement.Parse(await _context.InvokeAsync(harness, new AddTimeToInvoiceTool(), arguments));

        // Assert
        Assert.Equal((200, 60), (first.GetProperty("added").GetInt32(), first.GetProperty("leftOut").GetInt32()));
        Assert.Contains("60 more unbilled entries were left out", first.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.Equal(60, second.GetProperty("added").GetInt32());
        Assert.False(second.TryGetProperty("leftOut", out _));
        Assert.Equal(time.Entries, time.Billed);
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

    private sealed class FakeTimeSource : IBillableSource
    {
        public List<string> Entries { get; init; } = ["entry-1"];

        public List<string> Billed { get; } = [];

        public BillableQuery LastQuery { get; private set; }

        public string Type => AddTimeToInvoiceTool.TimeSource;

        public Task<IReadOnlyList<BillableCandidate>> ListUnbilledAsync(BillableQuery query, CancellationToken cancellationToken = default)
        {
            LastQuery = query;

            IReadOnlyList<BillableCandidate> candidates = query.UserId == "tech-1" && query.HourlyRate is > 0m
                ? [.. Entries.Except(Billed).Select(id => new BillableCandidate { Source = Type, Id = id, Date = new DateOnly(2026, 11, 5), Kind = DocumentLineKind.Time, Description = "Site visit", Quantity = 2m, Unit = "hours", UnitPrice = query.HourlyRate.Value, Currency = query.Currency })]
                : [];

            return Task.FromResult(candidates);
        }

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
