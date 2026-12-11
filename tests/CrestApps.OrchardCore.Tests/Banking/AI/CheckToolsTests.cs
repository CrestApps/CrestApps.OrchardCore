using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Banking.AI;
using CrestApps.OrchardCore.Banking.Checks;
using CrestApps.OrchardCore.Banking.Checks.AI;
using CrestApps.OrchardCore.Banking.Checks.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Tests.Disbursements;
using ChecksAIToolsStartup = CrestApps.OrchardCore.Banking.Checks.AIToolsStartup;

namespace CrestApps.OrchardCore.Tests.Banking.AI;

/// <summary>
/// The check register tools: the register listed without any check line or account number, checks issued, changed while
/// they wait to print, voided, reissued, stopped and cleared, and the next number set, each through the check service
/// and refused without the register's permission.
/// </summary>
public sealed class CheckToolsTests
{
    [Fact]
    public async Task TheTools_RefuseACallerWithoutTheRegistersPermission()
    {
        // Arrange
        var context = new DisbursementsTestContext();
        var account = await context.Checks.BusinessAccountAsync();
        var check = await context.Checks.IssueAsync(account);
        using var viewer = BankingAIToolHarness.As(context, "kim", ChecksPermissions.ViewCheckRegister);
        using var anonymous = BankingAIToolHarness.Services(context, BankingAIToolHarness.Anonymous(), ChecksPermissions.ManageChecks);

        // Act
        var answers = new[]
        {
            await BankingAIToolHarness.InvokeAsync(new ListChecksTool(), anonymous),
            await BankingAIToolHarness.InvokeAsync(new IssueCheckTool(), viewer, ("bankAccountId", account.ItemId), ("payeeName", "Lee"), ("amount", 10m)),
            await BankingAIToolHarness.InvokeAsync(new VoidCheckTool(), viewer, ("id", check.ItemId), ("reason", "x")),
            await BankingAIToolHarness.InvokeAsync(new UpdateCheckTool(), viewer, ("id", check.ItemId), ("amount", 5m)),
            await BankingAIToolHarness.InvokeAsync(new SetNextCheckNumberTool(), viewer, ("bankAccountId", account.ItemId), ("nextNumber", 5000)),
        };

        // Assert
        Assert.All(answers, answer => Assert.Equal(BankingAIToolBase.NotAllowedMessage, answer));
        Assert.Single(context.Checks.Store.Entries);
        Assert.Equal(CheckStatus.Issued, check.Status);
    }

