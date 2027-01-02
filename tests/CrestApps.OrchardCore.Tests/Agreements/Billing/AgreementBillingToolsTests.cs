using System.Globalization;
using System.Text.Json;
using CrestApps.Core;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Invoicing;
using CrestApps.OrchardCore.Agreements.Invoicing.AI;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Invoicing.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.AI.Access;
using CrestApps.OrchardCore.Tests.Invoicing.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static CrestApps.OrchardCore.Tests.Agreements.Billing.AgreementBillingKit;

namespace CrestApps.OrchardCore.Tests.Agreements.Billing;

/// <summary>
/// The agreement billing tools: the preview says what the billing then makes, to the cent, leaves out what was billed, and
/// gives a reason for everything that isn't billed; billing makes each invoice once.
/// </summary>
public sealed class AgreementBillingToolsTests
{
    private readonly InvoicingCreditToolContext _context = new();

    [Fact]
    public async Task TheApprovalCard_SaysWhatIsBilled_AndBillsNothing()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line("backup", 33.33m, 3, timing: AdditionTiming.Arrears)]);
        var sentence = new ToolCallSentence<AgreementBillingCallDescriber>(BillAgreementsTool.TheName);

        // Act
        var nothing = await _context.InvokeAsync(kit.Harness, sentence, [], services: Directory());
        kit.Now = new DateTime(2026, 11, 30, 15, 0, 0, DateTimeKind.Utc);
        var due = await _context.InvokeAsync(kit.Harness, sentence, new() { ["agreementId"] = agreement.ItemId }, services: Directory());
        var unknown = await _context.InvokeAsync(kit.Harness, sentence, new() { ["agreementId"] = "none" }, services: Directory());

        // Assert
        Assert.Equal("Nothing is due that can be billed, so no invoice will be made.", nothing);
        Assert.StartsWith("Issue 1 invoice of $99.99 USD for the agreements that are due: ", due, StringComparison.Ordinal);
        Assert.Equal("This will be refused: the agreement was not found.", unknown);
        Assert.Empty(await kit.InvoicesAsync());
    }

    [Fact]
    public async Task ThePreview_IsWhatIsBilled_AndNothingIsBilledTwice()
    {
        // Arrange: two agreements whose billing wasn't started by their activation, one with a line of each timing.
        await using var kit = await CreateAsync();
        var first = await kit.CreateAgreementAsync(item => item.Additions = [Line(), Line("backup", 33.33m, 3, timing: AdditionTiming.Arrears)]);
        var second = await kit.CreateAgreementAsync(item => item.Additions = [Line("hosting", 80m, timing: AdditionTiming.Arrears)]);

        kit.Now = new DateTime(2026, 11, 30, 15, 0, 0, DateTimeKind.Utc);

        var before = await kit.InvoicesAsync();

        // Act
        var preview = await InvokeAsync(kit, new PreviewAgreementBillingTool());
        var afterPreview = await kit.InvoicesAsync();
        var unseen = await _context.InvokeAsync(kit.Harness, new BillAgreementsTool(), [], services: Directory());
        var billed = await InvokeAsync(kit, new BillAgreementsTool(), TokenOf(preview));
        var made = (await kit.InvoicesAsync()).ExceptBy(before.Select(invoice => invoice.ItemId), invoice => invoice.ItemId).ToList();
        var again = await InvokeAsync(kit, new BillAgreementsTool(), TokenOf(preview));
        var left = await InvokeAsync(kit, new PreviewAgreementBillingTool());

        // Assert: November of the line billed in advance was billed when the agreement was activated.
        Assert.Equal(300m, Assert.Single(before).Totals.Total);
        Assert.Equal(before.Count, afterPreview.Count);
        Assert.Equal([(first.ItemId, 99.99m), (second.ItemId, 80m)], Agreements(preview).Select(agreement => (agreement.GetProperty("id").GetString(), agreement.GetProperty("total").GetDecimal())).OrderByDescending(total => total.Item2));
        Assert.Equal(179.99m, preview.GetProperty("totalsToInvoice")[0].GetProperty("total").GetDecimal());
        Assert.Equal([80m, 99.99m], made.Select(invoice => invoice.Totals.Total).Order());
        Assert.Equal(made.Select(invoice => invoice.ItemId).Order(StringComparer.Ordinal), billed.GetProperty("invoices").EnumerateArray().Select(invoice => invoice.GetProperty("id").GetString()).Order(StringComparer.Ordinal));
        Assert.Equal((0, "Nothing was due that could be billed, so no invoice was made."), (again.GetProperty("invoiceCount").GetInt32(), again.GetProperty("message").GetString()));
        Assert.All(Agreements(left), agreement => Assert.Equal(0m, agreement.GetProperty("total").GetDecimal()));
        Assert.Equal(2, made.Count);
        Assert.StartsWith("Nothing was billed: call previewAgreementBilling first", unseen, StringComparison.Ordinal);
        Assert.False(left.TryGetProperty("previewToken", out var token) && token.ValueKind == JsonValueKind.String);
    }

    [Fact]
    public async Task WhatChangedSinceThePreview_IsNotBilled()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line(timing: AdditionTiming.Arrears)]);

        kit.Now = new DateTime(2026, 11, 30, 15, 0, 0, DateTimeKind.Utc);

        var preview = await InvokeAsync(kit, new PreviewAgreementBillingTool());

        // Act
        await kit.ChangeAsync(agreement.ItemId, item => item.Additions[0].UnitPrice = 900m);
        var refused = await _context.InvokeAsync(kit.Harness, new BillAgreementsTool(), TokenOf(preview), services: Directory());

        // Assert
        Assert.StartsWith("Nothing was billed: the previewToken was issued for other arguments, or something changed", refused, StringComparison.Ordinal);
        Assert.Empty(await kit.InvoicesAsync());
    }

    [Fact]
    public async Task ThePreview_LooksAhead_AndSaysWhatWaitsForApproval()
    {
        // Arrange
        await using var kit = await CreateAsync();
        await kit.SetApprovalAsync(250m);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line(), Line("hosting", 80m, timing: AdditionTiming.Arrears)]);

        // Act
        var preview = Assert.Single(Agreements(await InvokeAsync(kit, new PreviewAgreementBillingTool(), new() { ["agreementId"] = agreement.ItemId, ["through"] = "2026-12-31" })));
        var invoices = preview.GetProperty("invoicesToCome").EnumerateArray().Select(invoice => (invoice.GetProperty("dueDate").GetString(), invoice.GetProperty("total").GetDecimal(), invoice.TryGetProperty("needsApproval", out var needs) && needs.ValueKind == JsonValueKind.True)).ToList();

        // Assert
        Assert.Equal([("2026-11-30", 80m, false), ("2026-12-01", 300m, true), ("2026-12-31", 80m, false)], invoices);
        Assert.Equal("paid by hand", preview.GetProperty("collected").GetString());
    }

    [Fact]
    public async Task EverythingThatIsNotBilled_HasItsReason()
    {
        // Arrange: hours past the allowance without a rate, a month before the first day billed, a suspended agreement and a
        // draft.
        await using var kit = await CreateAsync();
        var hours = await kit.CreateAgreementAsync(item => item.ClosedPeriods = [Closed("hours", new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 12), 90, rate: null)]);
        var late = await kit.CreateAgreementAsync(item =>
        {
            item.Additions = [Line(timing: AdditionTiming.Arrears)];
            item.StartDate = new DateOnly(2026, 9, 1);
            item.Put(new AgreementBillingTerms { BillFrom = new DateOnly(2026, 11, 1) });
        });
        var suspended = await kit.CreateAgreementAsync(item => item.Additions = [Line("hosting", timing: AdditionTiming.Arrears)]);
        var draft = await kit.CreateAgreementAsync(item => (item.Status, item.Additions) = (AgreementStatus.Draft, [Line()]));
        await kit.SyncAsync(hours.ItemId);
        await kit.ApplyAsync(suspended.ItemId, AgreementAction.Suspend);

        // Act
        var notBilled = new List<string>();

        foreach (var id in new[] { hours.ItemId, late.ItemId, suspended.ItemId, draft.ItemId })
        {
            var agreement = Assert.Single(Agreements(await InvokeAsync(kit, new PreviewAgreementBillingTool(), new() { ["agreementId"] = id })));

            Assert.Equal(0m, agreement.GetProperty("total").GetDecimal());
            notBilled.Add(agreement.TryGetProperty("notBilled", out var skipped) && skipped.ValueKind == JsonValueKind.Array
                ? string.Create(CultureInfo.InvariantCulture, $"{skipped[0].GetProperty("description")}: {skipped[0].GetProperty("reason")} ({skipped[0].GetProperty("times")})")
                : agreement.GetProperty("problems")[0].GetString());
        }

        var refused = await InvokeAsync(kit, new BillAgreementsTool(), new() { ["agreementId"] = draft.ItemId });

        // Assert
        Assert.Equal(
            [
                "Support hours: These hours are past what the agreement includes, and it has no overage rate. (1)",
                "support: It was due before 2026-11-01, the first day the agreement is billed. (2)",
                "The agreement is suspended, so nothing of it is billed until it is resumed.",
                "Only an active agreement is billed. Activate it first.",
            ],
            notBilled);
        Assert.Equal((0, "Only an active agreement is billed. Activate it first."), (refused.GetProperty("invoiceCount").GetInt32(), refused.GetProperty("problems")[0].GetProperty("problems")[0].GetString()));
    }

    [Fact]
    public async Task WhatCanBeBilledNow_IsShownToday_HoweverFarThePreviewLooks()
    {
        // Arrange: hours past the allowance and the rest of November's line can be billed now, December's line later.
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(
            item =>
            {
                item.Additions = [Line("hosting", 80m, timing: AdditionTiming.Arrears)];
                item.ClosedPeriods = [Closed("hours", new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 12), 90, rate: 100m)];
                item.Put(new AgreementBillingTerms { BillFrom = new DateOnly(2026, 11, 1) });
            },
            tell: false);
        kit.Now = kit.Now.AddHours(2);
        var made = await kit.InvoicesAsync();

        // Act
        var today = Assert.Single(Agreements(await InvokeAsync(kit, new PreviewAgreementBillingTool(), new() { ["agreementId"] = agreement.ItemId })));
        var later = Assert.Single(Agreements(await InvokeAsync(kit, new PreviewAgreementBillingTool(), new() { ["agreementId"] = agreement.ItemId, ["through"] = "2026-12-31" })));

        // Assert
        var now = Assert.Single(Invoices(today));

        Assert.Empty(made);
        Assert.Equal("2026-11-13", now.Date);
        Assert.Equal([now, ("2026-11-30", 80m), ("2026-12-31", 80m)], Invoices(later));
    }

    [Fact]
    public async Task ChargesWhoseRunIsOver_AreOneInvoice_AsTheyAreBilled()
    {
        // Arrange: two lines of the same day whose plans have moved on, so they are billed together, above the approval
        // amount that neither reaches alone.
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line("support", 600m, timing: AdditionTiming.Arrears), Line("hosting", 600m, frequency: AdditionFrequency.Quarter)]);
        kit.Now = new DateTime(2026, 11, 30, 15, 0, 0, DateTimeKind.Utc);
        await kit.SetApprovalAsync(1000m);
        await kit.ChangeAsync(agreement.ItemId, item => item.Additions.Add(Line("backup", 600m, frequency: AdditionFrequency.Year, timing: AdditionTiming.Advance)));
        var before = await kit.InvoicesAsync();

        // Act
        var preview = await InvokeAsync(kit, new PreviewAgreementBillingTool());
        await InvokeAsync(kit, new BillAgreementsTool(), TokenOf(preview));
        var made = (await kit.InvoicesAsync()).ExceptBy(before.Select(invoice => invoice.ItemId), invoice => invoice.ItemId).ToList();

        // Assert
        var shown = Assert.Single(Agreements(preview)).GetProperty("invoicesToCome").EnumerateArray()
            .Select(invoice => (invoice.GetProperty("total").GetDecimal(), invoice.TryGetProperty("needsApproval", out var needs) && needs.ValueKind == JsonValueKind.True));

        Assert.NotEmpty(made);
        Assert.Equal(made.Select(invoice => (invoice.Totals.Total, invoice.Status == InvoiceStatus.PendingApproval)).Order(), shown.Order());
    }

    [Fact]
    public async Task AnAgreementThatWasJustActivated_GetsNoTokenThatBillsNothing()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => (item.Additions, item.StartDate) = ([Line()], new DateOnly(2026, 11, 13)), tell: false);

        // Act
        var early = await InvokeAsync(kit, new PreviewAgreementBillingTool(), new() { ["agreementId"] = agreement.ItemId });
        kit.Now = kit.Now.AddHours(2);
        var settled = await InvokeAsync(kit, new PreviewAgreementBillingTool(), new() { ["agreementId"] = agreement.ItemId });

        // Assert
        Assert.StartsWith("The agreement was activated or changed less than an hour ago", Assert.Single(Agreements(early)).GetProperty("problems")[0].GetString(), StringComparison.Ordinal);
        Assert.False(early.TryGetProperty("previewToken", out var token) && token.ValueKind == JsonValueKind.String);
        Assert.Single(Invoices(Assert.Single(Agreements(settled))));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ADraftLeftBehind_AndWhereTheInvoicesAreSent_AreShown_AndTheDraftIsIssued_OrWaitsForItsApproval(bool needsApproval)
    {
        // Arrange: the billing stopped after it made its invoice.
        await using var kit = await CreateAsync(new AgreementBillingSettings { SendInvoices = true }, approvalThreshold: needsApproval ? 60m : null);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()], tell: false);
        kit.Now = kit.Now.AddHours(2);
        var draft = await kit.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IInvoiceManager>();
            var invoice = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            invoice.BillTo = new DocumentParty { Party = new PartyRef(PartyKinds.Account, AccountId), Contact = new() { Name = "Contoso", Email = "ap@contoso.example" } };
            invoice.Currency = "USD";
            invoice.Lines.Add(new DocumentLine { Id = "left", Name = "October", Quantity = 1m, UnitPrice = 70m });
            invoice.Totals.Total = 70m;
            await manager.CreateAsync(invoice, TestContext.Current.CancellationToken);

            return invoice;
        });
        await kit.SyncAsync(agreement.ItemId);
        await kit.RunAsync(async services =>
        {
            var store = services.GetRequiredService<CrestApps.OrchardCore.Agreements.Invoicing.Services.AgreementBillingStore>();
            var record = await store.FindByIdAsync(agreement.ItemId, TestContext.Current.CancellationToken);
            record.Invoices.Add(new AgreementBillingInvoice { InvoiceId = draft.ItemId });
            await store.UpdateAsync(record, TestContext.Current.CancellationToken);

            return true;
        });

        // Act
        var preview = await InvokeAsync(kit, new PreviewAgreementBillingTool());
        var billed = await InvokeAsync(kit, new BillAgreementsTool(), TokenOf(preview));

        // Assert
        var shown = Assert.Single(Agreements(preview));
        var left = Assert.Single(shown.GetProperty("draftsToIssue").EnumerateArray());

        Assert.True(shown.GetProperty("emailedWhenIssued").GetBoolean());
        Assert.Equal((draft.ItemId, 70m, false), (left.GetProperty("id").GetString(), left.GetProperty("total").GetDecimal(), left.GetProperty("charged").GetBoolean()));

        // The customer has the one, and the other only waits for its approver.
        var (told, other) = needsApproval ? ("draftsWaitingForApproval", "draftsIssued") : ("draftsIssued", "draftsWaitingForApproval");

        Assert.Equal(draft.ItemId, Assert.Single(billed.GetProperty(told).EnumerateArray()).GetProperty("id").GetString());
        Assert.False(billed.TryGetProperty(other, out var none) && none.ValueKind == JsonValueKind.Array);
        Assert.Equal(needsApproval, billed.GetProperty("message").GetString().Contains("submitted for approval", StringComparison.Ordinal));
        Assert.Equal(needsApproval ? InvoiceStatus.PendingApproval : InvoiceStatus.Open, (await kit.InvoicesAsync()).Single(invoice => invoice.ItemId == draft.ItemId).Status);
    }

    [Fact]
    public async Task OneAgreementThatCannotBeWorkedOut_IsSaid_AndTheOthersAreBilled()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var broken = await kit.CreateAgreementAsync(item => item.Additions = [Line(timing: AdditionTiming.Arrears)]);
        var good = await kit.CreateAgreementAsync(item => item.Additions = [Line("hosting", 80m, timing: AdditionTiming.Arrears)]);
        kit.Now = new DateTime(2026, 11, 30, 15, 0, 0, DateTimeKind.Utc);
        var services = Directory();
        services[typeof(ILoggerFactory)] = NullLoggerFactory.Instance;
        services[typeof(IAgreementBillingForecaster)] = new FailingForecaster(kit, broken.ItemId);

        // Act
        var preview = JsonSerializer.Deserialize<JsonElement>(await _context.InvokeAsync(kit.Harness, new PreviewAgreementBillingTool(), [], services: services));
        var billed = JsonSerializer.Deserialize<JsonElement>(await _context.InvokeAsync(kit.Harness, new BillAgreementsTool(), TokenOf(preview), services: services));

        // Assert
        Assert.StartsWith("What it comes to couldn't be worked out", Agreements(preview).Single(agreement => agreement.GetProperty("id").GetString() == broken.ItemId).GetProperty("problems")[0].GetString(), StringComparison.Ordinal);
        Assert.Equal(good.ItemId, Assert.Single(billed.GetProperty("invoices").EnumerateArray()).GetProperty("agreementId").GetString());
        Assert.Equal(broken.ItemId, Assert.Single(billed.GetProperty("problems").EnumerateArray()).GetProperty("agreementId").GetString());
    }

    [Fact]
    public async Task AVoidedInvoice_IsSaid_AndNotBilledAgain()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var invoice = Assert.Single(await kit.InvoicesAsync());
        var voided = await kit.RunAsync(services => services.GetRequiredService<IInvoiceCommandService>().VoidAsync(invoice.ItemId, "Wrong", TestContext.Current.CancellationToken));
        await kit.SyncAsync(agreement.ItemId);

        // Act
        var preview = Assert.Single(Agreements(await InvokeAsync(kit, new PreviewAgreementBillingTool())));

        // Assert
        Assert.True(voided.Succeeded, string.Join(" ", voided.Errors));
        Assert.Equal(0m, preview.GetProperty("total").GetDecimal());
        Assert.Equal(invoice.ItemId, preview.GetProperty("voidedInvoices")[0].GetProperty("id").GetString());
    }

    [Theory]
    [InlineData("nobody", null, "No agreement has that id.")]
    [InlineData(null, "31/12/2026", "Write through as yyyy-MM-dd.")]
    [InlineData(null, "2026-10-31", "through is a day from today (2026-11-13) until a year from now.")]
    public async Task WhatCannotBePreviewed_IsSaid(string agreementId, string through, string expected)
    {
        // Arrange
        await using var kit = await CreateAsync();

        // Act
        var answer = await _context.InvokeAsync(kit.Harness, new PreviewAgreementBillingTool(), new() { ["agreementId"] = agreementId, ["through"] = through }, services: Directory());

        // Assert
        Assert.StartsWith(expected, answer, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(PreviewAgreementBillingTool.TheName, "ViewAgreements,ViewAgreementFinancials,ViewInvoices", true)]
    [InlineData(PreviewAgreementBillingTool.TheName, "ViewAgreements,ViewInvoices", false)]
    [InlineData(PreviewAgreementBillingTool.TheName, "ViewAgreements,ViewAgreementFinancials", false)]
    [InlineData(BillAgreementsTool.TheName, "ManageAgreements,IssueInvoices,ViewAgreementFinancials,ViewInvoices", true)]
    [InlineData(BillAgreementsTool.TheName, "ManageAgreements,IssueInvoices,ViewInvoices", false)]
    [InlineData(BillAgreementsTool.TheName, "ManageAgreements,IssueInvoices,ViewAgreementFinancials", false)]
    [InlineData(BillAgreementsTool.TheName, "ManageAgreements", false)]
    [InlineData(BillAgreementsTool.TheName, "IssueInvoices", false)]
    public async Task TheTools_NeedWhatThePageNeeds(string tool, string held, bool expected)
    {
        // Arrange
        using var services = AgentToolTestContext.CreateServices(authorize: (permission, _) => held.Split(',').Contains(permission.Name)).BuildServiceProvider();

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(tool, services, []);

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }

    private async Task<JsonElement> InvokeAsync(AgreementBillingKit kit, AIFunction tool, Dictionary<string, object> values = null)
    {
        var answer = await _context.InvokeAsync(kit.Harness, tool, values ?? [], services: Directory());

        Assert.True(answer.StartsWith('{'), answer);

        return JsonSerializer.Deserialize<JsonElement>(answer);
    }

    private static Dictionary<Type, object> Directory()
        => new() { [typeof(IPartyDirectory)] = Mock.Of<IPartyDirectory>(directory => directory.GetNameAsync(It.IsAny<PartyRef>(), It.IsAny<CancellationToken>()) == Task.FromResult("Contoso")) };

    private static Dictionary<string, object> TokenOf(JsonElement preview)
        => new() { ["previewToken"] = preview.GetProperty("previewToken").GetString() };

    private static List<JsonElement> Agreements(JsonElement answer)
        => [.. answer.GetProperty("agreements").EnumerateArray()];

    private static List<(string Date, decimal Total)> Invoices(JsonElement agreement)
        => [.. agreement.GetProperty("invoicesToCome").EnumerateArray().Select(invoice => (invoice.GetProperty("dueDate").GetString(), invoice.GetProperty("total").GetDecimal()))];

    private sealed class FailingForecaster : IAgreementBillingForecaster
    {
        private readonly AgreementBillingKit _kit;
        private readonly string _failing;

        public FailingForecaster(AgreementBillingKit kit, string failing)
        {
            _kit = kit;
            _failing = failing;
        }

        public Task<AgreementBillingForecast> ForecastAsync(Agreement agreement, DateOnly until, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<AgreementBillingPreview> PreviewAsync(string agreementId, DateOnly until, CancellationToken cancellationToken = default)
            => agreementId == _failing
                ? throw new InvalidOperationException("Broken")
                : _kit.RunAsync(services => services.GetRequiredService<IAgreementBillingForecaster>().PreviewAsync(agreementId, until, cancellationToken));
    }
}
