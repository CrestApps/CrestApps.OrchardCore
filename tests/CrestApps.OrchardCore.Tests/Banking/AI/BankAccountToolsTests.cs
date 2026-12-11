using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Banking;
using CrestApps.OrchardCore.Banking.AI;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Tests.Disbursements;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Tests.Banking.AI;

/// <summary>
/// The bank account tools: the business's and payees' accounts listed and read with their last digits only, checked
/// with a verifier, moved to another status (Closed is final), deleted only when nothing uses them, and the signed-in
/// person's own accounts listed and closed; each refused without the page's permission or a signed-in caller.
/// </summary>
public sealed class BankAccountToolsTests
{
    [Fact]
    public async Task EveryTool_RefusesACallerWhoIsNotSignedIn_OrWithoutThePagesPermission()
    {
        // Arrange
        var context = new DisbursementsTestContext();
        var account = await context.Banking.CreateAsync();
        using var anonymous = BankingAIToolHarness.Services(context, BankingAIToolHarness.Anonymous(), BankingPermissions.ManageBankAccounts);
        using var noPermission = BankingAIToolHarness.As(context, "kim");

        // Act
        var answers = new[]
        {
            await BankingAIToolHarness.InvokeAsync(new ListBankAccountsTool(), anonymous),
            await BankingAIToolHarness.InvokeAsync(new ListBankAccountsTool(), noPermission),
            await BankingAIToolHarness.InvokeAsync(new GetBankAccountTool(), noPermission, ("id", account.ItemId)),
            await BankingAIToolHarness.InvokeAsync(new SetBankAccountStatusTool(), noPermission, ("id", account.ItemId), ("status", "Closed"), ("reason", "x")),
            await BankingAIToolHarness.InvokeAsync(new DeleteBankAccountTool(), noPermission, ("id", account.ItemId)),
            await BankingAIToolHarness.InvokeAsync(new VerifyBankAccountTool(), noPermission, ("id", account.ItemId)),
            await BankingAIToolHarness.InvokeAsync(new ListMyBankAccountsTool(), anonymous),
            await BankingAIToolHarness.InvokeAsync(new CloseMyBankAccountTool(), noPermission, ("id", account.ItemId)),
        };

        // Assert
        Assert.All(answers, answer => Assert.Equal(BankingAIToolBase.NotAllowedMessage, answer));
        Assert.NotNull(await context.Banking.Manager.FindByIdAsync(account.ItemId, TestContext.Current.CancellationToken));
        Assert.Equal(BankAccountStatus.Unverified, account.Status);
    }

