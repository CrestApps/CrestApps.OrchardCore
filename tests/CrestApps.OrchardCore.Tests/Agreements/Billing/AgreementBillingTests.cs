using CrestApps.Core;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Invoicing;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Invoicing.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using Microsoft.Extensions.DependencyInjection;
using YesSql;
using static CrestApps.OrchardCore.Tests.Agreements.Billing.AgreementBillingKit;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Agreements.Billing;

/// <summary>
/// What an agreement bills, on real stores: each period, overage, milestone and top-up once whoever asks and however often;
/// collected as the agreement says; and following what happens to the agreement.
/// </summary>
public sealed class AgreementBillingTests
{
    [Fact]
    public async Task ByHand_IssuesTheMonth_AndNeverCharges()
    {
        // Arrange (a card is there to be charged, and isn't)
        await using var kit = await CreateAsync();
        kit.SetCard(true);

        // Act
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        await kit.SyncAsync(agreement.ItemId);
        var plan = await kit.PlanOfAsync(agreement.ItemId);

        // Assert
        var invoice = Assert.Single(await kit.InvoicesAsync());
        Assert.Equal((InvoiceStatus.Open, 300m, false), (invoice.Status, invoice.Totals.Total, invoice.AutoCharge));
        Assert.Equal(new PartyRef(PartyKinds.Account, AccountId), invoice.BillTo.Party);
        Assert.Equal((RecurringPlanMode.Issue, RecurringPlanStatus.Active, new DateOnly(2026, 12, 1)), (plan.Mode, plan.Status, plan.NextRunDate));
        Assert.Equal(new PartyRef(PartyKinds.Account, AccountId), plan.BillTo.Party);
        Assert.Empty(kit.Harness.ChargedCards);
        Assert.Empty(kit.Told);
    }

    // The first defect of #1558: every plan was made to issue only, so an agreement charged automatically never was.
    [Fact]
    public async Task Automatically_ChargesTheAccountsCard_NowAndOnThePlansNextRun()
    {
        // Arrange
        await using var kit = await CreateAsync(new AgreementBillingSettings { DefaultCollectionMode = AgreementCollectionMode.AutoPay });
        kit.SetCard(true);

        // Act
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var plan = await kit.PlanOfAsync(agreement.ItemId);
        kit.Now = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
        await kit.SyncDueAsync();
        await kit.SyncDueAsync();

        // Assert
        var invoices = await kit.InvoicesAsync();
        Assert.Equal(RecurringPlanMode.IssueAndCharge, plan.Mode);
        Assert.Equal(2, invoices.Count);
        Assert.All(invoices, invoice => Assert.Equal((InvoiceSettlement.Paid, 300m, true), (invoice.Settlement, invoice.Totals.Total, invoice.AutoCharge)));
        Assert.Equal(["card-1", "card-1"], kit.Harness.ChargedCards);
        Assert.Equal(new DateOnly(2026, 12, 1), invoices[1].Lines[0].ServiceStart);
        Assert.Equal(new DateOnly(2026, 12, 31), invoices[1].Lines[0].ServiceEnd);
    }

    [Fact]
    public async Task AnAgreementsOwnChoice_WinsOverTheSettings_WhichOnlyCountWhenItsBillingStarts()
    {
        // Arrange
        await using var kit = await CreateAsync(new AgreementBillingSettings { DefaultCollectionMode = AgreementCollectionMode.AutoPay });
        kit.SetCard(true);

        // Act (another choice in the settings later changes neither)
        var byHand = await kit.CreateAgreementAsync(item =>
        {
            item.Additions = [Line()];
            item.Put(new AgreementBillingTerms { CollectionMode = AgreementCollectionMode.Manual });
        });
        var automatic = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        await kit.SetAsync(new AgreementBillingSettings { DefaultCollectionMode = AgreementCollectionMode.Manual });
        await kit.SyncDueAsync();

        // Assert
        Assert.Equal(AgreementCollectionMode.Manual, (await kit.FindAsync(byHand.ItemId)).CollectionMode);
        Assert.Equal(AgreementCollectionMode.AutoPay, (await kit.FindAsync(automatic.ItemId)).CollectionMode);
        Assert.Single(kit.Harness.ChargedCards);
    }

    [Fact]
    public async Task SwitchedToByHand_NothingIsChargedAnyMore()
    {
        // Arrange
        await using var kit = await CreateAsync(new AgreementBillingSettings { DefaultCollectionMode = AgreementCollectionMode.AutoPay });
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);

        // Act
        await kit.ChangeAsync(agreement.ItemId, item => item.Put(new AgreementBillingTerms { CollectionMode = AgreementCollectionMode.Manual }));
        kit.Now = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
        await kit.SyncDueAsync();

