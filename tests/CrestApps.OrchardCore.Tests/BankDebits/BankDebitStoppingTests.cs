using CrestApps.OrchardCore.Banking.BankDebits.Core.Handlers;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.Tests.Doubles;

namespace CrestApps.OrchardCore.Tests.BankDebits;

/// <summary>
/// What the bank said about one debit stops the others from the same account, also those in a file that did not leave yet.
/// </summary>
public sealed class BankDebitStoppingTests
{
    [Fact]
    public async Task AnUnauthorizedReturn_RevokesTheAuthorization_AndEndsTheDebitsThatWait()
    {
        // Arrange: one debit was sent, another waits.
        var context = new BankDebitsTestContext();
        var account = await context.Ach.AccountAsync("123456789");
        var authorization = context.Authorize("6789");

        await CreateAsync(context, account, "1");
        await context.SendAsync(await context.FileAsync(await context.Ach.OriginatorAsync()));
        await CreateAsync(context, account, "2");

        var returned = context.Store.Entries.Single(debit => debit.Source.Id == "1");

        // Act
        await context.ReturnAsync(returned, "R10");
        await TellAsync(context, returned);

        // Assert
        Assert.Equal(PaymentAuthorizationStatus.Revoked, authorization.Status);
        Assert.Equal(BankDebitStatus.Canceled, context.Store.Entries.Single(debit => debit.Source.Id == "2").Status);
    }

    [Fact]
    public async Task AReturnForAClosedAccount_FailsTheAccount()
    {
        // Arrange
        var context = new BankDebitsTestContext();
        var account = await context.Ach.AccountAsync("123456789");

        context.Authorize("6789");
        await CreateAsync(context, account, "1");
        await context.SendAsync(await context.FileAsync(await context.Ach.OriginatorAsync()));

        var returned = context.Store.Entries.Single();

        // Act
        await context.ReturnAsync(returned, "R02");
        await TellAsync(context, returned);

        // Assert
        Assert.Equal(BankAccountStatus.Failed, (await context.Ach.Banking.Manager.FindByIdAsync(account.ItemId, TestContext.Current.CancellationToken)).Status);
    }

    [Fact]
    public async Task AFileWithADebitThatMayNoLongerBeMade_IsNotSent()
    {
        // Arrange
        var context = new BankDebitsTestContext();
        var account = await context.Ach.AccountAsync("123456789");
        var authorization = context.Authorize("6789");

        await CreateAsync(context, account, "1");

        var file = await context.Ach.FileService.FindByIdAsync(await context.FileAsync(await context.Ach.OriginatorAsync()), TestContext.Current.CancellationToken);
        var before = await context.Ach.FileService.CheckSendAsync(file, TestContext.Current.CancellationToken);

        // Act
        authorization.Status = PaymentAuthorizationStatus.Revoked;

        var after = await context.Ach.FileService.CheckSendAsync(file, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(before);
        Assert.Contains("Pat Doe", after, StringComparison.Ordinal);
    }

    private static async Task CreateAsync(BankDebitsTestContext context, BankAccount account, string sourceId)
    {
        var result = await context.Service.CreateAsync(BankDebitsTestContext.Request(account, sourceId), TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded, string.Join(' ', result.Errors));
    }

    private static Task TellAsync(BankDebitsTestContext context, BankDebit debit)
        => new BankDebitReturnObserver(
            context.Authorizations,
            context.Ach.Banking.Manager,
            context.Ach.Banking.Service,
            context.Service,
            RecipeRoundTrip.Localizer<BankDebitReturnObserver>()).OnChangedAsync(new BankDebitChange { Debit = debit, Kind = BankDebitChangeKind.Returned }, TestContext.Current.CancellationToken);
}
