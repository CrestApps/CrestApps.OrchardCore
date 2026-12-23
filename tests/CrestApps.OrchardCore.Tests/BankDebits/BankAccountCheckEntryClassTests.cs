using CrestApps.Core;
using CrestApps.OrchardCore.Banking.BankDebits;
using CrestApps.OrchardCore.Banking.BankDebits.Core.Services;
using CrestApps.OrchardCore.Banking.DirectDeposit;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PaymentAuthorizations;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Services;
using CrestApps.OrchardCore.SensitiveData;
using CrestApps.OrchardCore.Tests.Disbursements;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Settings;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.BankDebits;

/// <summary>
/// What checks an account goes to a business in a CCD batch of the bank file, and to a person in a PPD batch.
/// </summary>
public sealed class BankAccountCheckEntryClassTests
{
    private static readonly DateOnly _arrival = new(2026, 11, 16);

    [Theory]
    [InlineData(false, PartyKinds.Account, null, "CCD")]
    [InlineData(false, PartyKinds.Contact, null, "PPD")]
    [InlineData(false, PartyKinds.User, null, "PPD")]

    // Checked again after the owner signed and said whose account it is.
    [InlineData(false, PartyKinds.Account, BankAccountHolderType.Consumer, "PPD")]
    [InlineData(false, PartyKinds.Customer, BankAccountHolderType.Business, "CCD")]
    [InlineData(true, PartyKinds.Account, null, "CCD")]
    [InlineData(true, "Staff", null, "PPD")]
    [InlineData(true, PartyKinds.Customer, BankAccountHolderType.Business, "CCD")]
    public async Task TheEntriesThatCheckAnAccount_AreOfTheClassOfItsHolder(bool isTestEntry, string ownerKind, BankAccountHolderType? signedAs, string expected)
    {
        // Arrange
        var context = new DisbursementsTestContext();
        await context.OriginAsync();
        var account = await context.Banking.CreateAsync("123456789", new PartyRef(ownerKind, "owner-1"));
        var authorizations = new InMemoryPaymentAuthorizationService(() => _arrival);

        // The newest comes first. One that was never signed, and one for another account, say nothing about this one.
        authorizations.Authorizations.Add(Authorization(account.Owner, "6789", Opposite(signedAs), isSigned: false));
        authorizations.Authorizations.Add(Authorization(account.Owner, "4321", Opposite(signedAs), isSigned: true));

        if (signedAs is { } holder)
        {
            authorizations.Authorizations.Add(Authorization(account.Owner, "6789", holder, isSigned: true));
        }

        IBankAccountVerifier verifier = isTestEntry
            ? new NachaPrenoteVerifier(ServicesOf(context, authorizations), RecipeRoundTrip.Localizer<NachaPrenoteVerifier>())
            : SmallDeposits(context, authorizations);

        // Act
        var codes = await CheckAsync(context, account, verifier);

        // Assert
        Assert.Equal(isTestEntry ? [expected] : [expected, expected], codes);
    }

    // The owner signed for the digits of that day. The bank's correction keeps it the same account, and numbers a person
    // enters may be another one, even with the same last digits.
    [Theory]
    [InlineData(true, "987654321", "CCD")]
    [InlineData(false, "987654321", "PPD")]
    [InlineData(false, "555556789", "PPD")]
    public async Task TheSignedHolder_StaysWithTheAccount_AfterTheNumberChanged(bool isCorrection, string number, string expected)
    {
        // Arrange
        var context = new DisbursementsTestContext();
        await context.OriginAsync();
        var account = await context.Banking.CreateAsync("123456789", new PartyRef(PartyKinds.Customer, "owner-1"));
        var authorizations = new InMemoryPaymentAuthorizationService(() => _arrival);

        authorizations.Authorizations.Add(Authorization(account.Owner, "6789", BankAccountHolderType.Business, isSigned: true));

        Assert.Empty(isCorrection
            ? context.Banking.Service.ApplyCorrection(account, null, number, null)
            : context.Banking.Service.ApplyNumbers(account, null, number));

        // Act
        var codes = await CheckAsync(context, account, SmallDeposits(context, authorizations));

        // Assert
        Assert.Equal([expected, expected], codes);
    }