        // Assert
        var invoices = await kit.InvoicesAsync();
        Assert.Equal([true, false], invoices.Select(invoice => invoice.AutoCharge));
        Assert.Equal(InvoiceSettlement.Unpaid, invoices[1].Settlement);
        Assert.Single(kit.Harness.ChargedCards);
        Assert.Equal(RecurringPlanMode.Issue, (await kit.PlanOfAsync(agreement.ItemId)).Mode);
    }

    // The second defect of #1558: overage was posted by whoever closed the period, each time it was told.
    [Fact]
    public async Task Overage_IsBilledOncePerClosedPeriod_AtTheRateItClosedWith()
    {
        // Arrange (closing catches up two periods at once; one is history from before)
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => item.StartDate = new DateOnly(2026, 10, 20));
        var october = Closed(agreement.ItemId, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), 90);
        var november = Closed(agreement.ItemId, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), 50, 100m);
        kit.Now = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
        await kit.ChangeAsync(agreement.ItemId, item => item.ClosedPeriods = [Closed(agreement.ItemId, new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 30), 600, isHistory: true), october, november]);

        // Act (told three times, in any order)
        foreach (var period in new[] { november, october, october })
        {
            await kit.RunAsync(async services =>
            {
                foreach (var observer in services.GetServices<IAgreementObserver>())
                {
                    await observer.OnPeriodClosedAsync(await services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreement.ItemId), period);
                }

                return true;
            });
        }

        // Assert (90 minutes at 120 an hour, and 50 minutes at 100, whose hours don't come out even)
        var invoice = Assert.Single(await kit.InvoicesAsync());
        Assert.Equal([180m, 83.33m], invoice.Lines.Select(line => line.Net));
        Assert.Equal((1.5m, 120m), (invoice.Lines[0].Quantity, invoice.Lines[0].UnitPrice));
        Assert.Equal((new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)), (invoice.Lines[1].ServiceStart, invoice.Lines[1].ServiceEnd));
    }

    // Work logged after its month closed counts in the next month to close, and is billed there, not twice.
    [Fact]
    public async Task HoursLoggedLate_AreBilledOnce_InThePeriodTheyCountIn()
    {
        // Arrange (10 hours a month at 120 beyond them; 12 in November)
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => item.Entitlements = [new AgreementEntitlement { Id = "h", Name = "Support hours", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month, OverageRate = 120m }]);
        kit.Usage.Add((agreement.ItemId, new DateTime(2026, 11, 16, 9, 0, 0, DateTimeKind.Utc), 720));

        // Act (November closes; then an hour of it is logged late, and December uses its 10 hours)
        kit.Now = new DateTime(2026, 12, 10, 9, 0, 0, DateTimeKind.Utc);
        await kit.RunLifecycleAsync();
        var november = await kit.InvoicesAsync();
        kit.Usage.Add((agreement.ItemId, new DateTime(2026, 11, 20, 9, 0, 0, DateTimeKind.Utc), 60));
        kit.Usage.Add((agreement.ItemId, new DateTime(2026, 12, 14, 9, 0, 0, DateTimeKind.Utc), 600));
        await kit.RunLifecycleAsync();
        await kit.SyncAsync(agreement.ItemId);
        var stillNovember = await kit.InvoicesAsync();
        kit.Now = new DateTime(2027, 1, 10, 9, 0, 0, DateTimeKind.Utc);
        await kit.RunLifecycleAsync();
        await kit.RunLifecycleAsync();
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        Assert.Equal([240m], november.Select(invoice => invoice.Totals.Total));
        Assert.Equal([240m], stillNovember.Select(invoice => invoice.Totals.Total));
        Assert.Equal([240m, 120m], (await kit.InvoicesAsync()).Select(invoice => invoice.Totals.Total));
    }

    [Fact]
    public async Task Overage_WithoutARate_OrBeforeBillingStarted_IsNotBilled()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => item.Put(new AgreementBillingTerms { BillFrom = new DateOnly(2026, 11, 1) }));

        // Act
        await kit.ChangeAsync(agreement.ItemId, item => item.ClosedPeriods =
        [
            Closed(agreement.ItemId, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), 60),
            Closed(agreement.ItemId, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), 60, rate: null),
        ]);
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        Assert.Empty(await kit.InvoicesAsync());
    }

    [Fact]
    public async Task TwoAtOnce_BillTheMonthOnce()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()], tell: false);

        // Act
        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => kit.RunAsync(services => services.GetRequiredService<IAgreementBillingService>().StartAsync(agreement.ItemId)), TestContext.Current.CancellationToken)));

        // Assert
        Assert.Single(await kit.InvoicesAsync());
    }

    // Two servers whose lock failed them: the one that saves last fails, and its invoice with it.
    [Fact]
    public async Task AnInvoiceMadeFromAStaleRecord_IsNotSaved()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        kit.Now = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
        await kit.RunAsync(async services =>
        {
            var slow = services.GetRequiredService<AgreementBillingStore>();
            var stale = await slow.FindByIdAsync(agreement.ItemId, TestContext.Current.CancellationToken);

            // Act (the other server bills December meanwhile)
            await kit.SyncAsync(agreement.ItemId);
            var invoices = services.GetRequiredService<IInvoiceManager>();
            var invoice = await invoices.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            invoice.Currency = "USD";
            invoice.BillTo = new DocumentParty { Party = new PartyRef(PartyKinds.Account, AccountId) };
            invoice.Lines.Add(new DocumentLine { Id = "twice", Name = "December again", Quantity = 1, UnitPrice = 300m });
            await invoices.CreateAsync(invoice, TestContext.Current.CancellationToken);
            stale.Charges.Add(new AgreementBillingCharge { Key = "line:support|Month|Advance|2026-12-01", Amount = 300m, InvoiceId = invoice.ItemId });
            await slow.UpdateAsync(stale, TestContext.Current.CancellationToken);
            var session = services.GetRequiredService<ISession>();

            // Assert
            await Assert.ThrowsAsync<ConcurrencyException>(() => session.SaveChangesAsync(TestContext.Current.CancellationToken));
            await session.CancelAsync();

            return true;
        });

        Assert.Equal(2, (await kit.InvoicesAsync()).Count);
        Assert.Equal(2, (await kit.FindAsync(agreement.ItemId)).Charges.Count);
    }

    // The process stops between writing the invoice and issuing it: the next run issues that one.
    [Fact]
    public async Task ADraftLeftBehind_IsIssuedByTheNextRun_NotMadeAgain()
    {
        // Arrange
        await using var kit = await CreateAsync();
        kit.Harness.FailNextTransaction = true;

        // Act
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()], tell: false);

        try
        {
            await kit.RunAsync(services => services.GetRequiredService<IAgreementBillingService>().StartAsync(agreement.ItemId));
        }
        catch (InvalidOperationException)
        {
            // The store breaks off as a crash would.
        }

        var left = Assert.Single(await kit.InvoicesAsync());
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        var issued = Assert.Single(await kit.InvoicesAsync());
        Assert.Equal((InvoiceStatus.Draft, InvoiceStatus.Open, left.ItemId), (left.Status, issued.Status, issued.ItemId));
    }

    [Fact]
    public async Task ThePlanRunByInvoicing_AndTheHourlyRun_BillTheMonthOnce()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var plan = await kit.PlanOfAsync(agreement.ItemId);
        kit.Now = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);

        // Act
        await kit.RunAsync(services => services.GetRequiredService<IRecurringPlanService>().RunAsync(plan.ItemId, kit.Today));
        await kit.SyncAsync(agreement.ItemId);
        await kit.RunAsync(services => services.GetRequiredService<IRecurringPlanService>().RunAsync(plan.ItemId, kit.Today));

        // Assert
        Assert.Equal(2, (await kit.InvoicesAsync()).Count);
        Assert.Equal(new DateOnly(2027, 1, 1), (await kit.PlanOfAsync(agreement.ItemId)).NextRunDate);
    }

    [Fact]
    public async Task EachFrequencyAndTiming_HasAPlanOfItsOwn()
    {
        // Arrange
        await using var kit = await CreateAsync();

        // Act
        var agreement = await kit.CreateAgreementAsync(item => item.Additions =
        [
            Line("a"),
            Line("b", 20m, 3),
            Line("c", frequency: AdditionFrequency.Quarter),
            Line("d", frequency: AdditionFrequency.Year),
            Line("e", timing: AdditionTiming.Arrears),
        ]);
        var record = await kit.FindAsync(agreement.ItemId);
        var next = new Dictionary<string, DateOnly?>();

        foreach (var (key, planId) in record.Plans)
        {
            next[key] = (await kit.FindPlanAsync(planId)).NextRunDate;
        }

        // Assert
        Assert.Equal(new DateOnly(2026, 12, 1), next["Month:Advance"]);
        Assert.Equal(new DateOnly(2027, 1, 1), next["Quarter:Advance"]);
        Assert.Equal(new DateOnly(2027, 1, 1), next["Year:Advance"]);
        Assert.Equal(new DateOnly(2026, 11, 30), next["Month:Arrears"]);
        Assert.Equal(2, (await kit.FindPlanAsync(record.Plans["Month:Advance"])).Lines.Count);
    }

    [Fact]
    public async Task AStartInsideAMonth_IsBilledByTheDay()
    {
        // Arrange
        await using var kit = await CreateAsync();

        // Act (the 11th to the 30th, 20 of 30 days of 100)
        await kit.CreateAgreementAsync(item =>
        {
            item.StartDate = new DateOnly(2026, 11, 11);
            item.Additions = [Line(price: 100m)];
        });

        // Assert
        var line = Assert.Single(Assert.Single(await kit.InvoicesAsync()).Lines);
        Assert.Equal((66.67m, new DateOnly(2026, 11, 11), "20 of 30 days"), (line.Net, line.ServiceStart, line.Description));
    }

    [Fact]
    public async Task MoreFromTheMiddleOfAMonth_IsBilledForItsDays_OnceEffective()
    {
        // Arrange (10 seats at 30, two more from the 16th, half of the month)
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line(price: 30m, quantity: 10)]);

        // Act
        await kit.AmendAsync(agreement.ItemId, item => item.Additions[0].Quantity = 12, new DateOnly(2026, 11, 16));
        var before = await kit.InvoicesAsync();
        kit.Now = new DateTime(2026, 11, 16, 9, 0, 0, DateTimeKind.Utc);
        await kit.SyncAsync(agreement.ItemId);
        await kit.SyncAsync(agreement.ItemId);
        var after = await kit.InvoicesAsync();

        // Assert
        Assert.Single(before);
        Assert.Equal([300m, 30m], after.Select(invoice => invoice.Totals.Total));
        Assert.Equal(360m, (await kit.PlanOfAsync(agreement.ItemId)).Totals.Total);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CanceledInsideAPaidMonth_TheDaysLeftAreCreditedOnADraft_OrNotAtAll(bool credits)
    {
        // Arrange
        await using var kit = await CreateAsync(new AgreementBillingSettings { CreditUnusedDays = credits });
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line(), Line("license", 90m, proRata: AdditionProRata.None)]);

        // Act (canceled on the 13th: 17 of 30 days are left; the license is sold by the month)
        await kit.ApplyAsync(agreement.ItemId, AgreementAction.Cancel);
        await kit.SyncAsync(agreement.ItemId);
        kit.Now = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
        await kit.SyncDueAsync();

        // Assert
        var invoice = Assert.Single(await kit.InvoicesAsync());
        var notes = await kit.CreditNotesAsync(invoice.ItemId);
        Assert.Equal(credits ? [170m] : [], notes.Select(note => note.Totals.Total));
        Assert.All(notes, note => Assert.Equal(CreditNoteStatus.Draft, note.Status));
        Assert.Equal(RecurringPlanStatus.Canceled, (await kit.PlanOfAsync(agreement.ItemId)).Status);
        Assert.Equal(220m, (await kit.FindAsync(agreement.ItemId)).Charges.Sum(charge => charge.Amount));
    }

    [Fact]
    public async Task Suspended_NothingIsBilled_AndResumedTheDaysOffAreNot()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);

        // Act (off from 21 November to 10 December)
        kit.Now = new DateTime(2026, 11, 21, 9, 0, 0, DateTimeKind.Utc);
        await kit.ApplyAsync(agreement.ItemId, AgreementAction.Suspend);
        var paused = await kit.PlanOfAsync(agreement.ItemId);
        kit.Now = new DateTime(2026, 12, 5, 9, 0, 0, DateTimeKind.Utc);
        await kit.SyncDueAsync();
        var whileOff = await kit.InvoicesAsync();
        kit.Now = new DateTime(2026, 12, 11, 9, 0, 0, DateTimeKind.Utc);
        await kit.ApplyAsync(agreement.ItemId, AgreementAction.Resume);
        var resumed = await kit.PlanOfAsync(agreement.ItemId);

        // Assert (10 of 30 days credited; 21 of 31 days billed)
        var invoices = await kit.InvoicesAsync();
        Assert.Equal(RecurringPlanStatus.Paused, paused.Status);
        Assert.Single(whileOff);
        Assert.Equal([300m, 203.23m], invoices.Select(invoice => invoice.Totals.Total));
        Assert.Equal([100m], (await kit.CreditNotesAsync(invoices[0].ItemId)).Select(note => note.Totals.Total));
        Assert.Equal((RecurringPlanStatus.Active, new DateOnly(2027, 1, 1)), (resumed.Status, resumed.NextRunDate));
    }

    [Theory]
    [InlineData(AdditionProRata.Daily)]
    [InlineData(AdditionProRata.None)]
    public async Task RenewedInsideAMonth_TheMonthIsBilledOnce_BetweenTheTwo(AdditionProRata proRata)
    {
        // Arrange (ends on the 20th and renews; both were told late, on the 21st)
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.EndDate = new DateOnly(2026, 11, 20);
            item.Additions = [Line(proRata: proRata)];
        });

        // Act
        kit.Now = new DateTime(2026, 11, 21, 9, 0, 0, DateTimeKind.Utc);
        var renewed = await kit.RunAsync(services => services.GetRequiredService<IAgreementRenewalService>().RenewAsync(agreement.ItemId));
        await kit.SyncAsync(agreement.ItemId);
        await kit.SyncAsync(renewed.Created.ItemId);

        // Assert
        var charges = (await kit.FindAsync(agreement.ItemId)).Charges.Concat((await kit.FindAsync(renewed.Created.ItemId)).Charges).ToList();
        Assert.True(renewed.Succeeded, string.Join(" ", renewed.Errors));
        Assert.Equal(300m, charges.Sum(charge => charge.Amount));
        Assert.Equal(300m, (await kit.InvoicesAsync()).Sum(invoice => invoice.Totals.Total));
        Assert.Equal(RecurringPlanStatus.Active, (await kit.PlanOfAsync(renewed.Created.ItemId)).Status);
    }

    [Fact]
    public async Task ARenewal_IsCollectedAsItsAgreementWas()
    {
        // Arrange (the settings change before it renews)
        await using var kit = await CreateAsync(new AgreementBillingSettings { DefaultCollectionMode = AgreementCollectionMode.AutoPay });
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.EndDate = new DateOnly(2026, 11, 30);
            item.Additions = [Line()];
        });
        await kit.SetAsync(new AgreementBillingSettings());

        // Act
        kit.Now = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
        var renewed = await kit.RunAsync(services => services.GetRequiredService<IAgreementRenewalService>().RenewAsync(agreement.ItemId));

        // Assert
        Assert.Equal(AgreementCollectionMode.AutoPay, (await kit.FindAsync(renewed.Created.ItemId)).CollectionMode);
        Assert.Equal(2, kit.Harness.ChargedCards.Count);
    }

    [Fact]
    public async Task AnAgreementFromBeforeBilling_IsBilledFromTheDayItIsFound()
    {
        // Arrange (it ran since January, and nobody told of it)
        await using var kit = await CreateAsync(new AgreementBillingSettings { DefaultCollectionMode = AgreementCollectionMode.AutoPay });
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.StartDate = new DateOnly(2026, 1, 1);
            item.Additions = [Line(), Line("arrears", 60m, timing: AdditionTiming.Arrears)];
        }, tell: false);

        // Act
        await kit.SyncDueAsync();
        var tooSoon = await kit.FindAsync(agreement.ItemId);
        kit.Now = Start.AddHours(2);
        await kit.SyncDueAsync();
        var record = await kit.FindAsync(agreement.ItemId);
        var none = await kit.InvoicesAsync();
        kit.Now = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
        await kit.SyncDueAsync();

        // Assert (never charged without being asked; November's arrears were due after billing started)
        Assert.Null(tooSoon);
        Assert.Equal((new DateOnly(2026, 11, 13), AgreementCollectionMode.Manual), (record.BillFrom, record.CollectionMode));
        Assert.Empty(none);
        Assert.Equal(360m, (await kit.InvoicesAsync()).Sum(invoice => invoice.Totals.Total));
        Assert.Empty(kit.Harness.ChargedCards);
    }

    [Fact]
    public async Task AWhileWithBillingOff_IsCaughtUpOnce()
    {
        // Arrange (nothing runs from 13 November to 5 January, as with the feature off)
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);

        // Act
        kit.Now = new DateTime(2027, 1, 5, 9, 0, 0, DateTimeKind.Utc);
        await kit.SyncDueAsync();
        await kit.SyncDueAsync();

        // Assert
        var charges = (await kit.FindAsync(agreement.ItemId)).Charges;
        Assert.Equal(["2026-11-01", "2026-12-01", "2027-01-01"], charges.Select(charge => charge.Key.Split('|')[^1]).Order());
        Assert.Equal(900m, (await kit.InvoicesAsync()).Sum(invoice => invoice.Totals.Total));
    }

    [Fact]
    public async Task AMilestone_IsBilledOnce_OnItsDay_AndMarked()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.Kind = AgreementKinds.FixedPrice;
            item.Milestones = [new AgreementMilestone { Id = "design", Name = "Design", Amount = 1500m, DueDate = new DateOnly(2026, 11, 20) }];
        });

        // Act
        var early = await kit.InvoicesAsync();
        kit.Now = new DateTime(2026, 11, 20, 9, 0, 0, DateTimeKind.Utc);
        await kit.SyncDueAsync();
        await kit.TellAsync();
        await kit.SyncDueAsync();

        // Assert
        var invoice = Assert.Single(await kit.InvoicesAsync());
        var milestone = Assert.Single((await kit.FindAgreementAsync(agreement.ItemId)).Milestones);
        Assert.Empty(early);
        Assert.Equal((1500m, "Design"), (invoice.Totals.Total, invoice.Lines[0].Name));
        Assert.Equal((MilestoneStatus.Billed, invoice.ItemId), (milestone.Status, milestone.BillableItemId));
    }

    [Fact]
    public async Task ATopUp_IsBilledOnceForItsPurchase()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => item.Entitlements = [Hours()]);

        // Act
        var bought = await kit.RunAsync(services => services.GetRequiredService<IAgreementTopUpService>().TopUpAsync(agreement.ItemId, "h", "request-1"));
        await kit.RunAsync(async services =>
        {
            // The same purchase again, as when the first answer was lost.
            var stored = await services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreement.ItemId);
            var entitlement = Assert.Single(stored.Entitlements);

            return await Assert.Single(services.GetServices<IAgreementTopUpCharger>()).ChargeAsync(stored, entitlement, Assert.Single(entitlement.Purchases), 250m);
        });
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        Assert.True(bought.Succeeded, string.Join(" ", bought.Errors));
        Assert.Equal(250m, Assert.Single(await kit.InvoicesAsync()).Totals.Total);
    }

    [Fact]
    public async Task ATopUp_ThatCantBeCharged_AddsNothing_AndIsFollowedUp()
    {
        // Arrange
        await using var kit = await CreateAsync(new AgreementBillingSettings { DefaultCollectionMode = AgreementCollectionMode.AutoPay });
        var agreement = await kit.CreateAgreementAsync(item => item.Entitlements = [Hours()]);

        // Act
        var refused = await kit.RunAsync(services => services.GetRequiredService<IAgreementTopUpService>().TopUpAsync(agreement.ItemId, "h", "request-1"));

        // Assert
        Assert.False(refused.Succeeded);
        Assert.Empty(Assert.Single((await kit.FindAgreementAsync(agreement.ItemId)).Entitlements).Purchases ?? []);
        Assert.Empty(await kit.InvoicesAsync());
        Assert.Equal((250m, agreement.ItemId), (Assert.Single(kit.Issues).Amount, kit.Issues[0].ReferenceId));
    }

    [Fact]
    public async Task NoPaymentMethod_IsToldOnce_AndOnceThereIsOneTheOpenInvoiceIsCharged()
    {
        // Arrange
        await using var kit = await CreateAsync(new AgreementBillingSettings { DefaultCollectionMode = AgreementCollectionMode.AutoPay });

        // Act
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        await kit.SyncDueAsync();
        var missing = await kit.FindAsync(agreement.ItemId);
        var unpaid = Assert.Single(await kit.InvoicesAsync());
        kit.SetCard(true);
        await kit.SyncDueAsync();
        await kit.SyncDueAsync();

        // Assert
        Assert.NotNull(missing.PaymentSetupMissingSinceUtc);
        Assert.Equal((InvoiceStatus.Open, InvoiceSettlement.Unpaid), (unpaid.Status, unpaid.Settlement));
        Assert.Equal(["Missing", "Completed"], kit.Told);
        Assert.Null((await kit.FindAsync(agreement.ItemId)).PaymentSetupMissingSinceUtc);
        Assert.Equal(InvoiceSettlement.Paid, Assert.Single(await kit.InvoicesAsync()).Settlement);
        Assert.Equal(["card-1"], kit.Harness.ChargedCards);
    }

    [Fact]
    public async Task AnOverdueInvoice_IsToldOnce_AndAgainWhenItIsPaid()
    {
        // Arrange (due on issue)
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);

        // Act
        kit.Now = Start.AddDays(1);
        await kit.SyncDueAsync();
        await kit.SyncDueAsync();
        var overdue = await kit.FindAsync(agreement.ItemId);
        var invoice = Assert.Single(await kit.InvoicesAsync());
        await kit.Harness.OnLedgerAsync(ledger => ledger.RecordOfflinePaymentAsync(invoice.TransactionId, 300m, "check", null, TestContext.Current.CancellationToken));
        await kit.SyncDueAsync();

        // Assert
        Assert.NotNull(overdue.OverdueSinceUtc);
        Assert.Equal(["Overdue", "Current"], kit.Told);
        Assert.True(Assert.Single((await kit.FindAsync(agreement.ItemId)).Invoices).IsClosed);
    }

    [Fact]
    public async Task AQuantityThatCantBeRead_WaitsAndSaysSo_AndStaysOnceBilled()
    {
        // Arrange
        await using var kit = await CreateAsync();
        kit.Quantity = null;

        // Act
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [new AgreementAddition { Id = "devices", Description = "Devices", QuantitySource = "Test", UnitPrice = 10m, ProRata = AdditionProRata.None }]);
        var waiting = await kit.FindAsync(agreement.ItemId);
        var none = await kit.InvoicesAsync();
        kit.Quantity = 7;
        await kit.SyncDueAsync();
        kit.Quantity = 9;
        await kit.SyncDueAsync();

        // Assert
        Assert.NotNull(waiting.Problem);
        Assert.Empty(none);
        Assert.Null((await kit.FindAsync(agreement.ItemId)).Problem);
        Assert.Equal(70m, Assert.Single(await kit.InvoicesAsync()).Totals.Total);
    }

    [Fact]
    public async Task AnotherCurrency_AfterItWasBilled_StopsTheBilling()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);

        // Act
        await kit.ChangeAsync(agreement.ItemId, item => item.Currency = "EUR");
        kit.Now = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
        await kit.SyncDueAsync();

        // Assert
        Assert.Single(await kit.InvoicesAsync());
        Assert.NotNull((await kit.FindAsync(agreement.ItemId)).Problem);
    }

    [Fact]
    public async Task ADiscountAlone_MakesNoInvoice_AndComesOffTheNextOne()
    {
        // Arrange
        await using var kit = await CreateAsync();

        // Act
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line("discount", -50m)]);
        var none = await kit.InvoicesAsync();
        await kit.AmendAsync(agreement.ItemId, item => item.Additions.Add(Line()), new DateOnly(2026, 11, 1));
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        Assert.Empty(none);
        Assert.Equal(250m, Assert.Single(await kit.InvoicesAsync()).Totals.Total);
    }

    [Fact]
    public async Task ADraftAgreement_IsNotBilled_AndStartsWhenItIsActivated()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.Status = AgreementStatus.Draft;
            item.Additions = [Line()];
        });

        // Act
        var refused = await kit.RunAsync(services => services.GetRequiredService<IAgreementBillingService>().StartAsync(agreement.ItemId));
        var none = await kit.InvoicesAsync();
        await kit.ApplyAsync(agreement.ItemId, AgreementAction.Activate);

        // Assert
        Assert.False(refused.Succeeded);
        Assert.Empty(none);
        Assert.Single(await kit.InvoicesAsync());
    }

    [Fact]
    public async Task ExpiredWithEverythingPaid_ItIsSettled_AfterItsLastOverage()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.EndDate = new DateOnly(2026, 11, 30);
            item.Additions = [Line()];
        });

        // Act
        kit.Now = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
        await kit.ChangeAsync(agreement.ItemId, item =>
        {
            item.Status = AgreementStatus.Expired;
            item.PeriodsSettled = true;
            item.ClosedPeriods = [Closed(agreement.ItemId, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), 30)];
        });
        await kit.SyncAsync(agreement.ItemId);
        var open = await kit.FindAsync(agreement.ItemId);
        var invoices = await kit.InvoicesAsync();

        foreach (var invoice in invoices)
        {
            await kit.Harness.OnLedgerAsync(ledger => ledger.RecordOfflinePaymentAsync(invoice.TransactionId, invoice.Totals.Total, "check", null, TestContext.Current.CancellationToken));
        }

        await kit.SyncDueAsync();

        // Assert
        Assert.Equal([300m, 60m], invoices.Select(invoice => invoice.Totals.Total));
        Assert.False(open.IsSettled);
        Assert.True((await kit.FindAsync(agreement.ItemId)).IsSettled);
        Assert.Equal(0, await kit.SyncDueAsync());

        // Work of November that turns up later is a record of its own, and so a line of its own.
        var late = Closed(agreement.ItemId, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), 15);
        late.Id += ":late";
        await kit.ChangeAsync(agreement.ItemId, item => item.ClosedPeriods.Add(late));
        await kit.SyncAsync(agreement.ItemId);
        await kit.SyncAsync(agreement.ItemId);
        Assert.Equal([300m, 60m, 30m], (await kit.FindAsync(agreement.ItemId)).Charges.Select(charge => charge.Amount));
        Assert.Equal(390m, (await kit.InvoicesAsync()).Sum(invoice => invoice.Totals.Total));
        Assert.False((await kit.FindAsync(agreement.ItemId)).IsSettled);
    }

    // The first close catches up every open period, each told on its own.
    [Fact]
    public async Task SeveralMonthsClosedAtOnce_AreEachBilledOnce()
    {
        // Arrange (10 hours a month at 120 beyond them; 11 in November, 12 in December)
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => item.Entitlements = [MonthlyHours("h", 120m)]);
        kit.Usage.Add((agreement.ItemId, new DateTime(2026, 11, 16, 9, 0, 0, DateTimeKind.Utc), 660));
        kit.Usage.Add((agreement.ItemId, new DateTime(2026, 12, 14, 9, 0, 0, DateTimeKind.Utc), 720));

        // Act
        kit.Now = new DateTime(2027, 1, 10, 9, 0, 0, DateTimeKind.Utc);
        await kit.RunLifecycleAsync();
        await kit.TellAsync();
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        var charges = (await kit.FindAsync(agreement.ItemId)).Charges;
        Assert.Equal([120m, 240m], charges.OrderBy(charge => charge.ServiceStart).Select(charge => charge.Amount));
        Assert.Equal(360m, (await kit.InvoicesAsync()).Sum(invoice => invoice.Totals.Total));
    }

    // Hours taken off the agreement close their month at the change.
    [Fact]
    public async Task HoursRemovedInsideAMonth_AreBilledOnce_ForWhatWasUsedUntilThen()
    {
        // Arrange (12 hours used by the 13th, of 10 at 120 beyond them)
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => item.Entitlements = [MonthlyHours("h", 120m)]);
        kit.Usage.Add((agreement.ItemId, new DateTime(2026, 11, 10, 9, 0, 0, DateTimeKind.Utc), 720));

        // Act
        await kit.AmendAsync(agreement.ItemId, item => item.Entitlements = []);
        await kit.TellAsync();
        var early = await kit.InvoicesAsync();
        kit.Now = new DateTime(2027, 1, 10, 9, 0, 0, DateTimeKind.Utc);
        await kit.RunLifecycleAsync();
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        var line = Assert.Single(Assert.Single(early).Lines);
        Assert.Equal((240m, 120m, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 13)), (line.Net, line.UnitPrice, line.ServiceStart, line.ServiceEnd));
        Assert.Single(await kit.InvoicesAsync());
    }

    // Monthly hours that replace others take over the month: what was used of it is billed with them, once.
    [Fact]
    public async Task HoursReplacedInsideAMonth_AreBilledOnce_WithTheNewOnes()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => item.Entitlements = [MonthlyHours("h", 120m)]);
        kit.Usage.Add((agreement.ItemId, new DateTime(2026, 11, 10, 9, 0, 0, DateTimeKind.Utc), 720));

        // Act
        await kit.AmendAsync(agreement.ItemId, item => item.Entitlements = [MonthlyHours("new", 200m)]);
        await kit.TellAsync();
        kit.Now = new DateTime(2027, 1, 10, 9, 0, 0, DateTimeKind.Utc);
        await kit.RunLifecycleAsync();
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        Assert.Equal(400m, Assert.Single((await kit.FindAsync(agreement.ItemId)).Charges).Amount);
        Assert.Equal(400m, Assert.Single(await kit.InvoicesAsync()).Totals.Total);
    }

    // Another time zone later moves neither the days nor the amount of a period that closed.
    [Fact]
    public async Task ATimeZoneChangedLater_LeavesAClosedPeriodAsItWasBilled()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.TimeZoneId = "UTC";
            item.Entitlements = [MonthlyHours("h", 120m)];
        });
        kit.Usage.Add((agreement.ItemId, new DateTime(2026, 11, 30, 23, 30, 0, DateTimeKind.Utc), 660));

        // Act (23:30 on 30 November is 1 December in Tokyo)
        kit.Now = new DateTime(2026, 12, 10, 9, 0, 0, DateTimeKind.Utc);
        await kit.RunLifecycleAsync();
        await kit.AmendAsync(agreement.ItemId, item => item.TimeZoneId = "Asia/Tokyo");
        await kit.TellAsync();
        kit.Now = new DateTime(2027, 1, 10, 9, 0, 0, DateTimeKind.Utc);
        await kit.RunLifecycleAsync();
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        var line = Assert.Single(Assert.Single(await kit.InvoicesAsync()).Lines);
        Assert.Equal((120m, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)), (line.Net, line.ServiceStart, line.ServiceEnd));
    }

    [Theory]
    [InlineData(AdditionProRata.Daily)]
    [InlineData(AdditionProRata.None)]
    public async Task AnExpiredAgreementGivenALaterEnd_GoesOn_AndBillsNoDayTwice(AdditionProRata proRata)
    {
        // Arrange (ends on the 20th, whose days were billed; a line billed whole was billed for the month)
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.EndDate = new DateOnly(2026, 11, 20);
            item.Additions = [Line(proRata: proRata)];
        });
        kit.Now = new DateTime(2026, 11, 21, 9, 0, 0, DateTimeKind.Utc);
        await kit.RunLifecycleAsync();
        await kit.TellAsync();
        var expired = (await kit.FindAgreementAsync(agreement.ItemId)).Status;
        var before = (await kit.InvoicesAsync()).Sum(invoice => invoice.Totals.Total);

        // Act
        await kit.AmendAsync(agreement.ItemId, item => item.EndDate = new DateOnly(2027, 6, 30));
        await kit.TellAsync();
        await kit.SyncAsync(agreement.ItemId);
        var november = (await kit.InvoicesAsync()).Sum(invoice => invoice.Totals.Total);
        kit.Now = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
        await kit.SyncDueAsync();
        await kit.SyncDueAsync();

        // Assert
        Assert.Equal(AgreementStatus.Expired, expired);
        Assert.Equal(AgreementStatus.Active, (await kit.FindAgreementAsync(agreement.ItemId)).Status);
        Assert.Equal((proRata == AdditionProRata.Daily ? 200m : 300m, 300m), (before, november));
        Assert.Equal(600m, (await kit.InvoicesAsync()).Sum(invoice => invoice.Totals.Total));
        Assert.Equal((RecurringPlanStatus.Active, new DateOnly(2027, 1, 1)), ((await kit.PlanOfAsync(agreement.ItemId)).Status, (await kit.PlanOfAsync(agreement.ItemId)).NextRunDate));
    }

    [Fact]
    public async Task CanceledWithARenewalThatHasntStarted_NeitherIsBilledAnyMore()
    {
        // Arrange (to 30 November, renewed on the 13th)
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.EndDate = new DateOnly(2026, 11, 30);
            item.Additions = [Line()];
        });
        var renewed = await kit.RunAsync(services => services.GetRequiredService<IAgreementRenewalService>().RenewAsync(agreement.ItemId));
        Assert.True(renewed.Succeeded, string.Join(" ", renewed.Errors));
        await kit.TellAsync();

        // Act (17 of 30 days are left)
        await kit.ApplyAsync(agreement.ItemId, AgreementAction.Cancel);
        await kit.TellAsync();
        kit.Now = new DateTime(2026, 12, 5, 9, 0, 0, DateTimeKind.Utc);
        await kit.SyncDueAsync();
        await kit.SyncAsync(renewed.Created.ItemId);

        // Assert
        var invoice = Assert.Single(await kit.InvoicesAsync());
        Assert.Equal(AgreementStatus.Canceled, (await kit.FindAgreementAsync(renewed.Created.ItemId)).Status);
        Assert.Equal((300m, 170m), (invoice.Totals.Total, Assert.Single(await kit.CreditNotesAsync(invoice.ItemId)).Totals.Total));
        Assert.Empty((await kit.FindAsync(renewed.Created.ItemId))?.Charges ?? []);
    }

    // A form posted twice buys once, and so is billed once.
    [Fact]
    public async Task ATopUpRequestedAgain_IsBilledOnce_AndAnotherRequestOnItsOwn()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => item.Entitlements = [Hours()]);

        // Act
        foreach (var requestId in new[] { "request-1", "request-1", "request-2" })
        {
            var bought = await kit.RunAsync(services => services.GetRequiredService<IAgreementTopUpService>().TopUpAsync(agreement.ItemId, "h", requestId));
            Assert.True(bought.Succeeded, string.Join(" ", bought.Errors));
        }

        await kit.SyncAsync(agreement.ItemId);

        // Assert
        Assert.Equal(["topup:request-1", "topup:request-2"], (await kit.FindAsync(agreement.ItemId)).Charges.Select(charge => charge.Key).Order());
        Assert.Equal(500m, (await kit.InvoicesAsync()).Sum(invoice => invoice.Totals.Total));
    }

    // The activation is told first, with the settings' choice; whoever made the agreement then says what was agreed.
    [Theory]
    [InlineData(null, AgreementCollectionMode.AutoPay)]
    [InlineData(AgreementCollectionMode.Manual, AgreementCollectionMode.Manual)]
    public async Task StartedAfterItsActivation_WhatWasAgreedCounts_UnlessTheAgreementSaysOtherwise(AgreementCollectionMode? own, AgreementCollectionMode expected)
    {
        // Arrange
        await using var kit = await CreateAsync();
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.Additions = [Line()];
            item.Put(new AgreementBillingTerms { CollectionMode = own });
        });

        // Act
        var started = await kit.RunAsync(services => services.GetRequiredService<IAgreementBillingService>().StartAsync(agreement.ItemId, new AgreementBillingStart { CollectionMode = AgreementCollectionMode.AutoPay }));
        kit.Now = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
        await kit.SyncDueAsync();

        // Assert
        Assert.True(started.Succeeded, string.Join(" ", started.Errors));
        Assert.Equal(expected, (await kit.FindAsync(agreement.ItemId)).CollectionMode);
        Assert.Equal(2, (await kit.InvoicesAsync()).Count);
        Assert.Equal(expected == AgreementCollectionMode.AutoPay, (await kit.InvoicesAsync())[^1].AutoCharge);
    }

    private static AgreementEntitlement MonthlyHours(string id, decimal rate)
        => new() { Id = id, Name = "Support hours", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month, OverageRate = rate };

    private static AgreementEntitlement Hours()
        => new()
        {
            Id = "h",
            Name = "Support hours",
            Kind = EntitlementKind.Hours,
            Amount = 600,
            Period = EntitlementPeriod.Month,
            TopUp = new EntitlementTopUp { ThresholdPercent = 90, Amount = 120, ValidMonths = 2, Price = 250m },
        };
}
