using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Plaid;
using CrestApps.OrchardCore.Plaid.Models;
using CrestApps.OrchardCore.Plaid.Services;
using CrestApps.OrchardCore.Tests.Banking;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.Logging.Abstractions;

namespace CrestApps.OrchardCore.Tests.Plaid;

public sealed class PlaidWebhookInboxHandlerTests
{
    [Fact]
    public async Task PermissionRevoked_FailsTheLinkedAccount_SoNothingWaitsForIt_AndDropsTheItem()
    {
        // Arrange
        var (banking, plaid, handler, account) = await CreateAsync();

        // Act
        await handler.HandleAsync(Webhook("ITEM", "USER_PERMISSION_REVOKED", "item-1"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(BankAccountStatus.Failed, account.Status);
        Assert.False(account.CanReceivePayments());
        Assert.Contains("Plaid", account.StatusReason, StringComparison.Ordinal);
        Assert.Empty(plaid.Store.Items);
        Assert.Single(plaid.Handler.CallsTo("item/remove"));
    }

    // Somebody set it to be checked again, and no check can bring the number back.
    [Fact]
    public async Task PermissionRevoked_WhileTheAccountIsToBeCheckedAgain_FailsIt()
    {
        // Arrange
        var (banking, plaid, handler, account) = await CreateAsync();

        Assert.True(await banking.Service.ChangeStatusAsync(account, BankAccountStatus.Unverified, cancellationToken: TestContext.Current.CancellationToken));

        // Act
        await handler.HandleAsync(Webhook("ITEM", "USER_PERMISSION_REVOKED", "item-1"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(BankAccountStatus.Failed, account.Status);
        Assert.Empty(plaid.Store.Items);
    }

    // The bank gives the same number again, or another one.
    [Theory]
    [InlineData("9900009606")]
    [InlineData("9900009699")]
    public async Task AFailedAccount_IsVerifiedAgain_WhenItsHolderLinksTheBankAgain(string accountNumber)
    {
        // Arrange
        var (banking, _, handler, account) = await CreateAsync();

        await handler.HandleAsync(Webhook("ITEM", "USER_PERMISSION_REVOKED", "item-1"), TestContext.Current.CancellationToken);

        // Act
        var errors = banking.Service.ApplyLink(account, PlaidConstants.ProviderName, new BankAccountLinkResult
        {
            Succeeded = true,
            Status = BankAccountStatus.Verified,
            RoutingNumber = BankingTestContext.ValidRoutingNumber,
            AccountNumber = accountNumber,
        });

        // Assert
        Assert.Empty(errors);
        Assert.Equal((BankAccountStatus.Verified, null), (account.Status, account.StatusReason));
    }

    [Fact]
    public async Task AReplayedWebhook_DoesNothingMore()
    {
        // Arrange
        var (banking, plaid, handler, account) = await CreateAsync();
        var webhook = Webhook("ITEM", "USER_PERMISSION_REVOKED", "item-1");
        await handler.HandleAsync(webhook, TestContext.Current.CancellationToken);
        var changes = banking.Observer.Changes.Count;

        // Act
        await handler.HandleAsync(webhook, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(changes, banking.Observer.Changes.Count);
        Assert.Single(plaid.Handler.CallsTo("item/remove"));
    }

    [Fact]
    public async Task AccountRevoked_ForAnotherAccountOfTheItem_IsIgnored()
    {
        // Arrange
        var (_, plaid, handler, account) = await CreateAsync();

        // Act
        await handler.HandleAsync(Webhook("ITEM", "USER_ACCOUNT_REVOKED", "item-1", accountId: "acc-other"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(BankAccountStatus.Verified, account.Status);
        Assert.Single(plaid.Store.Items);
    }

    [Theory]
    [InlineData("ITEM", "PENDING_DISCONNECT")]
    [InlineData("ITEM", "ERROR")]
    [InlineData("AUTH", "AUTOMATICALLY_VERIFIED")]
    public async Task OtherWebhooks_AreIgnored(string type, string code)
    {
        // Arrange
        var (_, plaid, handler, account) = await CreateAsync();

        // Act
        await handler.HandleAsync(Webhook(type, code, "item-1"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(BankAccountStatus.Verified, account.Status);
        Assert.Single(plaid.Store.Items);
        Assert.Empty(plaid.Handler.Calls);
    }

    // The number is still the one the bank made for Plaid, whoever checked the account last.
    [Theory]
    [InlineData("Prenote")]
    [InlineData(null)]
    public async Task PermissionRevoked_ForPlaidsNumberThatWasCheckedAnotherWaySince_FailsTheAccount(string verificationMethod)
    {
        // Arrange
        var (_, plaid, handler, account) = await CreateAsync();
        account.VerificationMethod = verificationMethod;

        // Act
        await handler.HandleAsync(Webhook("ITEM", "USER_PERMISSION_REVOKED", "item-1"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(BankAccountStatus.Failed, account.Status);
        Assert.Empty(plaid.Store.Items);
    }

    // Typed over while Plaid was off, which leaves the item, or corrected by the bank. Neither is Plaid's number.
    [Theory]
    [InlineData(false, BankAccountStatus.Unverified)]
    [InlineData(true, BankAccountStatus.Verified)]
    public async Task PermissionRevoked_ForAnAccountWithNewerNumbers_KeepsItsStatus_AndDropsTheItem(bool isCorrection, BankAccountStatus status)
    {
        // Arrange
        var (banking, plaid, handler, account) = await CreateAsync();

        banking.Now = banking.Now.AddMinutes(1);
        Assert.Empty(isCorrection
            ? banking.Service.ApplyCorrection(account, null, "9900009699", null)
            : banking.Service.ApplyNumbers(account, null, "9900009699"));

        // Act
        await handler.HandleAsync(Webhook("ITEM", "USER_PERMISSION_REVOKED", "item-1"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(status, account.Status);
        Assert.Empty(plaid.Store.Items);
    }

    // Plaid Transfer makes its item from numbers somebody entered. They work without Plaid.
    [Theory]
    [InlineData(BankAccountStatus.Verified)]
    [InlineData(BankAccountStatus.Unverified)]
    public async Task PermissionRevoked_ForAnItemPlaidTransferMade_KeepsTheStatus_AndDropsTheItem(BankAccountStatus status)
    {
        // Arrange
        var (banking, plaid, handler, account) = await CreateAsync();

        plaid.Store.Items[0].ForTransfer = true;
        account.VerificationMethod = null;
        await banking.Service.ChangeStatusAsync(account, status, cancellationToken: TestContext.Current.CancellationToken);

        // Act
        await handler.HandleAsync(Webhook("ITEM", "USER_PERMISSION_REVOKED", "item-1"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(status, account.Status);
        Assert.Empty(plaid.Store.Items);
    }

    [Fact]
    public async Task EveryWebhook_IsHandedToEveryHandler_Once_WithoutCallingPlaid()
    {
        // Arrange
        var plaid = new PlaidTestContext();
        var first = new RecordingPlaidWebhookHandler();
        var second = new RecordingPlaidWebhookHandler();
        var third = new RecordingPlaidWebhookHandler();
        var handler = new PlaidWebhookInboxHandler([first, second, third], NullLogger<PlaidWebhookInboxHandler>.Instance);
        var payload = """{"webhook_type":"TRANSACTIONS","webhook_code":"SYNC_UPDATES_AVAILABLE","item_id":"item-9","initial_update_complete":true,"historical_update_complete":false,"environment":"sandbox"}""";

        // Act
        await handler.HandleAsync(payload, TestContext.Current.CancellationToken);

        // Assert
        foreach (var recorder in new[] { first, second, third })
        {
            var context = Assert.Single(recorder.Received);
            Assert.True(context.Is("TRANSACTIONS", "SYNC_UPDATES_AVAILABLE"));
            Assert.Equal("item-9", context.Webhook.ItemId);
            Assert.True(context.Webhook.InitialUpdateComplete);
            Assert.False(context.Webhook.HistoricalUpdateComplete);
            Assert.Equal(payload, context.Payload);
        }

        Assert.Empty(plaid.Handler.Calls);
    }

    [Fact]
    public async Task AFailingHandler_DoesNotStopTheOthers_AndTheFailureIsThrownSoTheInboxRetries()
    {
        // Arrange
        var failing = new RecordingPlaidWebhookHandler { Failure = new InvalidOperationException("boom") };
        var after = new RecordingPlaidWebhookHandler();
        var handler = new PlaidWebhookInboxHandler([failing, after], NullLogger<PlaidWebhookInboxHandler>.Instance);

        // Act
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(Webhook("ITEM", "ERROR", "item-1"), TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal("boom", exception.Message);
        Assert.Single(failing.Received);
        Assert.Single(after.Received);
    }

    [Fact]
    public async Task PermissionRevoked_ForAnItemLinkedToTwoBankAccounts_FailsBoth_AndRemovesTheItemAtPlaidOnce()
    {
        // Arrange
        var (banking, plaid, handler, account) = await CreateAsync();
        var savings = await AddSecondAccountOfTheItemAsync(banking, plaid);

        // Act
        await handler.HandleAsync(Webhook("ITEM", "USER_PERMISSION_REVOKED", "item-1"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(BankAccountStatus.Failed, account.Status);
        Assert.Equal(BankAccountStatus.Failed, savings.Status);
        Assert.Empty(plaid.Store.Items);
        Assert.Single(plaid.Handler.CallsTo("item/remove"));
    }

    [Fact]
    public async Task AccountRevoked_ForOneAccountOfAnItemLinkedToTwoBankAccounts_KeepsTheItemForTheOther()
    {
        // Arrange
        var (banking, plaid, handler, account) = await CreateAsync();
        var savings = await AddSecondAccountOfTheItemAsync(banking, plaid);

        // Act
        await handler.HandleAsync(Webhook("ITEM", "USER_ACCOUNT_REVOKED", "item-1", accountId: "acc-2"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(BankAccountStatus.Verified, account.Status);
        Assert.Equal(BankAccountStatus.Failed, savings.Status);
        var kept = Assert.Single(plaid.Store.Items);
        Assert.Equal(account.ItemId, kept.BankAccountId);
        Assert.Empty(plaid.Handler.CallsTo("item/remove"));
    }

    [Fact]
    public async Task Observer_ClosingTheAccountOrTypingOtherNumbers_DropsTheItem()
    {
        // Arrange
        var (banking, plaid, _, account) = await CreateAsync();
        var observer = new PlaidBankAccountObserver(plaid.Cleaner);

        // Act
        await observer.OnChangedAsync(new BankAccountChange { Account = account, Kinds = [BankAccountChangeKind.Updated] }, TestContext.Current.CancellationToken);
        var keptOnPlainUpdate = plaid.Store.Items.Count;
        await observer.OnChangedAsync(new BankAccountChange { Account = account, Kinds = [BankAccountChangeKind.NumberChanged] }, TestContext.Current.CancellationToken);
        var keptWhilePlaidStillTheMethod = plaid.Store.Items.Count;
        account.VerificationMethod = null;
        await observer.OnChangedAsync(new BankAccountChange { Account = account, Kinds = [BankAccountChangeKind.NumberChanged, BankAccountChangeKind.StatusChanged] }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(1, keptOnPlainUpdate);
        Assert.Equal(1, keptWhilePlaidStillTheMethod);
        Assert.Empty(plaid.Store.Items);
        Assert.Single(plaid.Handler.CallsTo("item/remove"));
    }

    private static async Task<(BankingTestContext Banking, PlaidTestContext Plaid, PlaidWebhookInboxHandler Handler, BankAccount Account)> CreateAsync()
    {
        var banking = new BankingTestContext();
        var plaid = new PlaidTestContext();
        var account = await banking.CreateAsync("9900009606");

        Assert.True(banking.Service.TrySetStatus(account, BankAccountStatus.Verified, verificationMethod: PlaidConstants.ProviderName));
        await banking.Manager.UpdateAsync(account, cancellationToken: TestContext.Current.CancellationToken);

        plaid.Store.Items.Add(new PlaidItem
        {
            ItemId = "item-1",
            PlaidAccountId = "acc-1",
            BankAccountId = account.ItemId,
            AccessToken = plaid.Protector.Protect(PlaidConstants.AccessTokenPurpose, "access-1", 0),
            Environment = PlaidEnvironment.Sandbox,
            CreatedUtc = banking.Now,
        });
        plaid.Handler.Answer("item/remove", "{}");

        var handler = new PlaidWebhookInboxHandler(
            [CreateBankAccountHandler(banking, plaid)],
            NullLogger<PlaidWebhookInboxHandler>.Instance);

        return (banking, plaid, handler, account);
    }

    private static async Task<BankAccount> AddSecondAccountOfTheItemAsync(BankingTestContext banking, PlaidTestContext plaid)
    {
        var savings = await banking.CreateAsync("9900009607");

        Assert.True(banking.Service.TrySetStatus(savings, BankAccountStatus.Verified, verificationMethod: PlaidConstants.ProviderName));
        await banking.Manager.UpdateAsync(savings, cancellationToken: TestContext.Current.CancellationToken);

        plaid.Store.Items.Add(new PlaidItem
        {
            ItemId = "item-1",
            PlaidAccountId = "acc-2",
            BankAccountId = savings.ItemId,
            AccessToken = plaid.Protector.Protect(PlaidConstants.AccessTokenPurpose, "access-1", 0),
            Environment = PlaidEnvironment.Sandbox,
            CreatedUtc = banking.Now,
        });

        return savings;
    }

    private static PlaidBankAccountWebhookHandler CreateBankAccountHandler(BankingTestContext banking, PlaidTestContext plaid)
        => new(
            plaid.Store,
            plaid.Cleaner,
            banking.Manager,
            banking.Service,
            RecipeRoundTrip.Localizer<PlaidBankAccountWebhookHandler>());

    private static string Webhook(string type, string code, string itemId, string accountId = null)
        => $$"""{"webhook_type":"{{type}}","webhook_code":"{{code}}","item_id":"{{itemId}}","account_id":{{(accountId is null ? "null" : $"\"{accountId}\"")}},"environment":"sandbox"}""";
}
