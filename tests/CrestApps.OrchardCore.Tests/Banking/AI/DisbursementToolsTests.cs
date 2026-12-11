using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Banking.AI;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.AI;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.Tests.Disbursements;
using Microsoft.Extensions.Localization;
using DisbursementsAIToolsStartup = CrestApps.OrchardCore.Banking.Disbursements.AIToolsStartup;

namespace CrestApps.OrchardCore.Tests.Banking.AI;

/// <summary>
/// The disbursement tools: money going out recorded by check or to a saved bank account chosen by id, batched for a
/// provider, released, settled (never a batch its provider settles by itself), cancelled and reopened, listed with the
/// provider and the bank's return codes, each through the disbursement service and the pages' permissions.
/// </summary>
public sealed class DisbursementToolsTests
{
    [Fact]
    public async Task TheTools_RefuseACallerWhoIsNotSignedIn_OrWithoutThePagesPermission()
    {
        // Arrange
        var context = new DisbursementsTestContext();
        var disbursement = await context.AchAsync(await context.OriginAsync(), await context.PayeeAsync());
        using var viewer = BankingAIToolHarness.As(context, "kim", DisbursementsPermissions.ViewDisbursements);
        using var anonymous = BankingAIToolHarness.Services(context, BankingAIToolHarness.Anonymous(), DisbursementsPermissions.ManageDisbursements);

        // Act
        var answers = new[]
        {
            await BankingAIToolHarness.InvokeAsync(new ListDisbursementsTool(), anonymous),
            await BankingAIToolHarness.InvokeAsync(new ListDisbursementBatchesTool(), viewer),
            await BankingAIToolHarness.InvokeAsync(new CancelDisbursementTool(), viewer, ("id", disbursement.ItemId), ("reason", "x")),
            await BankingAIToolHarness.InvokeAsync(new BatchDisbursementsTool(), viewer, ("disbursementIds", new[] { disbursement.ItemId }), ("provider", "Nacha")),
            await BankingAIToolHarness.InvokeAsync(new CreateDisbursementTool(), viewer, ("method", "Check"), ("amount", 10)),
        };
        var list = BankingAIToolHarness.Json(await BankingAIToolHarness.InvokeAsync(new ListDisbursementsTool(), viewer));

        // Assert
        Assert.All(answers, answer => Assert.Equal(BankingAIToolBase.NotAllowedMessage, answer));
        Assert.Equal(1, list.GetProperty("total").GetInt32());
        Assert.Equal(DisbursementStatus.Pending, (await context.Manager.FindByIdAsync(disbursement.ItemId, TestContext.Current.CancellationToken)).Status);
    }

