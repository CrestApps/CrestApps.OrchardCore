using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Banking;
using CrestApps.OrchardCore.Banking.Core.Services;
using CrestApps.OrchardCore.Banking.Deployments;
using CrestApps.OrchardCore.Banking.Drivers;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Recipes;
using CrestApps.OrchardCore.Banking.ViewModels;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Tests.Disbursements;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Http;
using Moq;
using OrchardCore.DisplayManagement.Handlers;

namespace CrestApps.OrchardCore.Tests.Banking;

/// <summary>
/// Account kinds beyond checking and savings, the business's own accounts saved without numbers, and accounts known
/// only by their last digits.
/// </summary>
public sealed class BankAccountKindsAndNumbersTests
{
    [Theory]
    [InlineData(BankAccountKind.Checking, true)]
    [InlineData(BankAccountKind.Savings, true)]
    [InlineData(BankAccountKind.CreditCard, false)]
    [InlineData(BankAccountKind.LineOfCredit, false)]
    [InlineData(BankAccountKind.Cash, false)]
    [InlineData(BankAccountKind.Other, false)]
    public void IsDepositAndCanDrawChecks_OnlyCheckingAndSavings(BankAccountKind kind, bool deposit)
    {
        // Act
        var isDeposit = BankAccountKinds.IsDeposit(kind);
        var canDrawChecks = BankAccountKinds.CanDrawChecks(kind);

        // Assert
        Assert.Equal(deposit, isDeposit);
        Assert.Equal(deposit, canDrawChecks);
    }

    [Fact]
    public void Kinds_AreAppendedAfterTheFirstTwo_SoStoredValuesKeepTheirMeaning()
    {
        // Assert
        Assert.Equal(0, (int)BankAccountKind.Checking);
        Assert.Equal(1, (int)BankAccountKind.Savings);
        Assert.Equal(2, (int)BankAccountKind.CreditCard);
        Assert.Equal(5, (int)BankAccountKind.Other);
    }

    [Fact]
    public async Task AdminEditor_ANewBusinessAccountWithoutNumbers_IsSaved()
    {
        // Arrange
        var context = new BankingTestContext();
        var account = await context.Manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
        var posted = PostedFormUpdateModel.CreateContext(new BankAccountViewModel { Name = "Corporate card", HolderName = "Contoso", Kind = BankAccountKind.CreditCard, Country = "US", Currency = "USD" }, isNew: true);

        // Act
        await Driver(context).UpdateAsync(account, posted);

        // Assert
        Assert.True(posted.Updater.ModelState.IsValid);
        Assert.Equal(BankAccountKind.CreditCard, account.Kind);
        Assert.False(BankAccountNumbers.HasNumbers(account));
        Assert.True((await context.Manager.ValidateAsync(account, TestContext.Current.CancellationToken)).Succeeded);
    }

    [Fact]
    public async Task AdminEditor_ANewPayeeAccountWithoutNumbers_IsStillRefused()
    {
        // Arrange
        var context = new BankingTestContext();
        var account = await context.Manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
        var posted = PostedFormUpdateModel.CreateContext(new BankAccountViewModel { Name = "Pay", HolderName = "Pat", Owner = "Staff:1", Country = "US", Currency = "USD" }, isNew: true);

        // Act
        await Driver(context).UpdateAsync(account, posted);

        // Assert
        Assert.False(posted.Updater.ModelState.IsValid);
    }