    // An authorization can wait a long time for its signature, while a newer one is signed at once.
    [Fact]
    public async Task TheSignedHolder_IsTheOneSignedLast_NotTheOneMadeLast()
    {
        // Arrange: the list has the one made last first.
        var context = new DisbursementsTestContext();
        await context.OriginAsync();
        var account = await context.Banking.CreateAsync("123456789", new PartyRef(PartyKinds.Customer, "owner-1"));
        var authorizations = new InMemoryPaymentAuthorizationService(() => _arrival);
        var madeLast = Authorization(account.Owner, "6789", BankAccountHolderType.Consumer, isSigned: true);
        var signedLast = Authorization(account.Owner, "6789", BankAccountHolderType.Business, isSigned: true);

        signedLast.GrantedUtc = madeLast.GrantedUtc.Value.AddDays(3);
        authorizations.Authorizations.Add(madeLast);
        authorizations.Authorizations.Add(signedLast);

        // Act
        var codes = await CheckAsync(context, account, SmallDeposits(context, authorizations));

        // Assert
        Assert.Equal(["CCD", "CCD"], codes);
    }

    private static async Task<string[]> CheckAsync(DisbursementsTestContext context, BankAccount account, IBankAccountVerifier verifier)
    {
        var started = await verifier.StartAsync(account, TestContext.Current.CancellationToken);
        Assert.True(started.Succeeded, started.Message);

        var made = context.Store.Entries.Select(disbursement => disbursement.ItemId).ToArray();
        var (batch, problems) = await context.Service.CreateBatchAsync("Nacha", made, _arrival, TestContext.Current.CancellationToken);
        Assert.Empty(problems);
        Assert.Empty(await context.Service.ReleaseBatchAsync(batch, TestContext.Current.CancellationToken));

        return [.. context.Ach.Entries.Entries.Select(entry => entry.SecCode)];
    }

    private static SmallDepositsVerifier SmallDeposits(DisbursementsTestContext context, IPaymentAuthorizationService authorizations)
        => new(ServicesOf(context, authorizations), RecipeRoundTrip.Localizer<SmallDepositsVerifier>());

    private static BankAccountHolderType Opposite(BankAccountHolderType? holder)
        => holder == BankAccountHolderType.Business ? BankAccountHolderType.Consumer : BankAccountHolderType.Business;

    private static PaymentAuthorization Authorization(PartyRef payer, string lastFour, BankAccountHolderType holder, bool isSigned)
    {
        var authorization = new PaymentAuthorization
        {
            ItemId = $"{lastFour}-{isSigned}",
            Payer = payer,
            Rail = PaymentAuthorizationsConstants.Rails.BankDebit,
            Last4 = lastFour,
            GrantedUtc = isSigned ? new DateTime(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc) : null,
        };

        authorization.Put(new BankDebitAuthorizationDetails { HolderType = holder });

        return authorization;
    }

    private static ServiceProvider ServicesOf(DisbursementsTestContext context, IPaymentAuthorizationService authorizations)
    {
        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(new SiteSettings());
        var clock = new Mock<IClock>();
        clock.SetupGet(entry => entry.UtcNow).Returns(() => context.Banking.Now);

        return new ServiceCollection()
            .AddSingleton<IBankAccountManager>(context.Banking.Manager)
            .AddSingleton(context.Services.GetRequiredService<global::CrestApps.OrchardCore.Banking.AchOrigination.Services.IAchOriginatorProfileService>())
            .AddSingleton(context.Services.GetRequiredService<global::CrestApps.OrchardCore.Banking.Disbursements.Services.IDisbursementService>())
            .AddSingleton<global::OrchardCore.Locking.Distributed.IDistributedLock>(context.Locks)
            .AddSingleton<IBankAccountCheckStore>(new InMemoryBankAccountCheckStore())
            .AddSingleton<ISensitiveValueProtector>(context.Banking.Protector)
            .AddSingleton(authorizations)
            .AddSingleton(siteService.Object)
            .AddSingleton(clock.Object)
            .AddSingleton(Mock.Of<ISession>())
            .BuildServiceProvider();
    }
}
