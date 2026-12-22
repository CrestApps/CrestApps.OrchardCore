using CrestApps.Core;
using CrestApps.OrchardCore.Agreements.Invoicing;
using CrestApps.OrchardCore.Agreements.Invoicing.Drivers;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Invoicing.Services;
using CrestApps.OrchardCore.Agreements.Invoicing.ViewModels;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.DisplayManagement.Notify;
using static CrestApps.OrchardCore.Tests.Agreements.Billing.AgreementBillingKit;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Agreements.Billing;

/// <summary>
/// A charge that is scheduled already is looked at once more when it is made: it waits while reminders are paused, at any
/// level, and while the agreement no longer has it charged, though billing hasn't looked at the agreement since.
/// </summary>
public sealed class AgreementChargeHoldTests
{
    private static readonly AgreementBillingSettings _automatic = new() { DefaultCollectionMode = AgreementCollectionMode.AutoPay };
    private static readonly AgreementBillingSettings _automaticInTenDays = new() { DefaultCollectionMode = AgreementCollectionMode.AutoPay, PaymentTermId = "ten-days" };

    [Theory]
    [InlineData("invoice")]
    [InlineData("transaction")]
    [InlineData("party")]
    public async Task PausedReminders_HoldAChargeThatIsScheduled_UntilTheyAreResumed(string level)
    {
        // Arrange (November's 300 are charged on the 23rd)
        await using var kit = await CreateAsync(_automaticInTenDays, services =>
        {
            DueInTenDays(services);
            AddPage(services);
        });
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var invoice = Assert.Single(await kit.InvoicesAsync());
        await PauseAsync(kit, invoice, level, true);

        // Act (billing doesn't run in between; then it does)
        kit.Now = new DateTime(2026, 11, 23, 9, 0, 0, DateTimeKind.Utc);
        await kit.ChargeDueAsync();
        await kit.SyncDueAsync();
        kit.Now = kit.Now.AddHours(2);
        await kit.ChargeDueAsync();
        var charge = (await kit.Harness.FindTransactionAsync(invoice.TransactionId)).AutoCharge;
        var whilePaused = kit.Harness.ChargedCards.Count;
        var listed = await PausedOnTheCardAsync(kit, agreement.ItemId);
        await PauseAsync(kit, invoice, level, false);
        kit.Now = kit.Now.AddHours(1);
        await kit.ChargeDueAsync();
        await kit.SyncDueAsync();
        await kit.ChargeDueAsync();

        // Assert (it waited: nothing failed, no retry is used up, and nobody is told)
        Assert.Equal(0, whilePaused);
        Assert.Equal((0, null), (charge.Attempts, charge.LastFailure));
        Assert.Equal([invoice.ItemId], listed);
        Assert.Null(Assert.Single(await kit.InvoicesAsync()).SentUtc);
        Assert.Empty(kit.Issues);
        Assert.Equal(["card-1"], kit.Harness.ChargedCards);
        Assert.Equal(InvoiceSettlement.Paid, Assert.Single(await kit.InvoicesAsync()).Settlement);
        Assert.Empty(await PausedOnTheCardAsync(kit, agreement.ItemId));
    }

    [Fact]
    public async Task AnInvoiceDueAtOnce_ForACustomerWhoseRemindersArePaused_WaitsToo()
    {
        // Arrange
        await using var kit = await CreateAsync(_automatic);
        kit.SetCard(true);
        await PauseAsync(kit, null, "party", true);

        // Act
        await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var invoice = Assert.Single(await kit.InvoicesAsync());
        var whilePaused = (Charged: kit.Harness.ChargedCards.Count, invoice.SentUtc, IsScheduled: await kit.ChargedOnAsync(invoice.TransactionId) is not null);
        await PauseAsync(kit, null, "party", false);
        kit.Now = kit.Now.AddHours(1);
        await kit.ChargeDueAsync();

        // Assert
        Assert.Equal((0, null, true), whilePaused);
        Assert.Equal(["card-1"], kit.Harness.ChargedCards);
    }

    // The charge of an installment plan's payment goes the same way.
    [Fact]
    public async Task APartOfAPaymentSchedule_WaitsWhileTheCustomersRemindersArePaused()
    {
        // Arrange
        await using var kit = await CreateAsync();
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        await AgreementCollectionTests.SplitAsync(kit, Assert.Single(await kit.InvoicesAsync()).ItemId);
        await kit.CollectAsync(agreement.ItemId, AgreementCollectionMode.AutoPay);
        await PauseAsync(kit, null, "party", true);

        // Act
        kit.Now = new DateTime(2026, 12, 20, 9, 0, 0, DateTimeKind.Utc);
        await kit.ChargeDueAsync();
        var whilePaused = kit.Harness.ChargedCards.Count;
        await PauseAsync(kit, null, "party", false);
        kit.Now = kit.Now.AddHours(1);
        await kit.ChargeDueAsync();

        // Assert
        Assert.Equal(0, whilePaused);
        Assert.NotEmpty(kit.Harness.ChargedCards);
        Assert.All(kit.Harness.ChargedCards, card => Assert.Equal("card-1", card));
    }