    [Fact]
    public async Task AdminEditor_TheLastFourOfAnAccountWithoutItsNumber_AreKept_AndShownMasked()
    {
        // Arrange
        var context = new BankingTestContext();
        var account = await context.Manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
        var posted = PostedFormUpdateModel.CreateContext(new BankAccountViewModel { Name = "Old checking", HolderName = "Contoso", Country = "US", Currency = "USD", AccountNumberLastFour = "4321" }, isNew: true);

        // Act
        await Driver(context).UpdateAsync(account, posted);

        // Assert
        Assert.True(posted.Updater.ModelState.IsValid);
        Assert.Equal("4321", account.AccountNumberLastFour);
        Assert.Equal("••••4321", BankAccountNumbers.Masked(account));
        Assert.Equal("4321", BankAccountNumbers.LastDigits(account));
        Assert.False(BankAccountNumbers.HasNumbers(account));
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("12-3")]
    public async Task AdminEditor_LastFourThatAreNotOneToFourLettersOrDigits_AreRefused(string lastFour)
    {
        // Arrange
        var context = new BankingTestContext();
        var account = await context.Manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
        var posted = PostedFormUpdateModel.CreateContext(new BankAccountViewModel { Name = "Old checking", HolderName = "Contoso", Country = "US", Currency = "USD", AccountNumberLastFour = lastFour }, isNew: true);

        // Act
        await Driver(context).UpdateAsync(account, posted);

        // Assert
        Assert.False(posted.Updater.ModelState.IsValid);
        Assert.Null(account.AccountNumberLastFour);
    }

