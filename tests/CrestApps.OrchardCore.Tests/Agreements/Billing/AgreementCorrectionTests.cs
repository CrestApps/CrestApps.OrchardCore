using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Invoicing;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Invoicing.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.DependencyInjection;
using static CrestApps.OrchardCore.Tests.Agreements.Billing.AgreementBillingKit;

namespace CrestApps.OrchardCore.Tests.Agreements.Billing;

/// <summary>
/// What an agreement still bills once something about it, or about its invoices, was changed: a line that is billed in
/// another way, a credit that was let go or deleted, an invoice that was deleted or voided, and what is due before the first
/// day billed.
/// </summary>
public sealed class AgreementCorrectionTests
{
    [Theory]
    [InlineData(AdditionProRata.Daily)]
    [InlineData(AdditionProRata.None)]
    public async Task ByTheQuarterInsteadOfTheMonth_StartsAfterTheMonthThatIsBilled(AdditionProRata proRata)
    {
        // Arrange (November is billed in advance)
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line(proRata: proRata)]);

        // Act
        kit.Now = new DateTime(2026, 11, 16, 9, 0, 0, DateTimeKind.Utc);
        await kit.AmendAsync(agreement.ItemId, item =>
        {
            item.Additions[0].Frequency = AdditionFrequency.Quarter;
            item.Additions[0].UnitPrice = 900m;
        });
        await kit.SyncAsync(agreement.ItemId);
        var november = await kit.InvoicesAsync();
        kit.Now = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
        await kit.SyncDueAsync();
        var december = await kit.InvoicesAsync();
        kit.Now = new DateTime(2027, 1, 1, 9, 0, 0, DateTimeKind.Utc);
        await kit.SyncDueAsync();
        await kit.SyncDueAsync();

        // Assert (December is 31 of the quarter's 92 days)
        Assert.Equal([300m], november.Select(invoice => invoice.Totals.Total));
        Assert.Equal([300m, 303.26m], december.Select(invoice => invoice.Totals.Total));
        Assert.Equal((new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31)), (december[1].Lines[0].ServiceStart, december[1].Lines[0].ServiceEnd));
        Assert.Equal([300m, 303.26m, 900m], (await kit.InvoicesAsync()).Select(invoice => invoice.Totals.Total));
        Assert.Empty(await kit.CreditNotesAsync(november[0].ItemId));
    }

    [Theory]
    [InlineData(AdditionProRata.Daily)]
    [InlineData(AdditionProRata.None)]
    public async Task InArrearsInsteadOfInAdvance_StartsAfterTheMonthThatIsBilled(AdditionProRata proRata)
    {
        // Arrange
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line(proRata: proRata)]);

        // Act
        kit.Now = new DateTime(2026, 11, 16, 9, 0, 0, DateTimeKind.Utc);
        await kit.AmendAsync(agreement.ItemId, item => item.Additions[0].Timing = AdditionTiming.Arrears);
        kit.Now = new DateTime(2026, 11, 30, 9, 0, 0, DateTimeKind.Utc);
        await kit.SyncDueAsync();
        var november = await kit.InvoicesAsync();
        kit.Now = new DateTime(2026, 12, 31, 9, 0, 0, DateTimeKind.Utc);
        await kit.SyncDueAsync();
        await kit.SyncDueAsync();

        // Assert
        Assert.Single(november);
        Assert.Equal([300m, 300m], (await kit.InvoicesAsync()).Select(invoice => invoice.Totals.Total));
        Assert.Empty(await kit.CreditNotesAsync(november[0].ItemId));
    }

    // The other way round, with nothing billed of the month yet: its first half in arrears, the rest in advance.
    [Fact]
    public async Task InAdvanceInsteadOfInArrears_BillsEachDayOfTheMonthOnce()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line(timing: AdditionTiming.Arrears)]);

        // Act
        kit.Now = new DateTime(2026, 11, 16, 9, 0, 0, DateTimeKind.Utc);
        await kit.AmendAsync(agreement.ItemId, item => item.Additions[0].Timing = AdditionTiming.Advance);
        await kit.SyncAsync(agreement.ItemId);
        kit.Now = new DateTime(2026, 11, 30, 9, 0, 0, DateTimeKind.Utc);
        await kit.SyncDueAsync();

        // Assert
        Assert.Equal(300m, (await kit.InvoicesAsync()).Sum(invoice => invoice.Totals.Total));
    }

    [Fact]
    public async Task AReductionThatWasNotCredited_TakenBack_BillsNothingAgain()
    {
        // Arrange (10 seats at 30)
        await using var kit = await CreateAsync(new AgreementBillingSettings { CreditUnusedDays = false });
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line(price: 30m, quantity: 10)]);
        kit.Now = new DateTime(2026, 11, 16, 9, 0, 0, DateTimeKind.Utc);

        // Act (5 for half of the month is 75 less, which nobody gave back; then 10 again, and 12)
        await SeatsAsync(kit, agreement.ItemId, 5);
        await SeatsAsync(kit, agreement.ItemId, 10);
        var again = await kit.InvoicesAsync();
        await SeatsAsync(kit, agreement.ItemId, 5);
        await SeatsAsync(kit, agreement.ItemId, 12);

        // Assert
        Assert.Equal(300m, Assert.Single(again).Totals.Total);
        Assert.Equal([300m, 30m], (await kit.InvoicesAsync()).Select(invoice => invoice.Totals.Total));
        Assert.Equal(330m, (await kit.FindAsync(agreement.ItemId)).Charges.Sum(charge => charge.Amount));
    }

    [Fact]
    public async Task ADraftCreditThatWasDeleted_GaveNothingBack()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line(price: 30m, quantity: 10)]);
        var invoice = Assert.Single(await kit.InvoicesAsync());
        kit.Now = new DateTime(2026, 11, 16, 9, 0, 0, DateTimeKind.Utc);
        await SeatsAsync(kit, agreement.ItemId, 5);
        var draft = Assert.Single(await kit.CreditNotesAsync(invoice.ItemId));

        // Act (deleted while it is still due, it is drafted again; deleted once it isn't, it is gone)
        await DeleteAsync(kit, draft);
        await kit.SyncAsync(agreement.ItemId);
        var redrafted = Assert.Single(await kit.CreditNotesAsync(invoice.ItemId));
        await SeatsAsync(kit, agreement.ItemId, 10);
        await DeleteAsync(kit, redrafted);
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        Assert.Equal((75m, 75m), (draft.Totals.Total, redrafted.Totals.Total));
        Assert.NotEqual(draft.ItemId, redrafted.ItemId);
        Assert.Empty(await kit.CreditNotesAsync(invoice.ItemId));
        Assert.Equal(300m, Assert.Single(await kit.InvoicesAsync()).Totals.Total);
        Assert.Equal(300m, (await kit.FindAsync(agreement.ItemId)).Charges.Sum(charge => charge.Amount));
    }

    [Fact]
    public async Task ACreditThatWasIssued_IsBilledAgain_WhenTheDaysRunAfterAll()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line(price: 30m, quantity: 10)]);
        var invoice = Assert.Single(await kit.InvoicesAsync());
        kit.Now = new DateTime(2026, 11, 16, 9, 0, 0, DateTimeKind.Utc);
        await SeatsAsync(kit, agreement.ItemId, 5);
        await kit.IssueCreditNoteAsync(Assert.Single(await kit.CreditNotesAsync(invoice.ItemId)).ItemId);

        // Act
        await SeatsAsync(kit, agreement.ItemId, 10);
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        Assert.Equal([300m, 75m], (await kit.InvoicesAsync()).Select(item => item.Totals.Total));
    }

    // An older agreement may have prices and no currency: the site's default would be a guess on an invoice.
    [Fact]
    public async Task WithoutACurrency_NothingIsBilled_UntilTheAgreementNamesOne()
    {
        // Arrange (Invoicing's default is USD)
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()], tell: false);
        await kit.ChangeAsync(agreement.ItemId, item => item.Currency = null);
        await kit.TellAsync();
        await kit.SyncAsync(agreement.ItemId);
        var before = await kit.InvoicesAsync();
        var problem = (await kit.FindAsync(agreement.ItemId)).Problem;

        // Act
        await kit.ChangeAsync(agreement.ItemId, item => item.Currency = "EUR");
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        Assert.Empty(before);
        Assert.NotNull(problem);
        var invoice = Assert.Single(await kit.InvoicesAsync());
        Assert.Equal(("EUR", 300m), (invoice.Currency, invoice.Totals.Total));
        Assert.Null((await kit.FindAsync(agreement.ItemId)).Problem);
    }

    [Fact]
    public async Task WithoutPrices_TheMissingCurrencyIsNoProblem()
    {
        // Arrange
        await using var kit = await CreateAsync();

        // Act
        var agreement = await kit.CreateAgreementAsync(item => item.Currency = null);
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        Assert.Null((await kit.FindAsync(agreement.ItemId)).Problem);
    }

    // Whichever of the two comes first: 17 days of 30 are left of a, at 300, and of b, at 60.
    [Theory]
    [InlineData("a", 170, "b", 34)]
    [InlineData("b", 34, "a", 170)]
    public async Task ABlockedCredit_HoldsUpNoOther(string blocked, int blockedAmount, string other, int otherAmount)
    {
        // Arrange (two invoices of November; someone has a draft credit note of one)
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line("a")]);
        await kit.AmendAsync(agreement.ItemId, item => item.Additions.Add(Line("b", 60m)));
        await kit.SyncAsync(agreement.ItemId);
        var invoices = await kit.InvoicesAsync();
        var first = invoices.Single(invoice => invoice.Lines[0].Name == blocked);
        var second = invoices.Single(invoice => invoice.Lines[0].Name == other);
        var byHand = await kit.RunAsync(services => services.GetRequiredService<ICreditNoteCommandService>().CreateDraftAsync(first.ItemId, TestContext.Current.CancellationToken));

        // Act
        await kit.ApplyAsync(agreement.ItemId, AgreementAction.Cancel);
        await kit.SyncAsync(agreement.ItemId);
        var record = await kit.FindAsync(agreement.ItemId);
        var meanwhile = await kit.CreditNotesAsync(second.ItemId);
        await DeleteAsync(kit, byHand.CreditNote);
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        Assert.True(record.Invoices.Single(invoice => invoice.InvoiceId == first.ItemId).AwaitsCredit);
        Assert.False(record.Invoices.Single(invoice => invoice.InvoiceId == second.ItemId).AwaitsCredit);
        Assert.Equal(otherAmount, Assert.Single(meanwhile).Totals.Total);
        Assert.Equal(otherAmount, Assert.Single(await kit.CreditNotesAsync(second.ItemId)).Totals.Total);
        Assert.Equal(blockedAmount, Assert.Single(await kit.CreditNotesAsync(first.ItemId)).Totals.Total);
        Assert.DoesNotContain((await kit.FindAsync(agreement.ItemId)).Invoices, invoice => invoice.AwaitsCredit);
    }

    [Fact]
    public async Task ADeletedDraft_IsBilledAgain()
    {
        // Arrange (sent back by its approver, and deleted)
        await using var kit = await CreateAsync();
        await kit.SetApprovalAsync(50m);
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.Kind = AgreementKinds.FixedPrice;
            item.Additions = [Line()];
            item.Milestones = [new AgreementMilestone { Id = "design", Name = "Design", Amount = 1500m, DueDate = new DateOnly(2026, 11, 10) }];
        });
        var draft = Assert.Single(await kit.InvoicesAsync());
        var billed = Assert.Single((await kit.FindAgreementAsync(agreement.ItemId)).Milestones);
        await kit.Harness.RunAsync(commands => commands.RejectAsync(draft.ItemId, "sam", "Wrong", TestContext.Current.CancellationToken));

        // Act
        await kit.DeleteInvoiceAsync(draft.ItemId);
        await kit.SyncAsync(agreement.ItemId);
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        var again = Assert.Single(await kit.InvoicesAsync());
        var milestone = Assert.Single((await kit.FindAgreementAsync(agreement.ItemId)).Milestones);
        Assert.Equal((draft.ItemId, draft.ItemId), (billed.BillableItemId, draft.ItemId));
        Assert.NotEqual(draft.ItemId, again.ItemId);
        Assert.Equal((1800m, 1800m), (draft.Totals.Total, again.Totals.Total));
        Assert.Equal((MilestoneStatus.Billed, again.ItemId), (milestone.Status, milestone.BillableItemId));
    }

    [Fact]
    public async Task AVoidInvoice_IsBilledAgainOnlyWhenAsked_AndOnce()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var invoice = Assert.Single(await kit.InvoicesAsync());
        var open = await BillAgainAsync(kit, agreement.ItemId, invoice.ItemId);
        await kit.Harness.RunAsync(commands => commands.VoidAsync(invoice.ItemId, "Wrong address", TestContext.Current.CancellationToken));

        // Act
        await kit.SyncAsync(agreement.ItemId);
        await kit.SyncAsync(agreement.ItemId);
        var shown = Assert.Single((await kit.FindAsync(agreement.ItemId)).Invoices);
        var before = (await kit.InvoicesAsync()).Count;
        var asked = await BillAgainAsync(kit, agreement.ItemId, invoice.ItemId);
        var twice = await BillAgainAsync(kit, agreement.ItemId, invoice.ItemId);
        var other = await BillAgainAsync(kit, agreement.ItemId, "not-one-of-its");

        // Assert
        Assert.False(open.Succeeded);
        Assert.Equal((true, false, 1), (shown.IsVoid, shown.IsReleased, before));
        Assert.True(asked.Succeeded, string.Join(" ", asked.Errors));
        Assert.False(twice.Succeeded);
        Assert.False(other.Succeeded);
        Assert.Equal([InvoiceStatus.Void, InvoiceStatus.Open], (await kit.InvoicesAsync()).Select(item => item.Status).Order(Comparer<InvoiceStatus>.Create((left, right) => right.CompareTo(left))));
        Assert.Equal(300m, (await kit.InvoicesAsync()).Single(item => item.Status == InvoiceStatus.Open).Totals.Total);
    }

    // A new agreement is billed for everything, however early it is due.
    [Fact]
    public async Task ADepositDueBeforeTheStart_IsBilled()
    {
        // Arrange
        await using var kit = await CreateAsync();

        // Act
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.Kind = AgreementKinds.FixedPrice;
            item.StartDate = new DateOnly(2026, 12, 1);
            item.Milestones = [new AgreementMilestone { Id = "deposit", Name = "Deposit", Amount = 500m, DueDate = new DateOnly(2026, 11, 13) }];
        });
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        Assert.Equal(500m, Assert.Single(await kit.InvoicesAsync()).Totals.Total);
        Assert.Empty((await kit.FindAsync(agreement.ItemId)).Skipped);
    }

    [Fact]
    public async Task WhatWasDueBeforeAnOlderAgreementWasBilled_IsShown_NotBilled()
    {
        // Arrange (it ran since September, and billing finds it on 13 November)
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.Kind = AgreementKinds.FixedPrice;
            item.StartDate = new DateOnly(2026, 9, 1);
            item.Additions = [Line()];
            item.Milestones = [new AgreementMilestone { Id = "design", Name = "Design", Amount = 1500m, DueDate = new DateOnly(2026, 11, 2) }];
        }, tell: false);

        // Act
        kit.Now = Start.AddHours(2);
        await kit.SyncDueAsync();
        await kit.SyncDueAsync();

        // Assert
        var record = await kit.FindAsync(agreement.ItemId);
        Assert.Empty(await kit.InvoicesAsync());
        Assert.Equal(
            [("Design", 1, new DateOnly(2026, 11, 2)), ("support", 3, new DateOnly(2026, 11, 1))],
            record.Skipped.OrderBy(skipped => skipped.Description, StringComparer.OrdinalIgnoreCase).Select(skipped => (skipped.Description, skipped.Count, skipped.LastDueDate)));
        Assert.Equal(MilestoneStatus.Pending, Assert.Single((await kit.FindAgreementAsync(agreement.ItemId)).Milestones).Status);
    }

    // Marked by hand, it is meant to be billed, however early it was due.
    [Fact]
    public async Task AMilestoneMarkedBillable_IsBilled_AlsoWhenItWasDueBeforeTheFirstDayBilled()
    {
        // Arrange (as above: billing finds the agreement on 13 November)
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.Kind = AgreementKinds.FixedPrice;
            item.StartDate = new DateOnly(2026, 9, 1);
            item.Milestones =
            [
                new AgreementMilestone { Id = "design", Name = "Design", Amount = 1500m, DueDate = new DateOnly(2026, 11, 2) },
                new AgreementMilestone { Id = "build", Name = "Build", Amount = 700m, DueDate = new DateOnly(2026, 11, 3) },
            ];
        }, tell: false);
        kit.Now = Start.AddHours(2);
        await kit.SyncDueAsync();

        // Act
        await kit.RunAsync(services => services.GetRequiredService<IAgreementMilestoneService>().MarkAsync(agreement.ItemId, "design", MilestoneStatus.Billable, cancellationToken: TestContext.Current.CancellationToken));
        await kit.SyncAsync(agreement.ItemId);
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        Assert.Equal(1500m, Assert.Single(await kit.InvoicesAsync()).Totals.Total);
        Assert.Equal("Build", Assert.Single((await kit.FindAsync(agreement.ItemId)).Skipped).Description);
    }

    // The last month of an agreement billed whole, up to 20 November, whose renewal bills the line in another way or not at
    // all: each day is billed once, whichever of the two is billed first.
    [Theory]
    [InlineData("same", 0, 300_00)]
    [InlineData("removed", 200_00, 0)]
    [InlineData("daily", 200_00, 100_00)]
    [InlineData("shorter", 195_65, 100_00)]
    [InlineData("daily", 200_00, 100_00, true)]
    [InlineData("shorter", 195_65, 100_00, true)]
    public async Task ThePeriodARenewalShares_IsBilledByIt_OnlyWhenItBillsTheLineWhole(string change, int firstCents, int secondCents, bool isRenewalFirst = false)
    {
        // Arrange (renewed early, and the renewal is changed before it starts)
        await using var kit = await CreateAsync();
        var isShorter = change == "shorter";
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.EndDate = new DateOnly(2026, 11, 20);
            item.Additions = [Line(price: isShorter ? 900m : 300m, frequency: isShorter ? AdditionFrequency.Quarter : AdditionFrequency.Month, timing: AdditionTiming.Arrears, proRata: AdditionProRata.None)];
        });
        var renewed = await kit.RunAsync(services => services.GetRequiredService<IAgreementRenewalService>().RenewAsync(agreement.ItemId, cancellationToken: TestContext.Current.CancellationToken));
        Assert.True(renewed.Succeeded, string.Join(" ", renewed.Errors));
        var renewalId = renewed.Created.ItemId;
        await kit.ChangeAsync(renewalId, item =>
        {
            switch (change)
            {
                case "removed":
                    item.Additions = [];
                    break;
                case "daily":
                    item.Additions[0].ProRata = AdditionProRata.Daily;
                    break;
                case "shorter":
                    item.Additions[0].Frequency = AdditionFrequency.Month;
                    item.Additions[0].UnitPrice = 300m;
                    break;
            }
        });

        // Act
        kit.Now = new DateTime(2026, 11, 30, 9, 0, 0, DateTimeKind.Utc);
        await kit.SyncAsync(isRenewalFirst ? renewalId : agreement.ItemId);
        await kit.SyncAsync(isRenewalFirst ? agreement.ItemId : renewalId);
        await kit.SyncDueAsync();

        // Assert
        Assert.Equal(firstCents / 100m, (await kit.FindAsync(agreement.ItemId)).Charges.Sum(charge => charge.Amount));
        Assert.Equal(secondCents / 100m, (await kit.FindAsync(renewalId)).Charges.Sum(charge => charge.Amount));
        Assert.Equal((firstCents + secondCents) / 100m, (await kit.InvoicesAsync()).Sum(invoice => invoice.Totals.Total));
    }

    // A year billed whole at its end, by the renewal; the agreement before it ended in January, and was done with when the
    // renewal was changed to bill its own days only.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARenewalChangedLater_LeavesTheDaysBeforeItToTheAgreementThatWasSettled(bool isBackdated)
    {
        // Arrange
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.EndDate = new DateOnly(2027, 1, 31);
            item.Additions = [Line(price: 3650m, frequency: AdditionFrequency.Year, timing: AdditionTiming.Arrears, proRata: AdditionProRata.None)];
        });
        var renewalId = (await kit.RunAsync(services => services.GetRequiredService<IAgreementRenewalService>().RenewAsync(agreement.ItemId, cancellationToken: TestContext.Current.CancellationToken))).Created.ItemId;
        await kit.ChangeAsync(renewalId, item => item.EndDate = new DateOnly(2027, 12, 31));

        foreach (var day in new DateOnly[] { new(2026, 12, 31), new(2027, 2, 1), new(2027, 2, 6), new(2027, 5, 10), new(2027, 5, 11) })
        {
            kit.Now = day.ToDateTime(new TimeOnly(9, 0), DateTimeKind.Utc);
            await kit.RunLifecycleAsync();
            await kit.TellAsync();
            await kit.SyncDueAsync();
        }

        var invoice = Assert.Single(await kit.InvoicesAsync());
        await kit.RunAsync(services => services.GetRequiredService<IInvoiceCommandService>().WriteOffAsync(invoice.ItemId, "Settled elsewhere", TestContext.Current.CancellationToken));
        await kit.SyncAsync(agreement.ItemId);
        var wasSettled = (await kit.FindAsync(agreement.ItemId)).IsSettled;

        // Act
        await kit.AmendAsync(renewalId, item => item.Additions[0].ProRata = AdditionProRata.Daily, isBackdated ? new DateOnly(2027, 2, 1) : null);
        await kit.TellAsync();
        kit.Now = new DateTime(2027, 12, 31, 9, 0, 0, DateTimeKind.Utc);
        await kit.SyncDueAsync();
        await kit.SyncDueAsync();

        // Assert (31 days and 334 days, at 10 a day)
        Assert.True(wasSettled);
        Assert.Equal(310m, (await kit.FindAsync(agreement.ItemId)).Charges.Where(charge => charge.ServiceStart >= new DateOnly(2027, 1, 1)).Sum(charge => charge.Amount));
        Assert.Equal(3340m, (await kit.FindAsync(renewalId)).Charges.Sum(charge => charge.Amount));
    }

    // The same year, by the day from the start: the agreement that ended in January has nothing due until December.
    [Fact]
    public async Task TheDaysOfAnAgreementThatEnded_InAYearBilledAtItsEnd_AreNotForgotten()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.StartDate = new DateOnly(2027, 1, 1);
            item.EndDate = new DateOnly(2027, 1, 31);
            item.Additions = [Line(price: 3650m, frequency: AdditionFrequency.Year, timing: AdditionTiming.Arrears, proRata: AdditionProRata.Daily)];
        });
        var renewalId = (await kit.RunAsync(services => services.GetRequiredService<IAgreementRenewalService>().RenewAsync(agreement.ItemId, cancellationToken: TestContext.Current.CancellationToken))).Created.ItemId;
        await kit.ChangeAsync(renewalId, item => item.EndDate = new DateOnly(2027, 12, 31));

        // Act
        foreach (var day in new DateOnly[] { new(2027, 2, 1), new(2027, 2, 6), new(2027, 5, 10), new(2027, 5, 11), new(2027, 12, 31) })
        {
            kit.Now = day.ToDateTime(new TimeOnly(9, 0), DateTimeKind.Utc);
            await kit.RunLifecycleAsync();
            await kit.TellAsync();
            await kit.SyncDueAsync();
        }

        // Assert
        Assert.Equal(310m, (await kit.FindAsync(agreement.ItemId)).Charges.Sum(charge => charge.Amount));
        Assert.Equal(3340m, (await kit.FindAsync(renewalId)).Charges.Sum(charge => charge.Amount));
    }

    // Each billed its own days; the renewal then bills the line whole.
    [Fact]
    public async Task ASharedPeriodThatWasBilled_StaysAsItWas_WhenTheRenewalBillsTheLineWholeLater()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.EndDate = new DateOnly(2026, 11, 20);
            item.Additions = [Line(timing: AdditionTiming.Arrears, proRata: AdditionProRata.None)];
        });
        var renewed = await kit.RunAsync(services => services.GetRequiredService<IAgreementRenewalService>().RenewAsync(agreement.ItemId, cancellationToken: TestContext.Current.CancellationToken));
        var renewalId = renewed.Created.ItemId;
        await kit.ChangeAsync(renewalId, item => item.Additions[0].ProRata = AdditionProRata.Daily);
        kit.Now = new DateTime(2026, 11, 30, 9, 0, 0, DateTimeKind.Utc);
        await kit.SyncAsync(agreement.ItemId);
        await kit.SyncAsync(renewalId);

        // Act
        await kit.ChangeAsync(renewalId, item => item.Additions[0].ProRata = AdditionProRata.None);
        await kit.SyncAsync(agreement.ItemId);
        await kit.SyncAsync(renewalId);

        // Assert
        var invoices = await kit.InvoicesAsync();
        Assert.Equal([100m, 200m], invoices.Select(invoice => invoice.Totals.Total).Order());

        foreach (var invoice in invoices)
        {
            Assert.Empty(await kit.CreditNotesAsync(invoice.ItemId));
        }
    }

    // Someone credited part or all of the month by hand before the agreement was canceled: 170 of the 300 no longer run.
    [Theory]
    [InlineData(100, 70)]
    [InlineData(170, 0)]
    [InlineData(300, 0)]
    public async Task WhatWasCreditedByHand_IsNotCreditedAgain(decimal byHand, decimal expected)
    {
        // Arrange
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var invoice = Assert.Single(await kit.InvoicesAsync());
        var drafted = await kit.RunAsync(services => services.GetRequiredService<ICreditNoteCommandService>().CreateDraftAsync(invoice.ItemId, new Dictionary<string, decimal> { [invoice.Lines[0].Id] = byHand }, "Goodwill", cancellationToken: TestContext.Current.CancellationToken));
        await kit.IssueCreditNoteAsync(drafted.CreditNote.ItemId);

        // Act
        await kit.ApplyAsync(agreement.ItemId, AgreementAction.Cancel);
        await kit.SyncAsync(agreement.ItemId);
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        var record = await kit.FindAsync(agreement.ItemId);
        Assert.Equal(expected, (await kit.CreditNotesAsync(invoice.ItemId)).Where(note => note.Status == CreditNoteStatus.Draft).Sum(note => note.Totals.Total));
        Assert.DoesNotContain(record.Invoices, entry => entry.AwaitsCredit);
        Assert.Equal(130m, record.Charges.Sum(charge => charge.Amount));
    }

    [Fact]
    public async Task OnItsLastRunDay_AFinishedPlan_IsNotMadeAgain()
    {
        // Arrange (in arrears, to the end of November)
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.EndDate = new DateOnly(2026, 11, 30);
            item.Additions = [Line(timing: AdditionTiming.Arrears)];
        });
        var plan = await kit.PlanOfAsync(agreement.ItemId);

        // Act
        kit.Now = new DateTime(2026, 11, 30, 9, 0, 0, DateTimeKind.Utc);
        await kit.SyncDueAsync();
        await kit.SyncDueAsync();
        await kit.SyncDueAsync();

        // Assert
        var plans = await kit.RunAsync(async services => (await services.GetRequiredService<IRecurringPlanManager>().GetAllAsync(TestContext.Current.CancellationToken)).ToList());
        Assert.Equal((plan.ItemId, RecurringPlanStatus.Completed), (Assert.Single(plans).ItemId, plans[0].Status));
        Assert.Equal(300m, Assert.Single(await kit.InvoicesAsync()).Totals.Total);
    }

    // Whoever is signed in, wherever they are: the site's day decides.
    [Theory]
    [InlineData("America/Los_Angeles", "Asia/Tokyo", 1)]
    [InlineData("Asia/Tokyo", "America/Los_Angeles", 2)]
    public async Task TheSitesDay_DecidesWhatIsDue(string site, string user, int expected)
    {
        // Arrange
        await using var kit = await CreateAsync();
        await kit.SetSiteZoneAsync(site);
        kit.UserZone = user;
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);

        // Act (evening of 30 November in Los Angeles, morning of 1 December in Tokyo)
        kit.Now = new DateTime(2026, 12, 1, 2, 0, 0, DateTimeKind.Utc);
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        var invoices = await kit.InvoicesAsync();
        Assert.Equal(expected, invoices.Count);
        Assert.Equal(expected == 2 ? new DateOnly(2026, 12, 1) : new DateOnly(2026, 11, 13), invoices.Max(invoice => invoice.IssueDate));
    }

    [Fact]
    public async Task APeriodBilledADayEarly_StaysBilled()
    {
        // Arrange (December is billed on its first day in Tokyo; then the site moves to Los Angeles, where it is November)
        await using var kit = await CreateAsync();
        await kit.SetSiteZoneAsync("Asia/Tokyo");
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        kit.Now = new DateTime(2026, 12, 1, 2, 0, 0, DateTimeKind.Utc);
        await kit.SyncAsync(agreement.ItemId);

        // Act
        await kit.SetSiteZoneAsync("America/Los_Angeles");
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        var invoices = await kit.InvoicesAsync();
        Assert.Equal(2, invoices.Count);

        foreach (var invoice in invoices)
        {
            Assert.Empty(await kit.CreditNotesAsync(invoice.ItemId));
        }

        Assert.Equal(600m, (await kit.FindAsync(agreement.ItemId)).Charges.Sum(charge => charge.Amount));
    }

    [Fact]
    public async Task Profitability_CountsWhatIsIssuedAndStands()
    {
        // Arrange (three months: November stands and is credited in part on a draft, December is void, January is a draft)
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line(price: 30m, quantity: 10)]);
        var november = Assert.Single(await kit.InvoicesAsync());
        kit.Now = new DateTime(2026, 11, 16, 9, 0, 0, DateTimeKind.Utc);
        await SeatsAsync(kit, agreement.ItemId, 5);
        var drafted = await RevenueAsync(kit, agreement.ItemId);
        await kit.IssueCreditNoteAsync(Assert.Single(await kit.CreditNotesAsync(november.ItemId)).ItemId);
        var credited = await RevenueAsync(kit, agreement.ItemId);

        // Act
        kit.Now = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
        await kit.SyncAsync(agreement.ItemId);
        var december = await RevenueAsync(kit, agreement.ItemId);
        await kit.Harness.RunAsync(commands => commands.VoidAsync((kit.InvoicesAsync().GetAwaiter().GetResult())[^1].ItemId, "Wrong", TestContext.Current.CancellationToken));
        var voided = await RevenueAsync(kit, agreement.ItemId);
        await kit.SetApprovalAsync(50m);
        kit.Now = new DateTime(2027, 1, 1, 9, 0, 0, DateTimeKind.Utc);
        await kit.SyncAsync(agreement.ItemId);
        var unissued = await RevenueAsync(kit, agreement.ItemId);

        // Assert
        Assert.Equal(3, (await kit.InvoicesAsync()).Count);
        Assert.Equal((300m, 225m, 375m, 225m, 225m), (drafted, credited, december, voided, unissued));
    }

    private static async Task SeatsAsync(AgreementBillingKit kit, string agreementId, decimal seats)
    {
        await kit.AmendAsync(agreementId, item => item.Additions[0].Quantity = seats);
        await kit.SyncAsync(agreementId);
    }

    private static Task<bool> DeleteAsync(AgreementBillingKit kit, CreditNote note)
        => kit.RunAsync(async services =>
        {
            var store = services.GetRequiredService<ICreditNoteStore>();

            return await store.DeleteAsync(await store.FindByIdAsync(note.ItemId, TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
        });

    private static Task<AgreementBillingResult> BillAgainAsync(AgreementBillingKit kit, string agreementId, string invoiceId)
        => kit.RunAsync(services => services.GetRequiredService<IAgreementBillingService>().BillAgainAsync(agreementId, invoiceId, TestContext.Current.CancellationToken));

    private static Task<decimal> RevenueAsync(AgreementBillingKit kit, string agreementId)
        => kit.RunAsync(async services =>
        {
            var input = new AgreementProfitabilityInput();
            var agreement = await services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreementId, TestContext.Current.CancellationToken);

            foreach (var source in services.GetServices<IAgreementProfitabilitySource>().Where(source => source.GetType().Namespace.Contains("Invoicing", StringComparison.Ordinal)))
            {
                await source.ContributeAsync(agreement, input, TestContext.Current.CancellationToken);
            }

            return input.Revenue.Sum(revenue => revenue.Amount);
        });
}