    // Billing takes these charges off when it looks at the agreement, which may be an hour after the charge falls due.
    [Theory]
    [InlineData("by hand")]
    [InlineData("another account")]
    [InlineData("suspended")]
    [InlineData("deleted")]
    public async Task WhatNoLongerMayBeCharged_IsNot_ThoughBillingHasntLookedYet(string change)
    {
        // Arrange
        await using var kit = await CreateAsync(_automaticInTenDays, DueInTenDays);
        kit.SetCard(true);
        kit.SetCard(true, account: "account-2");
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        kit.Now = new DateTime(2026, 11, 23, 9, 0, 0, DateTimeKind.Utc);

        switch (change)
        {
            case "by hand":
                await kit.ChangeAsync(agreement.ItemId, item => item.Put(new AgreementBillingTerms { CollectionMode = AgreementCollectionMode.Manual }));
                break;
            case "another account":
                await kit.ChangeAsync(agreement.ItemId, item => item.AccountId = "account-2");
                break;
            case "suspended":
                await kit.ApplyAsync(agreement.ItemId, AgreementAction.Suspend);
                break;
            default:
                await kit.RunAsync(async services =>
                {
                    var manager = services.GetRequiredService<IAgreementManager>();

                    return await manager.DeleteAsync(await manager.FindByIdAsync(agreement.ItemId, TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
                });
                break;
        }

        // Act
        await kit.ChargeDueAsync();

        // Assert
        Assert.Empty(kit.Harness.ChargedCards);
        Assert.Empty(kit.Issues);
    }

    // Other modules' charges go as they did, whatever is paused.
    [Fact]
    public async Task AnInvoiceThatBillsNoAgreement_IsChargedAsBefore()
    {
        // Arrange
        await using var kit = await CreateAsync(_automaticInTenDays, DueInTenDays);
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var invoice = Assert.Single(await kit.InvoicesAsync());
        await PauseAsync(kit, invoice, "transaction", true);
        await kit.RunAsync(async services =>
        {
            var invoices = services.GetRequiredService<IInvoiceStore>();
            var other = await invoices.FindByIdAsync(invoice.ItemId, TestContext.Current.CancellationToken);

            foreach (var line in other.Lines)
            {
                (line.SourceType, line.SourceId) = (null, null);
            }

            await invoices.UpdateAsync(other, TestContext.Current.CancellationToken);

            return true;
        });

        // Act
        kit.Now = new DateTime(2026, 11, 23, 9, 0, 0, DateTimeKind.Utc);
        await kit.ChargeDueAsync();

        // Assert
        Assert.NotNull(agreement);
        Assert.Equal(["card-1"], kit.Harness.ChargedCards);
    }

    private static Task PauseAsync(AgreementBillingKit kit, Invoice invoice, string level, bool isPaused)
        => level switch
        {
            "party" => kit.RunAsync(async services =>
            {
                await services.GetRequiredService<IPartyCollectionSettingsService>().SaveAsync(new PartyRef(PartyKinds.Account, AccountId), isPaused, lateFeesExempt: false, TestContext.Current.CancellationToken);

                return true;
            }),
            "transaction" => kit.Harness.OnLedgerAsync(ledger => ledger.SetRemindersPausedAsync(invoice.TransactionId, isPaused, TestContext.Current.CancellationToken)),
            _ => kit.RunAsync(async services =>
            {
                var invoices = services.GetRequiredService<IInvoiceStore>();
                var stored = await invoices.FindByIdAsync(invoice.ItemId, TestContext.Current.CancellationToken);
                stored.RemindersPaused = isPaused;
                await invoices.UpdateAsync(stored, TestContext.Current.CancellationToken);
                await services.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);

                return true;
            }),
        };

    private static Task<List<string>> PausedOnTheCardAsync(AgreementBillingKit kit, string agreementId)
        => kit.RunAsync(async services =>
        {
            var model = new AgreementBillingStatusViewModel();
            await ActivatorUtilities.CreateInstance<AgreementBillingDisplayDriver>(services).FillAsync(
                model,
                await services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreementId, TestContext.Current.CancellationToken),
                await services.GetRequiredService<IAgreementBillingService>().FindAsync(agreementId, TestContext.Current.CancellationToken));

            return model.PausedInvoices.Select(invoice => invoice.ItemId).ToList();
        });

    private static void AddPage(IServiceCollection services)
    {
        services.AddSingleton<INotifier>(new RecordingNotifier());
        services.AddSingleton(typeof(IHtmlLocalizer<>), typeof(PassThroughHtmlLocalizer<>));
        services.AddSingleton(Mock.Of<IAuthorizationService>());
    }
}