    [Fact]
    public async Task Validation_LastFourOfTheWrongForm_IsRefused()
    {
        // Arrange
        var context = new BankingTestContext();
        var account = await context.Manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
        account.Name = "Old";
        account.HolderName = "Contoso";
        account.AccountNumberLastFour = "123456";

        // Act
        var result = await context.Manager.ValidateAsync(account, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task ApplyNumbers_TheFullNumber_ReplacesTheLastFour()
    {
        // Arrange
        var context = new BankingTestContext();
        var account = await context.Manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
        account.AccountNumberLastFour = "4321";

        // Act
        var errors = context.Service.ApplyNumbers(account, BankingTestContext.ValidRoutingNumber, "987654321");

        // Assert
        Assert.Empty(errors);
        Assert.Null(account.AccountNumberLastFour);
        Assert.Equal("••••4321", BankAccountNumbers.Masked(account));
    }

    [Fact]
    public async Task RoundTrip_CarriesTheKindAndTheLastFour_ButNeverAFullNumber()
    {
        // Arrange
        var source = new BankingTestContext();
        var account = await source.Manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
        account.Name = "Petty cash";
        account.HolderName = "Contoso";
        account.Kind = BankAccountKind.Cash;
        await source.Manager.CreateAsync(account, TestContext.Current.CancellationToken);
        var known = await source.CreateAsync("555000111", name: "Operating");
        var step = await RecipeRoundTrip.ExportAsync(Source(source), new BankAccountsDeploymentStep());
        var target = new BankingTestContext();

        // Act
        var errors = await RecipeRoundTrip.RunAsync(new BankAccountsRecipeStep(target.Manager, target.Service), step);

        // Assert
        Assert.Empty(errors);
        Assert.DoesNotContain("555000111", step.ToJsonString(), StringComparison.Ordinal);
        Assert.Equal(BankAccountKind.Cash, target.Store.Entries.Single(entry => entry.Name == "Petty cash").Kind);
        var imported = target.Store.Entries.Single(entry => entry.ItemId == known.ItemId);
        Assert.Equal("0111", imported.AccountNumberLastFour);
        Assert.False(BankAccountNumbers.HasNumbers(imported));
    }

    [Fact]
    public async Task Recipe_AnAccountKnownByItsLastFour_IsImportedWithThem()
    {
        // Arrange
        var target = new BankingTestContext();
        var step = new JsonObject
        {
            ["name"] = BankingConstants.RecipeStepName,
            [BankAccountsRecipeStep.AccountsProperty] = new JsonArray(new JsonObject
            {
                ["Name"] = "Line of credit",
                ["HolderName"] = "Contoso",
                ["Kind"] = "LineOfCredit",
                ["AccountNumberLastFour"] = "7788",
            }),
        };

        // Act
        var errors = await RecipeRoundTrip.RunAsync(new BankAccountsRecipeStep(target.Manager, target.Service), step);

        // Assert
        Assert.Empty(errors);
        var imported = Assert.Single(target.Store.Entries);
        Assert.Equal(BankAccountKind.LineOfCredit, imported.Kind);
        Assert.Equal("7788", imported.AccountNumberLastFour);
    }

    [Fact]
    public async Task Disbursements_ABankFileFromOrToAnAccountThatIsNotCheckingOrSavings_IsRefused()
    {
        // Arrange
        var context = new DisbursementsTestContext();
        var origin = await context.OriginAsync();
        var payee = await context.PayeeAsync();
        var card = await context.Banking.CreateAsync("444455556666", name: "Corporate card");
        card.Kind = BankAccountKind.CreditCard;
        await context.Banking.Manager.UpdateAsync(card, cancellationToken: TestContext.Current.CancellationToken);
        payee.Kind = BankAccountKind.LineOfCredit;
        await context.Banking.Manager.UpdateAsync(payee, cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var fromCard = await context.Service.CreateAsync(new DisbursementRequest { PayeeName = "Pat", Amount = 10, Method = "Check", SourceBankAccountId = card.ItemId, IdempotencyKey = "k1" }, TestContext.Current.CancellationToken);
        var toCredit = await context.Service.CreateAsync(new DisbursementRequest { PayeeName = "Pat", Amount = 10, Method = "Ach", SourceBankAccountId = origin.ItemId, DestinationBankAccountId = payee.ItemId, IdempotencyKey = "k2" }, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(fromCard.Succeeded);
        Assert.False(toCredit.Succeeded);
    }

    [Fact]
    public async Task Nacha_ABatchWhosePayeeAccountIsNoLongerADepositAccount_IsNotSent()
    {
        // Arrange
        var context = new DisbursementsTestContext();
        var origin = await context.OriginAsync();
        var payee = await context.PayeeAsync();
        var payment = await context.AchAsync(origin, payee);
        var (batch, _) = await context.Service.CreateBatchAsync("Nacha", [payment.ItemId], new DateOnly(2026, 11, 16), TestContext.Current.CancellationToken);
        payee.Kind = BankAccountKind.CreditCard;
        await context.Banking.Manager.UpdateAsync(payee, cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var errors = await context.Service.ReleaseBatchAsync(batch, TestContext.Current.CancellationToken);

        // Assert
        Assert.NotEmpty(errors);
        Assert.False(batch.HasFile);
    }

    // The form posts the status it showed, whether or not somebody touched it.
    [Theory]
    [InlineData(BankAccountStatus.Verified, true, false)]
    [InlineData(BankAccountStatus.Verified, false, true)]
    [InlineData(BankAccountStatus.VerificationSent, true, true)]
    [InlineData(BankAccountStatus.Failed, true, true)]
    public async Task AdminEditor_OtherNumbers_LeaveTheAccountUnverified_WithTheStatusTheFormShowed(BankAccountStatus status, bool isRouting, bool needsCheck)
    {
        // Arrange
        var context = new BankingTestContext();
        var account = await AccountAsync(context, status);

        account.NeedsCheckBeforePayout = needsCheck;

        var posted = Post(account, status, routingNumber: isRouting ? BankingTestContext.OtherValidRoutingNumber : null, accountNumber: isRouting ? null : "987654321");

        // Act
        await Driver(context).UpdateAsync(account, posted);

        // Assert
        Assert.True(posted.Updater.ModelState.IsValid);
        Assert.Equal((BankAccountStatus.Unverified, needsCheck, (DateTime?)null), (account.Status, account.NeedsCheckBeforePayout, account.VerifiedUtc));
        Assert.False(account.CanReceivePayments());
    }

    [Theory]
    [InlineData(BankAccountStatus.Unverified)]
    [InlineData(BankAccountStatus.Failed)]
    public async Task AdminEditor_OtherNumbers_AreNotVerifiedInTheSameSave(BankAccountStatus status)
    {
        // Arrange
        var context = new BankingTestContext();
        var account = await AccountAsync(context, status);
        var posted = Post(account, BankAccountStatus.Verified, accountNumber: "987654321");

        // Act
        await Driver(context).UpdateAsync(account, posted);

        // Assert
        Assert.False(posted.Updater.ModelState.IsValid);
        Assert.Equal(BankAccountStatus.Unverified, account.Status);
    }

    [Theory]
    [InlineData("987654321", BankAccountStatus.Closed)]
    [InlineData("123456789", BankAccountStatus.Verified)]
    [InlineData(null, BankAccountStatus.Verified)]
    public async Task AdminEditor_AStatusSomebodyChose_IsKept(string number, BankAccountStatus chosen)
    {
        // Arrange: the second number is the one the account has.
        var context = new BankingTestContext();
        var account = await AccountAsync(context, BankAccountStatus.Unverified);
        var posted = Post(account, chosen, accountNumber: number);

        // Act
        await Driver(context).UpdateAsync(account, posted);

        // Assert
        Assert.True(posted.Updater.ModelState.IsValid);
        Assert.Equal(chosen, account.Status);
    }

    [Fact]
    public async Task ApplyNumbers_OnAVerifiedAccountThatHadNone_LeavesItUnverified()
    {
        // Arrange: staff verified an account that was known by its last digits only.
        var context = new BankingTestContext();
        var account = await context.Manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

        account.AccountNumberLastFour = "4321";
        Assert.True(context.Service.TrySetStatus(account, BankAccountStatus.Verified));

        // Act
        var errors = context.Service.ApplyNumbers(account, BankingTestContext.ValidRoutingNumber, "987654321");

        // Assert
        Assert.Empty(errors);
        Assert.Equal(BankAccountStatus.Unverified, account.Status);
    }

    [Theory]
    [InlineData(false, BankAccountStatus.Unverified)]
    [InlineData(true, BankAccountStatus.Verified)]
    public async Task Recipe_AVerifiedStatus_CountsOnlyWithTheNumbersItWasGivenFor(bool givesTheNumbers, BankAccountStatus expected)
    {
        // Arrange
        var target = new BankingTestContext();
        var account = await AccountAsync(target, BankAccountStatus.Unverified);
        var node = new JsonObject { ["ItemId"] = account.ItemId, ["Status"] = "Verified" };

        if (givesTheNumbers)
        {
            node["RoutingNumber"] = BankingTestContext.ValidRoutingNumber;
            node["AccountNumber"] = "987654321";
        }

        // Act
        var errors = await RecipeRoundTrip.RunAsync(
            new BankAccountsRecipeStep(target.Manager, target.Service),
            new JsonObject { ["name"] = BankingConstants.RecipeStepName, [BankAccountsRecipeStep.AccountsProperty] = new JsonArray(node) });

        // Assert
        Assert.Empty(errors);
        Assert.Equal(expected, Assert.Single(target.Store.Entries).Status);
    }

    private static async Task<BankAccount> AccountAsync(BankingTestContext context, BankAccountStatus status)
    {
        var account = await context.CreateAsync("123456789");

        Assert.True(context.Service.TrySetStatus(account, status, "Called the bank"));

        return account;
    }

    // The page was opened while the account was verified. It failed or was corrected since, and is being checked again.
    [Theory]
    [InlineData(BankAccountStatus.Failed, null)]
    [InlineData(BankAccountStatus.Unverified, null)]
    [InlineData(BankAccountStatus.VerificationSent, null)]
    [InlineData(BankAccountStatus.Closed, null)]
    [InlineData(BankAccountStatus.Failed, "123456789")]
    public async Task AdminEditor_APageOpenedBeforeTheStatusChanged_LeavesTheStatus(BankAccountStatus status, string number)
    {
        // Arrange
        var context = new BankingTestContext();
        var account = await AccountAsync(context, status);

        account.NeedsCheckBeforePayout = true;
        account.StatusReason = "The bank sent a payment back.";

        var posted = Post(account, BankAccountStatus.Verified, accountNumber: number, shown: BankAccountStatus.Verified);

        // Act
        await Driver(context).UpdateAsync(account, posted);

        // Assert
        Assert.True(posted.Updater.ModelState.IsValid);
        Assert.Equal((status, true, "The bank sent a payment back."), (account.Status, account.NeedsCheckBeforePayout, account.StatusReason));
    }

    // The last two pages don't say what they showed, or say it wrong.
    [Theory]
    [InlineData(BankAccountStatus.Unverified, BankAccountStatus.Failed, BankAccountStatus.Verified, null)]
    [InlineData(BankAccountStatus.Verified, BankAccountStatus.Failed, BankAccountStatus.Unverified, null)]
    [InlineData(BankAccountStatus.Unverified, BankAccountStatus.Failed, BankAccountStatus.Verified, "987654321")]
    [InlineData(null, BankAccountStatus.Failed, BankAccountStatus.Verified, null)]
    [InlineData((BankAccountStatus)99, BankAccountStatus.Failed, BankAccountStatus.Verified, null)]
    public async Task AdminEditor_AStatusChosenOnAPageOpenedBeforeItChanged_IsRefused_AndTheNextSaveWorks(BankAccountStatus? shown, BankAccountStatus status, BankAccountStatus chosen, string number)
    {
        // Arrange
        var context = new BankingTestContext();
        var account = await AccountAsync(context, status);

        account.NeedsCheckBeforePayout = true;

        var posted = Post(account, chosen, accountNumber: number, shown: shown);

        // Act
        await Driver(context).UpdateAsync(account, posted);

        // Assert
        var state = posted.Updater.ModelState;

        Assert.Contains("since you opened this page", Assert.Single(ErrorsOf(posted, nameof(BankAccountViewModel.Status))), StringComparison.Ordinal);
        Assert.NotEqual(BankAccountStatus.Verified, account.Status);
        Assert.True(account.NeedsCheckBeforePayout);

        // The page is shown again with the status the account has, so what was chosen can be saved. With a number that has to be
        // typed again, saving at once would verify the stored one.
        Assert.Equal(status.ToString(), Shown(posted, nameof(BankAccountViewModel.ShownStatus)));
        Assert.Equal(number is null ? null : status.ToString(), Shown(posted, nameof(BankAccountViewModel.Status)));
        Assert.Equal(number is null ? 0 : 1, ErrorsOf(posted, nameof(BankAccountViewModel.AccountNumber)).Count);
        Assert.Equal(number is null ? 1 : 2, state.ErrorCount);
    }

    // The list doesn't offer it any more, and would fall back to its first entry.
    [Theory]
    [InlineData(BankAccountStatus.Failed, BankAccountStatus.VerificationSent, BankAccountStatus.Verified)]
    [InlineData(BankAccountStatus.Verified, BankAccountStatus.Unverified, BankAccountStatus.Closed)]
    public async Task AdminEditor_AStatusTheAccountCantMoveToAnyMore_IsNotShownAgain(BankAccountStatus shown, BankAccountStatus chosen, BankAccountStatus status)
    {
        // Arrange
        var context = new BankingTestContext();
        var account = await AccountAsync(context, status);
        var posted = Post(account, chosen, shown: shown);

        // Act
        await Driver(context).UpdateAsync(account, posted);

        // Assert
        Assert.False(posted.Updater.ModelState.IsValid);
        Assert.Equal((status.ToString(), status.ToString()), (Shown(posted, nameof(BankAccountViewModel.Status)), Shown(posted, nameof(BankAccountViewModel.ShownStatus))));
    }

    // The number typed is never sent back, so saving the page again would verify the stored one.
    [Theory]
    [InlineData("987654321", null)]
    [InlineData(null, BankingTestContext.OtherValidRoutingNumber)]
    public async Task AdminEditor_NewNumbersThatWereRefused_LeaveNoVerifiedStatusOnThePage(string number, string routingNumber)
    {
        // Arrange
        var context = new BankingTestContext();
        var account = await AccountAsync(context, BankAccountStatus.Unverified);
        var posted = Post(account, BankAccountStatus.Verified, routingNumber, number);

        // Act
        await Driver(context).UpdateAsync(account, posted);

        // Assert
        Assert.False(posted.Updater.ModelState.IsValid);
        Assert.Equal(nameof(BankAccountStatus.Unverified), Shown(posted, nameof(BankAccountViewModel.Status)));
        Assert.Equal(number is null ? 0 : 1, ErrorsOf(posted, nameof(BankAccountViewModel.AccountNumber)).Count);
    }

    // Staff checked the number the page showed, and somebody imported a correction by hand meanwhile. The last page doesn't say
    // what it showed.
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task AdminEditor_VerifyingNumbersThePageDidNotShow_IsRefused(bool isCorrected, bool saysWhatItShowed)
    {
        // Arrange
        var context = new BankingTestContext();
        var account = await AccountAsync(context, BankAccountStatus.Unverified);
        var posted = Post(account, BankAccountStatus.Verified, BankingTestContext.ValidRoutingNumber);

        context.Now = context.Now.AddHours(1);

        if (isCorrected)
        {
            Assert.Empty(context.Service.ApplyCorrection(account, BankingTestContext.OtherValidRoutingNumber, "987654321", null));
        }
        else
        {
            Assert.Empty(context.Service.ApplyNumbers(account, null, "987654321"));
        }

        account.NeedsCheckBeforePayout = true;

        if (!saysWhatItShowed)
        {
            posted = Post(account, BankAccountStatus.Verified, version: null);
        }

        // Act
        await Driver(context).UpdateAsync(account, posted);

        // Assert
        Assert.Contains("numbers changed since you opened this page", Assert.Single(ErrorsOf(posted, nameof(BankAccountViewModel.Status))), StringComparison.Ordinal);
        Assert.Equal((BankAccountStatus.Unverified, true, "4321"), (account.Status, account.NeedsCheckBeforePayout, BankAccountNumbers.LastDigits(account)));

        // The page shows the numbers of now, and somebody has to choose the status again.
        Assert.Equal(nameof(BankAccountStatus.Unverified), Shown(posted, nameof(BankAccountViewModel.Status)));
        Assert.Equal(account.RoutingNumber, Shown(posted, nameof(BankAccountViewModel.RoutingNumber)));
        Assert.Equal(account.RoutingNumber, Shown(posted, nameof(BankAccountViewModel.ShownRoutingNumber)));
        Assert.Equal(BankAccountNumberHistory.VersionOf(account).ToString(CultureInfo.InvariantCulture), Shown(posted, nameof(BankAccountViewModel.ShownNumbersVersion)));
    }

    [Fact]
    public async Task AdminEditor_VerifyingNumbersSomebodyElseJustEntered_IsRefused()
    {
        // Arrange: the page showed an account without numbers.
        var context = new BankingTestContext();
        var account = await AccountAsync(context, BankAccountStatus.Unverified);
        var posted = Post(account, BankAccountStatus.Verified, version: 0);

        // Act
        await Driver(context).UpdateAsync(account, posted);

        // Assert
        Assert.False(posted.Updater.ModelState.IsValid);
        Assert.Equal(BankAccountStatus.Unverified, account.Status);
    }

    [Theory]
    [InlineData(BankAccountStatus.Verified, false)]
    [InlineData(BankAccountStatus.Unverified, false)]
    [InlineData(BankAccountStatus.Verified, true)]
    public async Task AdminEditor_TheRoutingNumberThePageShowed_DoesNotUndoACorrection(BankAccountStatus status, bool isOwn)
    {
        // Arrange
        var context = new BankingTestContext();
        var account = await AccountAsync(context, status);
        var posted = Post(account, status, BankingTestContext.ValidRoutingNumber, isOwn: isOwn);

        context.Now = context.Now.AddHours(1);
        Assert.Empty(context.Service.ApplyCorrection(account, BankingTestContext.OtherValidRoutingNumber, null, null));

        // Act
        await Driver(context).UpdateAsync(account, posted);

        // Assert
        Assert.Equal((BankingTestContext.OtherValidRoutingNumber, status), (account.RoutingNumber, account.Status));
        Assert.Single(account.Corrections);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AdminEditor_TheAccountTypeThePageShowed_DoesNotUndoACorrection(bool isOwn)
    {
        // Arrange
        var context = new BankingTestContext();
        var account = await AccountAsync(context, BankAccountStatus.Verified);
        var posted = Post(account, BankAccountStatus.Verified, isOwn: isOwn);

        Assert.Empty(context.Service.ApplyCorrection(account, null, null, BankAccountKind.Savings));

        // Act
        await Driver(context).UpdateAsync(account, posted);

        // Assert
        Assert.Empty(ErrorsOf(posted, nameof(BankAccountViewModel.Kind)));
        Assert.Equal(BankAccountKind.Savings, account.Kind);
    }

    // The number typed belongs to the one the page showed, so together with the corrected one it is a pair nobody entered.
    [Theory]
    [InlineData(null, "555666777", false)]
    [InlineData(null, "555666777", true)]
    [InlineData(BankingTestContext.OtherValidRoutingNumber, null, false)]
    public async Task AdminEditor_OneNumberTypedAfterTheNumbersChanged_IsRefused_AndSavedOnceTheOthersWereSeen(string routingNumber, string accountNumber, bool isOwn)
    {
        // Arrange
        var context = new BankingTestContext();
        var account = await AccountAsync(context, BankAccountStatus.Unverified);
        var posted = Post(account, BankAccountStatus.Unverified, routingNumber ?? account.RoutingNumber, accountNumber, isOwn);
        var corrected = routingNumber is null ? BankingTestContext.OtherValidRoutingNumber : null;

        context.Now = context.Now.AddHours(1);
        Assert.Empty(context.Service.ApplyCorrection(account, corrected, corrected is null ? "987654321" : null, null));

        var numbers = (account.RoutingNumber, BankAccountNumbers.LastDigits(account));

        // Act
        await Driver(context).UpdateAsync(account, posted);

        // Assert
        Assert.Contains("numbers changed since you opened this page", Assert.Single(ErrorsOf(posted, nameof(BankAccountViewModel.AccountNumber))), StringComparison.Ordinal);
        Assert.Equal(numbers, (account.RoutingNumber, BankAccountNumbers.LastDigits(account)));
        Assert.Equal(account.RoutingNumber, Shown(posted, nameof(BankAccountViewModel.ShownRoutingNumber)));
        Assert.Equal(routingNumber is null ? account.RoutingNumber : null, Shown(posted, nameof(BankAccountViewModel.RoutingNumber)));

        var again = Post(account, BankAccountStatus.Unverified, routingNumber ?? account.RoutingNumber, accountNumber, isOwn);

        await Driver(context).UpdateAsync(account, again);
        Assert.Empty(ErrorsOf(again, nameof(BankAccountViewModel.AccountNumber)));
        Assert.Equal((routingNumber ?? account.RoutingNumber, accountNumber is null ? "4321" : "6777"), (account.RoutingNumber, BankAccountNumbers.LastDigits(account)));
    }

    // A page that is refused for something else can still name a status the account can't go to any more. The browser then
    // shows the first entry of the list, and the next save posts it.
    [Theory]
    [InlineData(BankAccountStatus.VerificationSent)]
    [InlineData(BankAccountStatus.Verified)]
    [InlineData(BankAccountStatus.Failed)]
    [InlineData(BankAccountStatus.Closed)]
    public async Task AdminEditor_TheListOfStatuses_StartsWithTheOneTheAccountHas(BankAccountStatus status)
    {
        // Arrange
        var context = new BankingTestContext();
        var account = await AccountAsync(context, status);

        // Act
        var options = BankAccountDisplayDriver.StatusValues(account.Status);

        // Assert
        Assert.Equal(status, options[0]);
        Assert.Equal(options.Count, options.Distinct().Count());
    }

    [Fact]
    public async Task AdminEditor_TheStatusTheAccountGotMeanwhile_IsNotRefused()
    {
        // Arrange
        var context = new BankingTestContext();
        var account = await AccountAsync(context, BankAccountStatus.Failed);
        var posted = Post(account, BankAccountStatus.Failed, shown: BankAccountStatus.Verified);

        // Act
        await Driver(context).UpdateAsync(account, posted);

        // Assert
        Assert.True(posted.Updater.ModelState.IsValid);
        Assert.Equal(BankAccountStatus.Failed, account.Status);
    }

    private static IReadOnlyList<string> ErrorsOf(UpdateEditorContext posted, string field)
        => [.. posted.Updater.ModelState.Where(entry => entry.Key.EndsWith("." + field, StringComparison.Ordinal)).SelectMany(entry => entry.Value.Errors).Select(error => error.ErrorMessage)];

    // What the page shows in a field instead of what was posted, or null.
    private static string Shown(UpdateEditorContext posted, string field)
    {
        var entry = posted.Updater.ModelState.SingleOrDefault(entry => entry.Key.EndsWith("." + field, StringComparison.Ordinal)).Value;

        Assert.Equal(entry?.AttemptedValue, entry?.RawValue);

        return entry?.AttemptedValue;
    }

    private static UpdateEditorContext Post(BankAccount account, BankAccountStatus status, string routingNumber = null, string accountNumber = null, bool isOwn = false)
        => Post(account, status, account.Status, BankAccountNumberHistory.VersionOf(account), routingNumber, accountNumber, isOwn);

    private static UpdateEditorContext Post(BankAccount account, BankAccountStatus status, long? version)
        => Post(account, status, account.Status, version);

    private static UpdateEditorContext Post(BankAccount account, BankAccountStatus status, BankAccountStatus? shown, string accountNumber = null)
        => Post(account, status, shown, BankAccountNumberHistory.VersionOf(account), accountNumber: accountNumber);

    private static UpdateEditorContext Post(BankAccount account, BankAccountStatus status, BankAccountStatus? shown, long? version, string routingNumber = null, string accountNumber = null, bool isOwn = false)
        => PostedFormUpdateModel.CreateContext(
            new BankAccountViewModel
            {
                Name = account.Name,
                HolderName = account.HolderName,
                Kind = account.Kind,
                Country = account.Country,
                Currency = account.Currency,
                RoutingNumber = routingNumber,
                AccountNumber = accountNumber,
                Status = status,
                ShownStatus = shown,
                ShownNumbersVersion = version,
                ShownRoutingNumber = account.RoutingNumber,
                ShownKind = account.Kind,
            },
            isNew: false,
            isOwn ? BankAccountEditorGroups.Own : string.Empty);

    private static BankAccountDisplayDriver Driver(BankingTestContext context)
    {
        var directory = new Mock<IPartyDirectory>();

        directory.SetupGet(entry => entry.Kinds).Returns(["Staff"]);
        directory
            .Setup(entry => entry.GetNameAsync(It.IsAny<PartyRef>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((PartyRef party, CancellationToken _) => party == new PartyRef("Staff", "1") ? "Pat Doe" : null);
        directory
            .Setup(entry => entry.GetNamesAsync(It.IsAny<IEnumerable<PartyRef>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<PartyRef, string>());

        return new BankAccountDisplayDriver(
            context.Service,
            directory.Object,
            [],
            new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = TestSecurity.User("admin") } },
            RecipeRoundTrip.Localizer<BankAccountDisplayDriver>());
    }

    private static BankAccountsDeploymentSource Source(BankingTestContext context)
        => new(
            context.Manager,
            context.Service,
            new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = TestSecurity.User("admin") } },
            TestSecurity.Granting(BankingPermissions.ManageBankAccounts),
            new RecordingNotifier(),
            new EchoHtmlLocalizer<BankAccountsDeploymentSource>(),
            RecipeRoundTrip.Localizer<BankAccountsDeploymentSource>());
}
