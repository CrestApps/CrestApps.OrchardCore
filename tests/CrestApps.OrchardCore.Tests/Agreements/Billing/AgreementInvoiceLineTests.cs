using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Billing;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using static CrestApps.OrchardCore.Tests.Agreements.Billing.AgreementBillingKit;

namespace CrestApps.OrchardCore.Tests.Agreements.Billing;

/// <summary>
/// The lines an agreement is billed with: taxed as the product they sell, and never billed a second time as time worked.
/// </summary>
public sealed class AgreementInvoiceLineTests
{
    [Fact]
    public async Task ALineThatSellsAProduct_IsTaxedAsIt_OnTheInvoiceAndItsPlan()
    {
        // Arrange (one product has a tax category, the other isn't taxed; it is no longer published)
        var content = new Mock<IContentManager>();
        content.Setup(manager => manager.GetAsync("software", It.IsAny<VersionOptions>())).ReturnsAsync(ProductOf(new TaxationPart { TaxCategoryCode = "software" }));
        content.Setup(manager => manager.GetAsync("training", VersionOptions.Latest)).ReturnsAsync(ProductOf(new TaxationPart { Taxable = false }));
        await using var kit = await CreateAsync(configure: services => services.AddSingleton(content.Object));

        // Act
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.Additions = [Line("a"), Line("b"), Line("c")];
            item.Additions[0].ProductId = "software";
            item.Additions[1].ProductId = "training";
        });
        var plan = await kit.PlanOfAsync(agreement.ItemId);
        kit.Now = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
        await kit.SyncAsync(agreement.ItemId);

        // Assert (made on its own, by its plan, and the plan itself)
        (string, string, TaxTreatment?)[] expected = [("a", "software", null), ("b", null, TaxTreatment.OutOfScope), ("c", null, null)];
        var invoices = await kit.InvoicesAsync();
        Assert.Equal(2, invoices.Count);
        Assert.All(invoices.Select(invoice => invoice.Lines).Append(plan.Lines), lines =>
            Assert.Equal(expected, lines.Select(line => (line.Name, line.TaxCategoryCode, line.TaxTreatment)).OrderBy(line => line.Name, StringComparer.Ordinal)));
    }

    [Fact]
    public async Task ATopUp_IsAService()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => item.Entitlements =
        [
            new AgreementEntitlement { Id = "h", Name = "Support hours", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month, TopUp = new EntitlementTopUp { ThresholdPercent = 90, Amount = 120, ValidMonths = 2, Price = 250m } },
        ]);

        // Act
        await kit.RunAsync(services => services.GetRequiredService<IAgreementTopUpService>().TopUpAsync(agreement.ItemId, "h", "request-1", cancellationToken: TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal((DocumentLineKind.Service, 250m), Assert.Single(Assert.Single(await kit.InvoicesAsync()).Lines) is { } line ? (line.Kind, line.Net) : default);
    }

    // An agreement pays for the time charged to its hours; what goes past them is billed when the period closes.
    [Fact]
    public async Task TimeAnAgreementCovers_IsNotOfferedToAnotherInvoice()
    {
        // Arrange (an hour on a ticket the agreement covers, one on an agreement without hours, and one on no agreement)
        var start = new DateTime(2026, 11, 10, 14, 0, 0, DateTimeKind.Utc);
        var entries = new List<TimeEntry>();
        var tracker = new Mock<ITimeTrackerService>();
        tracker.Setup(service => service.ListAsync(It.IsAny<TimeEntryQuery>(), It.IsAny<CancellationToken>())).ReturnsAsync(entries);
        tracker.Setup(service => service.SetBilledAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(new TimeTrackerResult());
        var stages = new Mock<ITimeStageManager>();
        stages.Setup(manager => manager.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        await using var kit = await CreateAsync(configure: services =>
        {
            services.AddSingleton(tracker.Object);
            services.AddSingleton(stages.Object);
            services.AddScoped<IBillableSource, TimeTrackerBillableSource>();
        });
        var covers = await kit.CreateAgreementAsync(item => item.Entitlements = [new AgreementEntitlement { Id = "h", Name = "Support hours", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month }]);
        var fixedPrice = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        entries.AddRange(
        [
            EntryOf("ticket", new RecordRef(AgreementsConstants.RecordKind, covers.ItemId)),
            EntryOf("project", new RecordRef(AgreementsConstants.RecordKind, fixedPrice.ItemId)),
            EntryOf("other", default),
        ]);
        var query = new BillableQuery { UserId = "user-9", HourlyRate = 120m, Currency = "USD" };
        var draft = await kit.Harness.CreateDraftAsync();

        // Act
        var offered = await kit.RunAsync(services => services.GetRequiredService<IBillingService>().ListUnbilledAsync(TimeTrackerBillableSource.SourceType, query, TestContext.Current.CancellationToken));
        await kit.RunAsync(services => services.GetRequiredService<IBillingService>().AddToInvoiceAsync(draft.ItemId, TimeTrackerBillableSource.SourceType, ["ticket"], query, TestContext.Current.CancellationToken));

        // Assert (nor added when it is asked for by its id)
        Assert.Equal(["other", "project"], offered.Select(candidate => candidate.Id).Order(StringComparer.Ordinal));
        Assert.Single((await kit.Harness.FindInvoiceAsync(draft.ItemId)).Lines);
        tracker.Verify(service => service.SetBilledAsync("ticket", It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);

        TimeEntry EntryOf(string id, RecordRef chargedTo)
            => new() { ItemId = id, UserId = "user-9", UserName = "Pat", Source = TimeTrackerConstants.Sources.Ticket, ChargedTo = chargedTo, StartUtc = start, EndUtc = start.AddHours(1) };
    }

    // Only time the agreement counts is its own: what is outside of its term, or on one that never began, is billed elsewhere.
    [Theory]
    [InlineData("during", true)]
    [InlineData("before", false)]
    [InlineData("draft", false)]
    [InlineData("sent for signature", false)]
    [InlineData("ended", false)]
    [InlineData("last evening", true)]
    [InlineData("before the hours start", false)]
    [InlineData("canceled", false)]
    [InlineData("before it was canceled", true)]
    [InlineData("suspended", true)]
    [InlineData("renewed", true)]
    [InlineData("renewed without hours", false)]
    public async Task TimeIsCovered_OnlyWhileTheAgreementCountsIt(string when, bool expected)
    {
        // Arrange (the work starts on 10 November at 02:00 UTC, which is the 9th in New York)
        await using var kit = await CreateAsync();
        var start = new DateTime(2026, 11, 10, 2, 0, 0, DateTimeKind.Utc);
        AgreementEntitlement[] hours = [new() { Id = "h", Name = "Support hours", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month }];
        var agreement = await kit.CreateAgreementAsync(item => item.Entitlements = [.. hours], tell: false);
        var renewal = await kit.CreateAgreementAsync(
            item =>
            {
                item.StartDate = new DateOnly(2026, 11, 6);
                item.Entitlements = when == "renewed" ? [.. hours] : [];
            },
            tell: false);
        await kit.ChangeAsync(agreement.ItemId, item =>
        {
            switch (when)
            {
                case "before":
                    item.StartDate = new DateOnly(2026, 11, 11);
                    break;
                case "draft":
                    item.Status = AgreementStatus.Draft;
                    break;
                case "sent for signature":
                    item.Status = AgreementStatus.PendingSignature;
                    break;
                case "ended":
                    item.EndDate = new DateOnly(2026, 11, 9);
                    break;
                case "last evening":
                    item.TimeZoneId = "America/New_York";
                    item.EndDate = new DateOnly(2026, 11, 9);
                    break;
                case "before the hours start":
                    item.Entitlements[0].From = new DateOnly(2026, 11, 12);
                    break;
                case "canceled":
                    item.Status = AgreementStatus.Canceled;
                    item.CanceledUtc = start.AddDays(-2);
                    break;
                case "before it was canceled":
                    item.Status = AgreementStatus.Canceled;
                    item.CanceledUtc = start.AddDays(2);
                    break;
                case "suspended":
                    item.Status = AgreementStatus.Paused;
                    item.Suspensions = [new AgreementSuspension { FromUtc = start.AddDays(-3) }];
                    break;
                case "renewed" or "renewed without hours":
                    item.Status = AgreementStatus.Renewed;
                    item.EndDate = new DateOnly(2026, 11, 5);
                    item.RenewedById = renewal.ItemId;
                    break;
            }
        });

        // Act
        var covered = await IsCoveredAsync(kit, agreement.ItemId, start);

        // Assert
        Assert.Equal(expected, covered);
    }

    // Who works after the end while the renewal waits for a signature: once it is active it counts that time, so nobody bills
    // it meanwhile. A renewal that comes to nothing, or has no hours, lets it go.
    [Theory]
    [InlineData(AgreementStatus.PendingSignature, true, true)]
    [InlineData(AgreementStatus.Draft, true, true)]
    [InlineData(AgreementStatus.PendingSignature, false, false)]
    [InlineData(AgreementStatus.Canceled, true, false)]
    public async Task TimeForARenewalThatIsntActiveYet_IsHeld(AgreementStatus status, bool hasHours, bool expected)
    {
        // Arrange (the first agreement ended on 5 November; the work is of the 10th)
        await using var kit = await CreateAsync();
        var start = new DateTime(2026, 11, 10, 14, 0, 0, DateTimeKind.Utc);
        AgreementEntitlement[] hours = [new() { Id = "h", Name = "Support hours", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month }];
        var agreement = await kit.CreateAgreementAsync(
            item =>
            {
                item.EndDate = new DateOnly(2026, 11, 5);
                item.Entitlements = [.. hours];
            },
            tell: false);
        var renewal = await kit.CreateAgreementAsync(
            item =>
            {
                item.StartDate = new DateOnly(2026, 11, 6);
                item.Status = status;
                item.CanceledUtc = status == AgreementStatus.Canceled ? new DateTime(2026, 11, 5, 9, 0, 0, DateTimeKind.Utc) : null;
                item.ParentAgreementId = agreement.ItemId;
                item.Entitlements = hasHours ? [.. hours] : [];
            },
            tell: false);
        await kit.ChangeAsync(agreement.ItemId, item =>
        {
            item.Status = AgreementStatus.Renewed;
            item.RenewedById = renewal.ItemId;
        });

        // Act (charged to the one that ended, and to the renewal)
        var covered = new[] { await IsCoveredAsync(kit, agreement.ItemId, start), await IsCoveredAsync(kit, renewal.ItemId, start) };

        // Assert
        Assert.Equal([expected, expected], covered);
    }

    // An agreement that ended counts what is logged for it for 90 days; what comes later is on no invoice of it, so a person
    // can bill it. While a renewal goes on with the hours, that one counts it for a year.
    [Theory]
    [InlineData(90, false, true)]
    [InlineData(91, false, false)]
    [InlineData(91, true, true)]
    [InlineData(366, true, true)]
    [InlineData(410, true, false)]
    public async Task TimeLoggedLongAfterTheEnd_IsCovered_OnlyWhileAnAgreementStillCountsIt(int daysAfterTheEnd, bool isRenewed, bool expected)
    {
        // Arrange (the agreement ends on 30 November 2026; the work is of the 20th)
        await using var kit = await CreateAsync();
        var start = new DateTime(2026, 11, 20, 14, 0, 0, DateTimeKind.Utc);
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.EndDate = new DateOnly(2026, 11, 30);
            item.Entitlements = [new() { Id = "h", Name = "Support hours", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month, OverageRate = 60m }];
        });

        if (isRenewed)
        {
            var renewed = await kit.RunAsync(services => services.GetRequiredService<IAgreementRenewalService>().RenewAsync(agreement.ItemId, cancellationToken: TestContext.Current.CancellationToken));
            await kit.ChangeAsync(renewed.Created.ItemId, item => item.EndDate = new DateOnly(2028, 12, 31));
        }

        for (var day = new DateOnly(2026, 12, 1); day <= new DateOnly(2026, 11, 30).AddDays(daysAfterTheEnd); day = day.AddDays(5))
        {
            kit.Now = day.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc);
            await kit.RunLifecycleAsync();
        }

        kit.Now = new DateOnly(2026, 11, 30).AddDays(daysAfterTheEnd).ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc);

        // Act (20 hours, logged now; what the agreements count of them)
        var covered = await IsCoveredAsync(kit, agreement.ItemId, start, kit.Now);
        kit.Usage.Add((agreement.ItemId, start, 1200));

        for (var month = 0; month < 3; month++)
        {
            await kit.RunLifecycleAsync();
            kit.Now = kit.Now.AddDays(20);
        }

        // Assert (what is covered is counted, and what isn't covered isn't)
        var ended = await kit.FindAgreementAsync(agreement.ItemId);
        var renewal = isRenewed ? await kit.FindAgreementAsync(ended.RenewedById) : null;
        var counted = (ended.LateAdjustments ?? []).Sum(adjustment => adjustment.Amount) + (renewal?.ClosedPeriods ?? []).SelectMany(period => period.LateUsage ?? []).Sum(late => late.Amount);
        Assert.Equal(expected, covered);
        Assert.Equal(expected ? 1200 : 0, counted);
    }

    // The same while an agreement goes on: a period that closed more than a year before the first open one counts no more.
    [Theory]
    [InlineData("2027-11-20", true)]
    [InlineData("2028-01-20", false)]
    public async Task TimeLoggedMoreThanAYearLate_IsNotCovered(string logged, bool expected)
    {
        // Arrange (monthly periods from November 2026)
        await using var kit = await CreateAsync();
        var start = new DateTime(2026, 11, 20, 14, 0, 0, DateTimeKind.Utc);
        var agreement = await kit.CreateAgreementAsync(item => item.Entitlements = [new() { Id = "h", Name = "Support hours", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month, OverageRate = 60m }]);
        var until = DateOnly.Parse(logged, System.Globalization.CultureInfo.InvariantCulture);

        for (var day = new DateOnly(2026, 12, 5); day <= until; day = day.AddMonths(1))
        {
            kit.Now = day.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc);
            await kit.RunLifecycleAsync();
        }

        kit.Now = until.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc);

        // Act
        var covered = await IsCoveredAsync(kit, agreement.ItemId, start, kit.Now);
        kit.Usage.Add((agreement.ItemId, start, 1200));
        kit.Now = kit.Now.AddDays(20);
        await kit.RunLifecycleAsync();

        // Assert
        Assert.Equal(expected, covered);
        Assert.Equal(expected ? 1200 : 0, (await kit.FindAgreementAsync(agreement.ItemId)).ClosedPeriods.SelectMany(period => period.LateUsage ?? []).Sum(late => late.Amount));
    }

    // What the agreement did count is never offered, however long after its period it is logged.
    [Theory]
    [InlineData(null, false)]
    [InlineData("entry", true)]
    [InlineData("other", false)]
    public async Task TimeAClosedPeriodCounted_StaysCovered(string counted, bool expected)
    {
        // Arrange
        await using var kit = await CreateAsync();
        var start = new DateTime(2026, 11, 20, 14, 0, 0, DateTimeKind.Utc);
        var agreement = await kit.CreateAgreementAsync(item => item.Entitlements = [new() { Id = "h", Name = "Support hours", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month }]);

        for (var day = new DateOnly(2026, 12, 5); day <= new DateOnly(2028, 1, 20); day = day.AddMonths(1))
        {
            kit.Now = day.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc);
            await kit.RunLifecycleAsync();
        }

        await kit.ChangeAsync(agreement.ItemId, item => item.ClosedPeriods.MinBy(period => period.Start).Counted = counted is null
            ? null
            : [new AgreementCountedUsage { Source = "Test", EntryId = counted, StartUtc = start, Amount = 60 }]);

        // Act
        var covered = await IsCoveredAsync(kit, agreement.ItemId, start, new DateTime(2028, 1, 20, 12, 0, 0, DateTimeKind.Utc));

        // Assert
        Assert.Equal(expected, covered);
    }

    private static Task<bool> IsCoveredAsync(AgreementBillingKit kit, string agreementId, DateTime startUtc, DateTime? loggedUtc = null)
        => kit.RunAsync(services => services.GetServices<IBillableCoverage>().Single().IsCoveredAsync(
            new BillableCandidate
            {
                Id = "entry",
                Kind = DocumentLineKind.Time,
                Date = DateOnly.FromDateTime(startUtc),
                StartUtc = startUtc,
                LoggedUtc = loggedUtc,
                ChargedTo = new RecordRef(AgreementsConstants.RecordKind, agreementId),
            },
            TestContext.Current.CancellationToken));

    private static ContentItem ProductOf(TaxationPart part)
    {
        var product = new ContentItem { ContentItemId = "product", ContentType = "Product" };
        product.Weld(part);

        return product;
    }
}
