using System.Globalization;
using System.Text.Json;
using CrestApps.Core;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Invoicing;
using CrestApps.OrchardCore.Agreements.Invoicing.AI;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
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
    [InlineData(BillAgreementsTool.TheName, "ManageAgreements,IssueInvoices", true)]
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
}