    [Fact]
    public async Task IssueAndList_RecordACheck_AndTheRegisterShowsNoNumbersOfTheAccount()
    {
        // Arrange
        var context = new DisbursementsTestContext();
        var account = await context.Checks.BusinessAccountAsync("555512345678");
        var payee = await context.Banking.CreateAsync("444498765432", new PartyRef("Staff", "pat"), "Pat's account");
        using var services = BankingAIToolHarness.As(context, "pat", ChecksPermissions.ManageChecks, ChecksPermissions.ViewCheckRegister);

        // Act
        var issued = BankingAIToolHarness.Json(await BankingAIToolHarness.InvokeAsync(
            new IssueCheckTool(),
            services,
            ("bankAccountId", account.ItemId),
            ("payeeName", "Lee Park"),
            ("amount", "125.50"),
            ("checkDate", "2026-11-20"),
            ("memo", "Refund")));
        var onPayee = await BankingAIToolHarness.InvokeAsync(new IssueCheckTool(), services, ("bankAccountId", payee.ItemId), ("payeeName", "Lee"), ("amount", 10));
        var badAmount = await BankingAIToolHarness.InvokeAsync(new IssueCheckTool(), services, ("bankAccountId", account.ItemId), ("payeeName", "Lee"), ("amount", "ten"));
        var noNumber = await BankingAIToolHarness.InvokeAsync(new IssueCheckTool(), services, ("bankAccountId", account.ItemId), ("payeeName", "Lee"), ("amount", 10), ("numbering", "Handwritten"));
        var list = await BankingAIToolHarness.InvokeAsync(new ListChecksTool(), services, ("bankAccountId", account.ItemId));

        // Assert
        var stored = Assert.Single(context.Checks.Store.Entries);

        Assert.Equal((stored.ItemId, "Lee Park", 125.50m, "2026-11-20"), (issued.GetProperty("id").GetString(), issued.GetProperty("payee").GetString(), issued.GetProperty("amount").GetDecimal(), issued.GetProperty("checkDate").GetString()));
        Assert.Equal(("Lee Park", 125.50m, new DateOnly(2026, 11, 20), "Refund"), (stored.PayeeName, stored.Amount, stored.CheckDate, stored.Memo));
        Assert.StartsWith("Nothing was issued: Checks are drawn only on the business's own bank accounts.", onPayee, StringComparison.Ordinal);
        Assert.Equal("Nothing was issued: give the amount as a number, such as 125.00.", badAmount);
        Assert.Equal("Nothing was issued: give the number written on the check.", noNumber);
        Assert.Equal(1, BankingAIToolHarness.Json(list).GetProperty("total").GetInt32());
        Assert.DoesNotContain("555512345678", list, StringComparison.Ordinal);
        Assert.DoesNotContain(BankingTestContext.ValidRoutingNumber, list, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Update_ChangesACheckThatWaitsToPrint_AndRefusesAPrintedOne()
    {
        // Arrange
        var context = new DisbursementsTestContext();
        var account = await context.Checks.BusinessAccountAsync();
        var waiting = await context.Checks.IssueAsync(account, 100m, "Lee");
        var printed = await context.Checks.IssueAsync(account, 200m, "Kim");
        await context.Checks.Service.MarkPrintedAsync([printed], "run-1", TestContext.Current.CancellationToken);
        using var services = BankingAIToolHarness.As(context, "pat", ChecksPermissions.ManageChecks);

        // Act
        var changed = BankingAIToolHarness.Json(await BankingAIToolHarness.InvokeAsync(new UpdateCheckTool(), services, ("id", waiting.ItemId), ("amount", 150), ("reason", "Typo")));
        var refused = await BankingAIToolHarness.InvokeAsync(new UpdateCheckTool(), services, ("id", printed.ItemId), ("amount", 1));

        // Assert
        Assert.Equal(150m, changed.GetProperty("amount").GetDecimal());
        Assert.Equal(("Lee", 150m), ((await context.Checks.Manager.FindByIdAsync(waiting.ItemId, TestContext.Current.CancellationToken)).PayeeName, (await context.Checks.Manager.FindByIdAsync(waiting.ItemId, TestContext.Current.CancellationToken)).Amount));
        Assert.StartsWith("Nothing was changed: only a check that waits to print", refused, StringComparison.Ordinal);
        Assert.Equal(200m, (await context.Checks.Manager.FindByIdAsync(printed.ItemId, TestContext.Current.CancellationToken)).Amount);
    }

    [Fact]
    public async Task VoidStopClearAndReissue_GoThroughTheCheckRules()
    {
        // Arrange
        var context = new DisbursementsTestContext();
        var account = await context.Checks.BusinessAccountAsync();
        var toVoid = await context.Checks.IssueAsync(account, 10m, "A");
        var toStop = await context.Checks.IssueAsync(account, 20m, "B");
        var toClear = await context.Checks.IssueAsync(account, 30m, "C");
        var toReissue = await context.Checks.IssueAsync(account, 40m, "D");
        await context.Checks.Service.MarkPrintedAsync([toStop, toClear, toReissue], "run-1", TestContext.Current.CancellationToken);
        using var services = BankingAIToolHarness.As(context, "pat", ChecksPermissions.ManageChecks);

        // Act
        var noReason = await BankingAIToolHarness.InvokeAsync(new VoidCheckTool(), services, ("id", toVoid.ItemId));
        var voided = BankingAIToolHarness.Json(await BankingAIToolHarness.InvokeAsync(new VoidCheckTool(), services, ("id", toVoid.ItemId), ("reason", "Wrong payee"), ("voidedOn", "2026-11-14")));
        var stopIssued = await BankingAIToolHarness.InvokeAsync(new StopCheckPaymentTool(), services, ("id", toVoid.ItemId), ("reason", "Lost"));
        var stopped = BankingAIToolHarness.Json(await BankingAIToolHarness.InvokeAsync(new StopCheckPaymentTool(), services, ("id", toStop.ItemId), ("reason", "Lost in the mail")));
        var cleared = BankingAIToolHarness.Json(await BankingAIToolHarness.InvokeAsync(new SetCheckClearedTool(), services, ("id", toClear.ItemId), ("clearedOn", "2026-11-18")));
        var uncleared = BankingAIToolHarness.Json(await BankingAIToolHarness.InvokeAsync(new SetCheckClearedTool(), services, ("id", toClear.ItemId), ("cleared", false), ("reason", "Bank error")));
        var reissued = BankingAIToolHarness.Json(await BankingAIToolHarness.InvokeAsync(new ReissueCheckTool(), services, ("id", toReissue.ItemId), ("reason", "Torn")));

        // Assert
        Assert.Equal("Nothing was voided: give the reason, in the user's words.", noReason);
        Assert.Equal(("Voided", "2026-11-14"), (voided.GetProperty("status").GetString(), voided.GetProperty("voidedOn").GetString()));
        Assert.Equal(("Wrong payee", new DateOnly(2026, 11, 14)), ((await context.Checks.Manager.FindByIdAsync(toVoid.ItemId, TestContext.Current.CancellationToken)).StatusReason, (await context.Checks.Manager.FindByIdAsync(toVoid.ItemId, TestContext.Current.CancellationToken)).VoidedOn.Value));
        Assert.StartsWith("Nothing was recorded:", stopIssued, StringComparison.Ordinal);
        Assert.Equal("StopPayment", stopped.GetProperty("status").GetString());
        Assert.Equal(CheckStatus.StopPayment, (await context.Checks.Manager.FindByIdAsync(toStop.ItemId, TestContext.Current.CancellationToken)).Status);
        Assert.Equal(("Cleared", "2026-11-18"), (cleared.GetProperty("status").GetString(), cleared.GetProperty("clearedOn").GetString()));
        Assert.Equal("Printed", uncleared.GetProperty("status").GetString());
        Assert.Equal(toReissue.ItemId, reissued.GetProperty("replaces").GetString());
        Assert.Equal(CheckStatus.Reissued, (await context.Checks.Manager.FindByIdAsync(toReissue.ItemId, TestContext.Current.CancellationToken)).Status);
        Assert.Equal(5, context.Checks.Store.Entries.Count);
    }

    [Fact]
    public async Task SetNextNumber_OnlyForTheBusinessAccounts_AndNeverBack()
    {
        // Arrange
        var context = new DisbursementsTestContext();
        var account = await context.Checks.BusinessAccountAsync();
        var payee = await context.Banking.CreateAsync("444498765432", new PartyRef("Staff", "pat"), "Pat's account");
        var check = await context.Checks.IssueAsync(account);
        using var services = BankingAIToolHarness.As(context, "pat", ChecksPermissions.ManageChecks);

        // Act
        var onPayee = await BankingAIToolHarness.InvokeAsync(new SetNextCheckNumberTool(), services, ("bankAccountId", payee.ItemId), ("nextNumber", 5000));
        var back = await BankingAIToolHarness.InvokeAsync(new SetNextCheckNumberTool(), services, ("bankAccountId", account.ItemId), ("nextNumber", check.Number));
        var set = BankingAIToolHarness.Json(await BankingAIToolHarness.InvokeAsync(new SetNextCheckNumberTool(), services, ("bankAccountId", account.ItemId), ("nextNumber", 5000)));

        // Assert
        Assert.StartsWith("Nothing was changed: choose one of the business's bank accounts.", onPayee, StringComparison.Ordinal);
        Assert.Contains("already has number", back, StringComparison.Ordinal);
        Assert.Equal(5000, set.GetProperty("nextNumber").GetInt64());
        Assert.Equal(5000, await context.Checks.Service.GetNextNumberAsync(account.ItemId, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void TheChecksStartup_RegistersTheTools_AndTheCheckLayoutKind()
    {
        // Act
        var (tools, kinds) = BankingAIToolHarness.Registrations(new ChecksAIToolsStartup(BankingAIToolHarness.Localizer<ChecksAIToolsStartup>()));

        // Assert
        var expected = new Dictionary<string, bool>
        {
            [ListChecksTool.TheName] = false,
            [IssueCheckTool.TheName] = true,
            [UpdateCheckTool.TheName] = true,
            [VoidCheckTool.TheName] = true,
            [ReissueCheckTool.TheName] = true,
            [SetCheckClearedTool.TheName] = false,
            [StopCheckPaymentTool.TheName] = true,
            [SetNextCheckNumberTool.TheName] = false,
        };

        Assert.Equal(expected.Keys.Order(StringComparer.Ordinal), tools.Keys.Order(StringComparer.Ordinal));

        foreach (var (name, asks) in expected)
        {
            Assert.False(string.IsNullOrWhiteSpace(tools[name].Title));
            Assert.Equal("Banking", tools[name].Category);
            Assert.True(tools[name].IsSelectable());
            Assert.Equal(asks, tools[name].RequiresApproval);
        }

        var kind = Assert.Single(kinds).Value;
        var layout = new CheckLayout { ItemId = "layout-1", Name = "Top check", HasSignature = true };

        Assert.Equal(ChecksAIToolsStartup.CheckLayoutKind, kind.Name);
        Assert.Equal(ChecksPermissions.ManageCheckLayouts.Name, kind.Permission.Name);
        Assert.True(kind.CanWrite);
        Assert.Contains("\"hasSignature\":true", System.Text.Json.JsonSerializer.Serialize(ChecksAIToolsStartup.DescribeLayout(layout)), StringComparison.Ordinal);
    }
}