    [Fact]
    public async Task ListAndGet_ShowTheLastDigitsAndWhatUsesAnAccount_NeverItsNumbers()
    {
        // Arrange
        var context = new DisbursementsTestContext();
        var business = await context.Banking.CreateAsync("555512345678", name: "Operating");
        var payee = await context.PayeeAsync("444498765432");
        await context.Checks.IssueAsync(business);
        using var services = BankingAIToolHarness.As(context, "pat", BankingPermissions.ManageBankAccounts);

        // Act
        var all = await BankingAIToolHarness.InvokeAsync(new ListBankAccountsTool(), services);
        var payees = BankingAIToolHarness.Json(await BankingAIToolHarness.InvokeAsync(new ListBankAccountsTool(), services, ("owner", "payees")));
        var one = await BankingAIToolHarness.InvokeAsync(new GetBankAccountTool(), services, ("id", business.ItemId));
        var unknown = await BankingAIToolHarness.InvokeAsync(new ListBankAccountsTool(), services, ("color", "blue"));

        // Assert
        var json = BankingAIToolHarness.Json(all);
        var operating = json.GetProperty("accounts").EnumerateArray().Single(entry => entry.GetProperty("id").GetString() == business.ItemId);

        Assert.Equal(2, json.GetProperty("total").GetInt32());
        Assert.Equal("The business", operating.GetProperty("owner").GetString());
        Assert.Equal("5678", operating.GetProperty("lastDigits").GetString());
        Assert.NotEmpty(operating.GetProperty("usedBy").EnumerateArray());
        Assert.Equal(payee.ItemId, Assert.Single(payees.GetProperty("accounts").EnumerateArray()).GetProperty("id").GetString());

        var read = BankingAIToolHarness.Json(one);

        Assert.Equal("Unverified", read.GetProperty("status").GetString());
        Assert.Contains("Closed", read.GetProperty("canMoveTo").EnumerateArray().Select(status => status.GetString()));

        foreach (var answer in new[] { all, one })
        {
            Assert.DoesNotContain("555512345678", answer, StringComparison.Ordinal);
            Assert.DoesNotContain("444498765432", answer, StringComparison.Ordinal);
            Assert.DoesNotContain(BankingTestContext.ValidRoutingNumber, answer, StringComparison.Ordinal);
        }

        Assert.StartsWith("Nothing was done: 'color' is not an argument", unknown, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SetStatus_MovesAnAccountWithTheReason_AndClosedIsFinal()
    {
        // Arrange
        var context = new DisbursementsTestContext();
        var account = await context.Banking.CreateAsync();
        using var services = BankingAIToolHarness.As(context, "pat", BankingPermissions.ManageBankAccounts);

        // Act
        var verified = BankingAIToolHarness.Json(await BankingAIToolHarness.InvokeAsync(new SetBankAccountStatusTool(), services, ("id", account.ItemId), ("status", "Verified"), ("reason", "Called the bank")));
        var noReason = await BankingAIToolHarness.InvokeAsync(new SetBankAccountStatusTool(), services, ("id", account.ItemId), ("status", "Failed"));
        var badStatus = await BankingAIToolHarness.InvokeAsync(new SetBankAccountStatusTool(), services, ("id", account.ItemId), ("status", "Frozen"), ("reason", "x"));
        var closed = BankingAIToolHarness.Json(await BankingAIToolHarness.InvokeAsync(new SetBankAccountStatusTool(), services, ("id", account.ItemId), ("status", "Closed"), ("reason", "Account moved")));
        var reopen = await BankingAIToolHarness.InvokeAsync(new SetBankAccountStatusTool(), services, ("id", account.ItemId), ("status", "Unverified"), ("reason", "Oops"));

        // Assert
        Assert.Equal(("Unverified", "Verified"), (verified.GetProperty("previousStatus").GetString(), verified.GetProperty("status").GetString()));
        Assert.Equal("Nothing was changed: give the reason, in the user's words.", noReason);
        Assert.StartsWith("Nothing was changed: status is one of", badStatus, StringComparison.Ordinal);
        Assert.Equal("Closed", closed.GetProperty("status").GetString());
        Assert.Contains("closing is final", reopen, StringComparison.Ordinal);

        var stored = await context.Banking.Manager.FindByIdAsync(account.ItemId, TestContext.Current.CancellationToken);

        Assert.Equal(BankAccountStatus.Closed, stored.Status);
        Assert.Equal("Account moved", stored.StatusReason);
    }

    [Fact]
    public async Task Delete_RefusesAnAccountInUse_AndDeletesOneNothingUses()
    {
        // Arrange
        var context = new DisbursementsTestContext();
        var used = await context.Banking.CreateAsync(name: "Operating");
        var spare = await context.Banking.CreateAsync("987654321", name: "Spare");
        await context.Checks.IssueAsync(used);
        using var services = BankingAIToolHarness.As(context, "pat", BankingPermissions.ManageBankAccounts);

        // Act
        var refused = await BankingAIToolHarness.InvokeAsync(new DeleteBankAccountTool(), services, ("id", used.ItemId));
        var deleted = BankingAIToolHarness.Json(await BankingAIToolHarness.InvokeAsync(new DeleteBankAccountTool(), services, ("id", spare.ItemId)));
        var missing = await BankingAIToolHarness.InvokeAsync(new DeleteBankAccountTool(), services, ("id", "nope"));

        // Assert
        Assert.StartsWith("Nothing was deleted: Operating is in use", refused, StringComparison.Ordinal);
        Assert.EndsWith("Close it instead.", refused, StringComparison.Ordinal);
        Assert.NotNull(await context.Banking.Manager.FindByIdAsync(used.ItemId, TestContext.Current.CancellationToken));
        Assert.True(deleted.GetProperty("deleted").GetBoolean());
        Assert.Null(await context.Banking.Manager.FindByIdAsync(spare.ItemId, TestContext.Current.CancellationToken));
        Assert.StartsWith("Nothing was deleted: no bank account has that id", missing, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Verify_StartsTheOnlyVerifier_OrSaysThereIsNone()
    {
        // Arrange
        var context = new DisbursementsTestContext();
        var account = await context.Banking.CreateAsync();
        using var none = BankingAIToolHarness.As(context, "pat", BankingPermissions.ManageBankAccounts);
        var banking = new BankingTestContext(verifiers: [new StartingVerifier()]);
        var other = await banking.CreateAsync();
        using var one = BankingAIToolHarness.ForBanking(banking, "pat", BankingPermissions.ManageBankAccounts);

        // Act
        var refused = await BankingAIToolHarness.InvokeAsync(new VerifyBankAccountTool(), none, ("id", account.ItemId));
        var started = BankingAIToolHarness.Json(await BankingAIToolHarness.InvokeAsync(new VerifyBankAccountTool(), one, ("id", other.ItemId)));
        var wrong = await BankingAIToolHarness.InvokeAsync(new VerifyBankAccountTool(), one, ("id", other.ItemId), ("verifier", "Fax"));

        // Assert
        Assert.StartsWith("Nothing was started: no way to check an account is turned on", refused, StringComparison.Ordinal);
        Assert.Equal(BankAccountStatus.Unverified, (await context.Banking.Manager.FindByIdAsync(account.ItemId, TestContext.Current.CancellationToken)).Status);
        Assert.Equal("VerificationSent", started.GetProperty("status").GetString());
        Assert.Equal(BankAccountStatus.VerificationSent, (await banking.Manager.FindByIdAsync(other.ItemId, TestContext.Current.CancellationToken)).Status);
        Assert.StartsWith("Nothing was started:", wrong, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MyAccounts_ListsAndClosesOnlyTheCallersOwnAccounts()
    {
        // Arrange
        var context = new DisbursementsTestContext();
        var mine = await context.Banking.CreateAsync("111122223333", new PartyRef(PartyKinds.User, "pat-id"), "My pay account");
        var theirs = await context.Banking.CreateAsync("444455556666", new PartyRef(PartyKinds.User, "kim-id"), "Kim's account");
        using var services = BankingAIToolHarness.As(context, "pat", BankingPermissions.ManageOwnBankAccounts);

        // Act
        var list = await BankingAIToolHarness.InvokeAsync(new ListMyBankAccountsTool(), services);
        var notMine = await BankingAIToolHarness.InvokeAsync(new CloseMyBankAccountTool(), services, ("id", theirs.ItemId));
        var closed = BankingAIToolHarness.Json(await BankingAIToolHarness.InvokeAsync(new CloseMyBankAccountTool(), services, ("id", mine.ItemId)));
        var again = await BankingAIToolHarness.InvokeAsync(new CloseMyBankAccountTool(), services, ("id", mine.ItemId));

        // Assert
        var account = Assert.Single(BankingAIToolHarness.Json(list).GetProperty("accounts").EnumerateArray());

        Assert.Equal((mine.ItemId, "3333"), (account.GetProperty("id").GetString(), account.GetProperty("lastDigits").GetString()));
        Assert.DoesNotContain("111122223333", list, StringComparison.Ordinal);
        Assert.StartsWith("Nothing was closed: you have no bank account with that id", notMine, StringComparison.Ordinal);
        Assert.Equal(BankAccountStatus.Unverified, (await context.Banking.Manager.FindByIdAsync(theirs.ItemId, TestContext.Current.CancellationToken)).Status);
        Assert.Equal("Closed", closed.GetProperty("status").GetString());
        Assert.Equal(BankAccountStatus.Closed, (await context.Banking.Manager.FindByIdAsync(mine.ItemId, TestContext.Current.CancellationToken)).Status);
        Assert.Contains("already closed", again, StringComparison.Ordinal);
    }

    [Fact]
    public void TheBankingStartup_RegistersTheTools_AndTheBankAccountKind()
    {
        // Act
        var (tools, kinds) = BankingAIToolHarness.Registrations(new AIToolsStartup(BankingAIToolHarness.Localizer<AIToolsStartup>()));

        // Assert
        var expected = new Dictionary<string, bool>
        {
            [ListBankAccountsTool.TheName] = false,
            [GetBankAccountTool.TheName] = false,
            [VerifyBankAccountTool.TheName] = true,
            [SetBankAccountStatusTool.TheName] = true,
            [DeleteBankAccountTool.TheName] = true,
            [ListMyBankAccountsTool.TheName] = false,
            [CloseMyBankAccountTool.TheName] = true,
        };

        Assert.Equal(expected.Keys.Order(StringComparer.Ordinal), tools.Keys.Order(StringComparer.Ordinal));

        foreach (var (name, asks) in expected)
        {
            var tool = tools[name];

            Assert.False(string.IsNullOrWhiteSpace(tool.Title));
            Assert.False(string.IsNullOrWhiteSpace(tool.Description));
            Assert.Equal("Banking", tool.Category);
            Assert.True(tool.IsSelectable());
            Assert.Equal(asks, tool.RequiresApproval);
        }

        var kind = Assert.Single(kinds).Value;

        Assert.Equal(AIToolsStartup.BankAccountKind, kind.Name);
        Assert.Equal(BankingPermissions.ManageBankAccounts.Name, kind.Permission.Name);
        Assert.True(kind.CanWrite);
        Assert.Contains("RoutingNumber", kind.SecretFields);
        Assert.Contains("AccountNumber", kind.SecretFields);
    }

    [Fact]
    public async Task TheBankAccountKind_ShowsNoNumbers_AndRefusesToDeleteAnAccountInUse()
    {
        // Arrange
        var context = new DisbursementsTestContext();
        var account = await context.Banking.CreateAsync("555512345678");
        await context.Checks.IssueAsync(account);
        using var services = BankingAIToolHarness.As(context, "pat", BankingPermissions.ManageBankAccounts);

        // Act
        var projected = System.Text.Json.JsonSerializer.Serialize(BankAccountDescriptions.Project(account));
        var inUse = await BankAccountDescriptions.InUseAsync(services, account, TestContext.Current.CancellationToken);

        // Assert
        Assert.DoesNotContain("555512345678", projected, StringComparison.Ordinal);
        Assert.DoesNotContain(BankingTestContext.ValidRoutingNumber, projected, StringComparison.Ordinal);
        Assert.Contains("\"lastDigits\":\"5678\"", projected, StringComparison.Ordinal);
        Assert.Contains("Close it instead.", inUse, StringComparison.Ordinal);
    }

    private sealed class StartingVerifier : IBankAccountVerifier
    {
        public string Name => "Test";

        public LocalizedString DisplayName => new("Test", "Test check");

        public Task<BankAccountVerificationResult> StartAsync(BankAccount account, CancellationToken cancellationToken = default)
            => Task.FromResult(BankAccountVerificationResult.Started());
    }
}
