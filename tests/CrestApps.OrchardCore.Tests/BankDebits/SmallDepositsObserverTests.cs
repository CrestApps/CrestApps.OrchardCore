using CrestApps.OrchardCore.Banking.BankDebits;
using CrestApps.OrchardCore.Banking.BankDebits.Core.Handlers;
using CrestApps.OrchardCore.Banking.BankDebits.Core.Services;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.Core.Services;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Tests.Banking;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.BankDebits;

/// <summary>
/// The two deposits that check an account end together: when the bank refuses one, the other is not sent any more.
/// </summary>
public sealed class SmallDepositsObserverTests
{
    [Theory]
    [InlineData(DisbursementStatus.Pending, DisbursementStatus.Canceled)]
    [InlineData(DisbursementStatus.Submitted, DisbursementStatus.Submitted)]
    public async Task WhenADepositComesBack_TheOtherOneIsNotSent(DisbursementStatus other, DisbursementStatus expected)
    {
        // Arrange
        var banking = new BankingTestContext();
        var checks = new InMemoryBankAccountCheckStore();
        var account = await banking.CreateAsync("123456789", new PartyRef("Contact", "pat"));
        var deposits = new[] { DisbursementStatus.Returned, other }.Select((status, index) => new Disbursement
        {
            ItemId = "deposit-" + (index + 1),
            SourceKind = DisbursementsConstants.AccountCheckSourceKind,
            SourceId = "check-1:" + (index + 1),
            Status = status,
        }).ToArray();
        var store = new Mock<IDisbursementStore>();
        var service = new Mock<IDisbursementService>();
        var clock = new Mock<IClock>();

        clock.SetupGet(entry => entry.UtcNow).Returns(() => banking.Now);
        store.Setup(entry => entry.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(deposits.FirstOrDefault(deposit => deposit.ItemId == id)));
        service.Setup(entry => entry.CancelAsync(It.IsAny<Disbursement>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((Disbursement deposit, string _, CancellationToken _) => deposit.Status = DisbursementStatus.Canceled)
            .ReturnsAsync(true);
        account.Status = BankAccountStatus.VerificationSent;
        await checks.CreateAsync(new BankAccountCheck
        {
            ItemId = "check-1",
            BankAccountId = account.ItemId,
            NumberVersion = BankAccountCheckService.VersionOf(account),
            Status = BankAccountCheckStatus.Sending,
            DisbursementIds = [.. deposits.Select(deposit => deposit.ItemId)],
        }, TestContext.Current.CancellationToken);

        var services = new ServiceCollection()
            .AddSingleton(store.Object)
            .AddSingleton(service.Object)
            .BuildServiceProvider();
        var observer = new SmallDepositsObserver(services, checks, banking.Manager, banking.Service, Mock.Of<ISiteService>(), clock.Object);

        // Act
        await observer.OnChangedAsync(new DisbursementChange { Disbursement = deposits[0], Kind = DisbursementChangeKind.Returned }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(BankAccountCheckStatus.Returned, checks.Entries.Single().Status);
        Assert.Equal(expected, deposits[1].Status);
    }
}