    [Fact]
    public async Task CreateBatchReleaseAndSettle_SendAPaymentToASavedAccount_AndListItsReturnCode()
    {
        // Arrange
        var context = new DisbursementsTestContext();
        var origin = await context.OriginAsync();
        var payee = await context.PayeeAsync("444498765432");
        using var services = BankingAIToolHarness.As(context, "pat", DisbursementsPermissions.ManageDisbursements, DisbursementsPermissions.ViewDisbursements);

        // Act
        var noAccount = await BankingAIToolHarness.InvokeAsync(new CreateDisbursementTool(), services, ("method", "Ach"), ("amount", 100), ("sourceBankAccountId", origin.ItemId));
        var badMethod = await BankingAIToolHarness.InvokeAsync(new CreateDisbursementTool(), services, ("method", "Wire"), ("amount", 100));
        var created = BankingAIToolHarness.Json(await BankingAIToolHarness.InvokeAsync(
            new CreateDisbursementTool(),
            services,
            ("method", "Ach"),
            ("amount", "250.75"),
            ("sourceBankAccountId", origin.ItemId),
            ("destinationBankAccountId", payee.ItemId),
            ("memo", "Expense refund")));
        var id = created.GetProperty("id").GetString();
        var batched = BankingAIToolHarness.Json(await BankingAIToolHarness.InvokeAsync(new BatchDisbursementsTool(), services, ("disbursementIds", new[] { id }), ("provider", "Nacha"), ("effectiveDate", "2026-11-20")));
        var batchId = batched.GetProperty("id").GetString();
        var released = BankingAIToolHarness.Json(await BankingAIToolHarness.InvokeAsync(new ReleaseDisbursementBatchTool(), services, ("id", batchId)));
        var trace = (await context.Manager.FindByIdAsync(id, TestContext.Current.CancellationToken)).TraceNumber;

        await context.Service.ApplyReturnsAsync([new DisbursementReturn(trace, "R01", "Insufficient funds")], TestContext.Current.CancellationToken);

        var list = await BankingAIToolHarness.InvokeAsync(new ListDisbursementsTool(), services);
        var batches = await BankingAIToolHarness.InvokeAsync(new ListDisbursementBatchesTool(), services);
        var settled = BankingAIToolHarness.Json(await BankingAIToolHarness.InvokeAsync(new SettleDisbursementBatchTool(), services, ("id", batchId)));

        // Assert
        Assert.StartsWith("Nothing was recorded: a deposit goes to the payee's saved bank account.", noAccount, StringComparison.Ordinal);
        Assert.Equal("Nothing was recorded: method is Check, Ach or Manual.", badMethod);
        Assert.Equal(("Pending", 250.75m), (created.GetProperty("status").GetString(), created.GetProperty("amount").GetDecimal()));
        Assert.Equal(("Open", "2026-11-20", 1), (batched.GetProperty("status").GetString(), batched.GetProperty("effectiveDate").GetString(), batched.GetProperty("count").GetInt32()));
        Assert.Equal("Released", released.GetProperty("status").GetString());
        Assert.True(released.GetProperty("hasBankFile").GetBoolean());

        var row = Assert.Single(BankingAIToolHarness.Json(list).GetProperty("disbursements").EnumerateArray());

        Assert.Equal(("Returned", "R01", "Bank file (ACH)"), (row.GetProperty("status").GetString(), row.GetProperty("returnCode").GetString(), row.GetProperty("provider").GetString()));
        Assert.Equal("R01", Assert.Single(BankingAIToolHarness.Json(batches).GetProperty("batches").EnumerateArray()).GetProperty("returned")[0].GetProperty("returnCode").GetString());
        Assert.Equal("Settled", settled.GetProperty("status").GetString());

        foreach (var answer in new[] { list, batches })
        {
            Assert.DoesNotContain("444498765432", answer, StringComparison.Ordinal);
            Assert.DoesNotContain("900000001", answer, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Settle_RefusesABatchItsProviderSettlesByItself()
    {
        // Arrange
        var context = new DisbursementsTestContext(new SelfSettlingProvider());
        var disbursement = await context.AchAsync(await context.OriginAsync(), await context.PayeeAsync());
        using var services = BankingAIToolHarness.As(context, "pat", DisbursementsPermissions.ManageDisbursements, DisbursementsPermissions.ViewDisbursements);
        var batchId = BankingAIToolHarness.Json(await BankingAIToolHarness.InvokeAsync(new BatchDisbursementsTool(), services, ("disbursementIds", new[] { disbursement.ItemId }), ("provider", SelfSettlingProvider.TheName))).GetProperty("id").GetString();

        await BankingAIToolHarness.InvokeAsync(new ReleaseDisbursementBatchTool(), services, ("id", batchId));

        // Act
        var refused = await BankingAIToolHarness.InvokeAsync(new SettleDisbursementBatchTool(), services, ("id", batchId));
        var listed = Assert.Single(BankingAIToolHarness.Json(await BankingAIToolHarness.InvokeAsync(new ListDisbursementBatchesTool(), services)).GetProperty("batches").EnumerateArray());

        // Assert
        Assert.Equal("Nothing was settled: Self-settling transfers settles its batches by itself as the bank reports each payment.", refused);
        Assert.Equal(DisbursementBatchStatus.Released, (await context.Batches.FindByIdAsync(batchId, TestContext.Current.CancellationToken)).Status);
        Assert.True(listed.GetProperty("settlesItself").GetBoolean());
    }

    [Fact]
    public async Task CancelAndReopen_FollowTheBatchRules()
    {
        // Arrange
        var context = new DisbursementsTestContext();
        var origin = await context.OriginAsync();
        var payee = await context.PayeeAsync();
        var first = await context.AchAsync(origin, payee, sourceId: "statement-1");
        var second = await context.AchAsync(origin, payee, sourceId: "statement-2");
        using var services = BankingAIToolHarness.As(context, "pat", DisbursementsPermissions.ManageDisbursements, DisbursementsPermissions.ViewDisbursements);
        var batchId = BankingAIToolHarness.Json(await BankingAIToolHarness.InvokeAsync(new BatchDisbursementsTool(), services, ("disbursementIds", new[] { first.ItemId }), ("provider", "Nacha"))).GetProperty("id").GetString();

        // Act
        var batchedOne = await BankingAIToolHarness.InvokeAsync(new CancelDisbursementTool(), services, ("id", first.ItemId), ("reason", "Paid by check"));
        var noReason = await BankingAIToolHarness.InvokeAsync(new CancelDisbursementTool(), services, ("id", second.ItemId));
        var cancelled = BankingAIToolHarness.Json(await BankingAIToolHarness.InvokeAsync(new CancelDisbursementTool(), services, ("id", second.ItemId), ("reason", "Paid by check")));
        var reopenOpen = await BankingAIToolHarness.InvokeAsync(new ReopenDisbursementBatchTool(), services, ("id", batchId), ("reason", "Nothing sent"));
        var batchCancelled = BankingAIToolHarness.Json(await BankingAIToolHarness.InvokeAsync(new CancelDisbursementBatchTool(), services, ("id", batchId)));
        var settleCancelled = await BankingAIToolHarness.InvokeAsync(new SettleDisbursementBatchTool(), services, ("id", batchId));

        // Assert
        Assert.Contains("cancel its open batch first", batchedOne, StringComparison.Ordinal);
        Assert.Equal("Nothing was cancelled: give the reason, in the user's words.", noReason);
        Assert.Equal("Canceled", cancelled.GetProperty("status").GetString());
        Assert.Equal(DisbursementStatus.Canceled, (await context.Manager.FindByIdAsync(second.ItemId, TestContext.Current.CancellationToken)).Status);
        Assert.Contains("Only a batch left being sent can be reopened.", reopenOpen, StringComparison.Ordinal);
        Assert.Equal("Canceled", batchCancelled.GetProperty("status").GetString());
        Assert.Equal(DisbursementStatus.Pending, (await context.Manager.FindByIdAsync(first.ItemId, TestContext.Current.CancellationToken)).Status);
        Assert.Contains("Only a released batch can be settled.", settleCancelled, StringComparison.Ordinal);
    }

    [Fact]
    public void TheDisbursementsStartup_RegistersTheTools_WithApprovalOnEveryChange()
    {
        // Act
        var (tools, kinds) = BankingAIToolHarness.Registrations(new DisbursementsAIToolsStartup(BankingAIToolHarness.Localizer<DisbursementsAIToolsStartup>()));

        // Assert
        var expected = new Dictionary<string, bool>
        {
            [ListDisbursementsTool.TheName] = false,
            [ListDisbursementBatchesTool.TheName] = false,
            [BatchDisbursementsTool.TheName] = true,
            [ReleaseDisbursementBatchTool.TheName] = true,
            [CancelDisbursementTool.TheName] = true,
            [CancelDisbursementBatchTool.TheName] = true,
            [CreateDisbursementTool.TheName] = true,
            [SettleDisbursementBatchTool.TheName] = true,
            [ReopenDisbursementBatchTool.TheName] = true,
        };

        Assert.Equal(expected.Keys.Order(StringComparer.Ordinal), tools.Keys.Order(StringComparer.Ordinal));
        Assert.Empty(kinds);

        foreach (var (name, asks) in expected)
        {
            Assert.False(string.IsNullOrWhiteSpace(tools[name].Title));
            Assert.Equal("Banking", tools[name].Category);
            Assert.True(tools[name].IsSelectable());
            Assert.Equal(asks, tools[name].RequiresApproval);
        }

        Assert.Contains("moves the money at once", new ReleaseDisbursementBatchTool().Description, StringComparison.Ordinal);
    }

    // A provider like Plaid Transfer: it sends each payment at once and settles its batches from its own events.
    private sealed class SelfSettlingProvider : IDisbursementProvider
    {
        public const string TheName = "SelfSettling";

        public string Name => TheName;

        public LocalizedString DisplayName => new(TheName, "Self-settling transfers");

        public string Method => DisbursementsConstants.Methods.Ach;

        public bool SettlesItself => true;

        public Task<DisbursementSubmitResult> SubmitAsync(DisbursementBatch batch, IReadOnlyList<Disbursement> disbursements, CancellationToken cancellationToken = default)
            => Task.FromResult(new DisbursementSubmitResult
            {
                Succeeded = true,
                ProviderReference = "transfer-1",
                Statuses = disbursements.ToDictionary(disbursement => disbursement.ItemId, _ => DisbursementStatus.Submitted),
            });
    }
}
