using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Invoicing.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Recipes;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Security;
using static CrestApps.OrchardCore.Tests.Agreements.Billing.AgreementBillingKit;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Agreements.Billing;

/// <summary>
/// A change that makes days before today billable charges the customer of an agreement collected automatically, whatever was
/// changed for it, so it needs the permission to issue invoices. What is agreed from today on doesn't.
/// </summary>
public sealed class AgreementChangePermissionTests
{
    private const string Extended = "an ended one runs longer";
    private const string ExtendedHours = "an ended one with hours runs longer";
    private const string ExtendedYear = "an ended one billed a whole year runs longer";
    private const string ExtendedMonth = "an ended one billed whole months runs longer";
    private const string Longer = "a running one runs longer";
    private const string Shorter = "it ended earlier";
    private const string ShorterAndRenewed = "it ended earlier and renews on its own";
    private const string RenewedLate = "it ended days ago, and now renews on its own";
    private const string Earlier = "it started earlier";
    private const string BilledFrom = "it is billed from an earlier day";
    private const string LineToday = "a line from today";
    private const string LinePast = "a line since an earlier day";
    private const string PriceToday = "a price from today";
    private const string WholePriceToday = "a price from today of a line billed whole";
    private const string MilestonePast = "a milestone that was due";
    private const string MilestoneToday = "a milestone due today";
    private const string FewerHoursUsed = "fewer hours than were used";
    private const string FewerHoursLeft = "fewer hours, and more than were used";
    private const string NoHours = "its hours are taken away";
    private const string Name = "its name";
    private const string NameWhole = "its name, while a period is billed whole";

    [Theory]
    [InlineData(Extended, false)]
    [InlineData(ExtendedHours, false)]
    [InlineData(ExtendedYear, false)]
    [InlineData(ExtendedMonth, false)]
    [InlineData(Longer, true)]
    [InlineData(Shorter, true)]
    [InlineData(ShorterAndRenewed, false)]
    [InlineData(RenewedLate, false)]
    [InlineData(Earlier, false)]
    [InlineData(BilledFrom, false)]
    [InlineData(LineToday, true)]
    [InlineData(LinePast, false)]
    [InlineData(PriceToday, true)]
    [InlineData(WholePriceToday, false)]
    [InlineData(MilestonePast, false)]
    [InlineData(MilestoneToday, true)]
    [InlineData(FewerHoursUsed, false)]
    [InlineData(FewerHoursLeft, true)]
    [InlineData(NoHours, true)]
    [InlineData(Name, true)]
    [InlineData(NameWhole, true)]
    public async Task AChangeThatBillsThePast_NeedsPermissionToIssueInvoices(string change, bool expected)
    {
        // Arrange
        var mayIssue = false;
        await using var kit = await CreateKitAsync(() => mayIssue, isUser: true);
        var agreement = await ArrangeAsync(kit, change);

        // Act
        var refused = await ValidateAsync(kit, agreement.ItemId, change);
        mayIssue = true;
        var allowed = await ValidateAsync(kit, agreement.ItemId, change);
        mayIssue = false;
        await kit.CollectAsync(agreement.ItemId, AgreementCollectionMode.Manual);
        var byHand = await ValidateAsync(kit, agreement.ItemId, change);

        // Assert
        Assert.Equal((expected, true, true), (refused, allowed, byHand));
    }

    // Ending or suspending one bills nothing it didn't owe.
    [Theory]
    [InlineData(AgreementAction.Cancel, AdditionTiming.Arrears)]
    [InlineData(AgreementAction.Cancel, AdditionTiming.Advance)]
    [InlineData(AgreementAction.Suspend, AdditionTiming.Arrears)]
    public async Task EndingOrSuspendingAnAgreement_NeedsNoSuchPermission(AgreementAction action, AdditionTiming timing)
    {
        // Arrange
        await using var kit = await CreateKitAsync(() => false, isUser: true);
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.Additions = [Line(timing: timing), Line("whole", timing: timing, proRata: AdditionProRata.None)];
            item.Entitlements = [Hours()];
        });
        kit.Usage.Add((agreement.ItemId, new DateTime(2026, 11, 14, 12, 0, 0, DateTimeKind.Utc), 720));
        kit.Now = new DateTime(2026, 11, 20, 12, 0, 0, DateTimeKind.Utc);

        // Act
        var result = await kit.RunAsync(services => services.GetRequiredService<IAgreementLifecycleService>().ApplyAsync(agreement.ItemId, action, TestContext.Current.CancellationToken));

        // Assert
        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
    }

    // A renewal bills from the day after the end of the one before.
    [Theory]
    [InlineData("2026-11-20", false, true)]
    [InlineData("2026-12-01", false, true)]
    [InlineData("2027-02-10", false, false)]
    [InlineData("2027-02-10", true, true)]
    public async Task ARenewalThatStartsInThePast_NeedsPermissionToIssueInvoices(string day, bool mayIssue, bool expected)
    {
        // Arrange
        await using var kit = await CreateKitAsync(() => mayIssue, isUser: true);
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.EndDate = new DateOnly(2026, 11, 30);
            item.Additions = [Line()];
        });
        kit.Now = DateOnly.Parse(day, System.Globalization.CultureInfo.InvariantCulture).ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc);
        await kit.RunLifecycleAsync();

        // Act
        var renewed = await kit.RunAsync(services => services.GetRequiredService<IAgreementRenewalService>().RenewAsync(agreement.ItemId, cancellationToken: TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(expected, renewed.Succeeded);
    }

    // An import runs in the background, for whoever started it. A user nobody can find, or a change nobody says who makes,
    // is no reason to take it for the site's own.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WithoutARequest_ItGoesByWhoTheChangeIsFor(bool isForSomeone)
    {
        // Arrange
        await using var kit = await CreateKitAsync(() => false, isUser: false);
        var agreement = await ArrangeAsync(kit, Extended);

        // Act
        var succeeded = await ValidateAsync(kit, agreement.ItemId, Extended, isForSomeone ? new ClaimsPrincipal(new ClaimsIdentity("Import")) : null);

        // Assert
        Assert.False(succeeded);
    }

    // Only while the site says that it acts, and whether or not a user goes along.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheSiteItself_NeedsNoPermission_AndOnlyWhileItActs(bool isUser)
    {
        // Arrange
        await using var kit = await CreateKitAsync(() => false, isUser);
        var agreement = await ArrangeAsync(kit, Extended);

        // Act
        var (asSite, after) = await kit.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var changes = services.GetRequiredService<AgreementChanges>();
            var stored = await manager.FindByIdAsync(agreement.ItemId, TestContext.Current.CancellationToken);
            Change(stored, Extended, kit.Today);
            bool succeeded;

            using (changes.ActAsSite())
            {
                succeeded = (await manager.ValidateAsync(stored, TestContext.Current.CancellationToken)).Succeeded;
            }

            changes.ActFor(null);
            var later = (await manager.ValidateAsync(stored, TestContext.Current.CancellationToken)).Succeeded;
            services.GetRequiredService<ISession>().Detach(stored, AgreementsConstants.CollectionName);

            return (succeeded, later);
        });

        // Assert
        Assert.Equal((true, false), (asSite, after));
    }

    // The hourly task renews only one that is in force. One that expired, or that is suspended with nothing left to bill once
    // it is resumed, isn't renewed into the past, so nothing about it needs the permission for that.
    [Theory]
    [InlineData(AgreementStatus.Expired)]
    [InlineData(AgreementStatus.Paused)]
    public async Task AnEndedAgreementThatIsntRenewedIntoThePast_MayBeChanged(AgreementStatus status)
    {
        // Arrange
        await using var kit = await CreateKitAsync(() => false, isUser: true);
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.EndDate = new DateOnly(2026, 11, 30);
            item.Additions = [Line()];
        });

        if (status == AgreementStatus.Paused)
        {
            kit.Now = new DateTime(2026, 11, 20, 12, 0, 0, DateTimeKind.Utc);
            await kit.ApplyAsync(agreement.ItemId, AgreementAction.Suspend);
        }

        kit.Now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
        await kit.RunLifecycleAsync();
        Assert.Equal(status, (await kit.FindAgreementAsync(agreement.ItemId)).Status);

        // Act
        var renews = await SaveAsync(kit, agreement.ItemId, item => item.RenewalPolicy = new AgreementRenewalPolicy { AutoRenew = true, TermMonths = 12 });
        var isDefault = await SaveAsync(kit, agreement.ItemId, item => item.IsAccountDefault = true);
        await kit.RunLifecycleAsync();
        await kit.SyncDueAsync();

        // Assert
        Assert.Equal((true, true), (renews, isDefault));
        Assert.Null((await kit.FindAgreementAsync(agreement.ItemId)).RenewedById);
        Assert.Single(await kit.InvoicesAsync());
    }

    // The days between its end and its suspension are billed once it is resumed and renewed, however many saves it takes.
    [Theory]
    [InlineData(13, false, false)]
    [InlineData(13, true, false)]
    [InlineData(11, false, false)]
    [InlineData(11, true, false)]
    [InlineData(10, false, true)]
    [InlineData(10, true, true)]
    public async Task MovingTheEndOfASuspendedAgreementIntoThePast_NeedsThePermission_WhenDaysBeforeItsSuspensionAreRenewed(int suspendedOn, bool isTwoSaves, bool expected)
    {
        // Arrange (it would end on 9 November; on the 13th, somebody has it renew on its own)
        await using var kit = await CreateKitAsync(() => false, isUser: true);
        kit.Now = new DateTime(2026, 11, suspendedOn, 12, 0, 0, DateTimeKind.Utc);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        await kit.ApplyAsync(agreement.ItemId, AgreementAction.Suspend);
        kit.Now = new DateTime(2026, 11, 13, 12, 0, 0, DateTimeKind.Utc);

        // Act
        var ended = !isTwoSaves || await SaveAsync(kit, agreement.ItemId, item => item.EndDate = new DateOnly(2026, 11, 9));
        var succeeded = await SaveAsync(kit, agreement.ItemId, item =>
        {
            item.EndDate = new DateOnly(2026, 11, 9);
            item.RenewalPolicy = new AgreementRenewalPolicy { AutoRenew = true, TermMonths = 12, UpliftPercent = 50 };
        });

        // Assert
        Assert.Equal((true, expected), (ended, succeeded));
    }

    // The hole the other way: an agreement that expired is renewed only by someone who may have the customer charged.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RenewingWhatIsDue_ActsForTheSite_OnlyForAgreementsInForce(bool isExpired)
    {
        // Arrange
        await using var kit = await CreateKitAsync(() => false, isUser: true);
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.EndDate = new DateOnly(2026, 11, 30);
            item.Additions = [Line()];
            item.RenewalPolicy = isExpired ? null : new AgreementRenewalPolicy { AutoRenew = true, TermMonths = 12 };
        });
        kit.Now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);

        if (isExpired)
        {
            await kit.RunLifecycleAsync();
            Assert.True(await SaveAsync(kit, agreement.ItemId, item => item.RenewalPolicy = new AgreementRenewalPolicy { AutoRenew = true, TermMonths = 12 }));
        }

        // Act
        var renewed = await kit.RunAsync(services => services.GetRequiredService<IAgreementRenewalService>().RenewDueAsync(TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(isExpired ? 0 : 1, renewed);
    }

    // An agreement that is in force from now on bills the days since its first one at once.
    [Theory]
    [InlineData("started days ago", false)]
    [InlineData("starts today", true)]
    [InlineData("starts later", true)]
    [InlineData("started long ago", true)]
    [InlineData("started long ago, billed from an earlier day", false)]
    [InlineData("started days ago, billed from today", true)]
    [InlineData("a milestone that was due", false)]
    [InlineData("a milestone due today", true)]
    [InlineData("nothing to bill", true)]
    [InlineData("hours that were used", false)]
    [InlineData("by hand", true)]
    [InlineData("ended, and renews on its own", false)]
    [InlineData("ended, and doesn't renew", true)]
    [InlineData("ended yesterday, and renews on its own", true)]
    public async Task ActivatingAnAgreementThatBillsThePast_NeedsPermissionToIssueInvoices(string terms, bool expected)
    {
        // Arrange (13 November)
        var mayIssue = false;
        await using var kit = await CreateKitAsync(() => mayIssue, isUser: true);
        var agreement = await DraftAsync(kit, item => Agree(item, terms));

        if (terms == "hours that were used")
        {
            kit.Usage.Add((agreement.ItemId, new DateTime(2026, 11, 5, 12, 0, 0, DateTimeKind.Utc), 720));
        }

        // Act
        var activated = await ActAsync(kit, agreement.ItemId, AgreementAction.Activate);
        mayIssue = true;
        var allowed = activated || await ActAsync(kit, agreement.ItemId, AgreementAction.Activate);

        // Assert
        Assert.Equal((expected, true), (activated, allowed));
    }

    // Its billing starts once the notice of the activation is told. What is changed until then is billed from the start.
    [Fact]
    public async Task ChangingAnAgreementThatWasJustActivated_NeedsThePermission_ThoughItsBillingHasntStarted()
    {
        // Arrange (the site stopped before the notice was told)
        await using var kit = await CreateKitAsync(() => false, isUser: true, configure: services => services.Remove(services.Single(descriptor => descriptor.ImplementationType == typeof(AgreementChangesObserver))));
        var agreement = await DraftAsync(kit, item => Agree(item, "starts today"));
        Assert.True(await ActAsync(kit, agreement.ItemId, AgreementAction.Activate));
        Assert.Null(await kit.FindAsync(agreement.ItemId));

        // Act
        var earlier = await SaveAsync(kit, agreement.ItemId, item => item.StartDate = new DateOnly(2026, 11, 1));
        var renamed = await SaveAsync(kit, agreement.ItemId, item => item.IsAccountDefault = true);

        // Assert
        Assert.Equal((false, true), (earlier, renamed));
    }

    [Theory]
    [InlineData("signed")]
    [InlineData("added")]
    [InlineData("imported")]
    [InlineData("imported by nobody")]
    public async Task HoweverABackdatedAgreementComesIntoForce_ItNeedsPermissionToIssueInvoices(string route)
    {
        // Arrange
        await using var kit = await CreateKitAsync(() => false, isUser: route is "signed" or "added");
        kit.SetCard(true);

        // Act
        var succeeded = route == "added" ? await AddActiveAsync(kit) : await PutInForceAsync(kit, route);
        await kit.TellAsync();
        await kit.SyncDueAsync();

        // Assert
        Assert.False(succeeded);
        Assert.Empty(await kit.InvoicesAsync());
        Assert.Empty(kit.Harness.ChargedCards);
    }

    // As an accepted proposal is converted, and as a workflow nobody is signed in to runs.
    [Fact]
    public async Task TheSiteItself_ActivatesABackdatedAgreement_AndTheCustomerIsCharged()
    {
        // Arrange
        await using var kit = await CreateKitAsync(() => false, isUser: true);
        kit.SetCard(true);
        var agreement = await DraftAsync(kit, item => Agree(item, "started days ago"));

        // Act
        var succeeded = await ActAsync(kit, agreement.ItemId, AgreementAction.Activate, changes => changes.ActAsSite());
        await kit.TellAsync();

        // Assert
        Assert.True(succeeded);
        Assert.Equal(["card-1"], kit.Harness.ChargedCards);
    }

    // A site that is set up from a recipe has nobody signed in yet.
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task ARecipe_BringsABackdatedAgreementIn_ForTheSiteOrForWhoRunsIt(bool isSignedIn, bool expected)
    {
        // Arrange
        await using var kit = await CreateKitAsync(() => false, isUser: true, isSignedIn ? new ClaimsPrincipal(new ClaimsIdentity("Test")) : null);
        var step = JsonNode.Parse("""
            {
              "name": "Agreements",
              "Agreements": [
                {
                  "ItemId": "4k1d3m2n5p6q7r8s9t0v1w2x3y",
                  "Name": "Managed services",
                  "AccountId": "account-1",
                  "Currency": "USD",
                  "Status": "Active",
                  "StartDate": "2026-11-01",
                  "Additions": [ { "Id": "support", "Description": "Support", "Quantity": 1, "UnitPrice": 300, "Frequency": "Month", "Timing": "Advance", "ProRata": "Daily" } ]
                }
              ]
            }
            """).AsObject();
        step["name"] = AgreementsConstants.RecipeStepName;

        // Act
        var errors = await kit.RunAsync(services => RecipeRoundTrip.RunAsync(ActivatorUtilities.CreateInstance<AgreementsRecipeStep>(services), step));

        // Assert
        Assert.Equal(expected, errors.Count == 0);
        Assert.Equal(expected, await kit.FindAgreementAsync("4k1d3m2n5p6q7r8s9t0v1w2x3y") is not null);
    }

    private static void Agree(Agreement agreement, string terms)
    {
        agreement.StartDate = terms switch
        {
            "starts today" or "a milestone that was due" or "a milestone due today" => new DateOnly(2026, 11, 13),
            "starts later" => new DateOnly(2026, 11, 20),
            "started long ago" or "started long ago, billed from an earlier day" => new DateOnly(2026, 9, 1),
            "ended, and renews on its own" or "ended, and doesn't renew" or "ended yesterday, and renews on its own" => new DateOnly(2025, 11, 1),
            _ => new DateOnly(2026, 11, 1),
        };
        agreement.Additions = terms is "a milestone that was due" or "a milestone due today" or "nothing to bill" or "hours that were used" ? [] : [Line()];

        switch (terms)
        {
            case "started long ago, billed from an earlier day":
                agreement.Put(new AgreementBillingTerms { BillFrom = new DateOnly(2026, 11, 1) });
                break;
            case "started days ago, billed from today":
                agreement.Put(new AgreementBillingTerms { BillFrom = new DateOnly(2026, 11, 13) });
                break;
            case "a milestone that was due" or "a milestone due today":
                agreement.Kind = AgreementKinds.FixedPrice;
                agreement.Milestones = [new AgreementMilestone { Id = "deposit", Name = "Deposit", Amount = 500m, DueDate = new DateOnly(2026, 11, terms == "a milestone due today" ? 13 : 5) }];
                break;
            case "hours that were used":
                agreement.Entitlements = [Hours()];
                break;
            case "ended, and renews on its own" or "ended, and doesn't renew" or "ended yesterday, and renews on its own":
                agreement.EndDate = terms == "ended yesterday, and renews on its own" ? new DateOnly(2026, 11, 12) : new DateOnly(2026, 10, 31);
                agreement.RenewalPolicy = terms == "ended, and doesn't renew" ? null : new AgreementRenewalPolicy { AutoRenew = true, TermMonths = 12 };
                break;
            case "by hand":
                agreement.Put(new AgreementBillingTerms { CollectionMode = AgreementCollectionMode.Manual });
                break;
        }
    }

    private static Task<Agreement> DraftAsync(AgreementBillingKit kit, Action<Agreement> configure)
        => kit.CreateAgreementAsync(item =>
        {
            configure(item);
            item.Status = AgreementStatus.Draft;
        });

    private static async Task<bool> PutInForceAsync(AgreementBillingKit kit, string route)
    {
        var agreement = await DraftAsync(kit, item => Agree(item, "started days ago"));

        if (route != "signed")
        {
            return await ActAsync(kit, agreement.ItemId, AgreementAction.Activate, changes =>
            {
                changes.ActFor(route == "imported" ? new ClaimsPrincipal(new ClaimsIdentity("Import")) : null);

                return null;
            });
        }

        Assert.True(await ActAsync(kit, agreement.ItemId, AgreementAction.SendForSignature));

        return await ActAsync(kit, agreement.ItemId, AgreementAction.Sign);
    }

    private static Task<bool> AddActiveAsync(AgreementBillingKit kit)
        => kit.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var agreement = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            agreement.Name = "Managed services";
            agreement.AccountId = AccountId;
            agreement.Currency = "USD";
            agreement.Status = AgreementStatus.Active;
            Agree(agreement, "started days ago");

            return (await manager.ValidateAsync(agreement, TestContext.Current.CancellationToken)).Succeeded;
        });

    private static Task<bool> ActAsync(AgreementBillingKit kit, string agreementId, AgreementAction action, Func<AgreementChanges, IDisposable> act = null)
        => kit.RunAsync(async services =>
        {
            using var acts = act?.Invoke(services.GetRequiredService<AgreementChanges>());

            return (await services.GetRequiredService<IAgreementLifecycleService>().ApplyAsync(agreementId, action, TestContext.Current.CancellationToken)).Succeeded;
        });

    // As the editor saves a change, when it is allowed.
    private static Task<bool> SaveAsync(AgreementBillingKit kit, string agreementId, Action<Agreement> change)
        => kit.RunAsync(async services => (await services.GetRequiredService<IAgreementAmendmentService>().AmendAsync(agreementId, change, "Changed", cancellationToken: TestContext.Current.CancellationToken)).Succeeded);

    private static async Task<Agreement> ArrangeAsync(AgreementBillingKit kit, string change)
    {
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.StartDate = change switch
            {
                Earlier => new DateOnly(2026, 11, 10),
                ExtendedYear => new DateOnly(2025, 12, 1),
                _ => new DateOnly(2026, 11, 1),
            };
            item.EndDate = change switch
            {
                Extended or ExtendedHours or ExtendedYear or Longer or RenewedLate => new DateOnly(2026, 11, 30),
                ExtendedMonth => new DateOnly(2027, 1, 31),
                _ => null,
            };
            item.Kind = change is MilestonePast or MilestoneToday ? AgreementKinds.FixedPrice : null;
            item.Additions = change switch
            {
                BilledFrom => [Line(timing: AdditionTiming.Arrears)],
                ExtendedYear => [Line(price: 3600m, frequency: AdditionFrequency.Year, proRata: AdditionProRata.None)],
                ExtendedMonth => [Line(proRata: AdditionProRata.None)],
                WholePriceToday or NameWhole => [Line(timing: AdditionTiming.Arrears, proRata: AdditionProRata.None)],
                MilestonePast or MilestoneToday or ExtendedHours or FewerHoursUsed or FewerHoursLeft or NoHours => [],
                _ => [Line()],
            };
            item.Entitlements = change is ExtendedHours or FewerHoursUsed or FewerHoursLeft or NoHours ? [Hours()] : [];
            item.Milestones = change is MilestonePast or MilestoneToday ? [new AgreementMilestone { Id = "end", Name = "Hand over", Amount = 500m, DueDate = new DateOnly(2027, 6, 30) }] : [];

            if (change == BilledFrom)
            {
                item.StartDate = new DateOnly(2026, 9, 1);
                item.Put(new AgreementBillingTerms { CollectionMode = AgreementCollectionMode.AutoPay, BillFrom = new DateOnly(2026, 11, 13) });
            }
        });

        if (change is FewerHoursUsed or FewerHoursLeft or NoHours)
        {
            kit.Usage.Add((agreement.ItemId, new DateTime(2026, 11, 10, 12, 0, 0, DateTimeKind.Utc), change == FewerHoursLeft ? 120 : 480));
        }

        if (change is Extended or ExtendedHours or ExtendedYear or ExtendedMonth)
        {
            kit.Now = new DateTime(2027, 2, 10, 12, 0, 0, DateTimeKind.Utc);
            await kit.RunLifecycleAsync();
            await kit.RunLifecycleAsync();
            await kit.SyncAsync(agreement.ItemId);
            Assert.Equal(AgreementStatus.Expired, (await kit.FindAgreementAsync(agreement.ItemId)).Status);
            kit.Usage.Add((agreement.ItemId, new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc), 720));
        }

        // Before the hourly task ran, so that it is still in force.
        if (change == RenewedLate)
        {
            kit.Now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
        }

        return agreement;
    }

    private static void Change(Agreement agreement, string change, DateOnly today)
    {
        switch (change)
        {
            case Shorter or ShorterAndRenewed:
                agreement.EndDate = today.AddDays(-3);
                agreement.RenewalPolicy = new AgreementRenewalPolicy { AutoRenew = change == ShorterAndRenewed, TermMonths = 12, UpliftPercent = 50 };
                break;
            case RenewedLate:
                agreement.RenewalPolicy = new AgreementRenewalPolicy { AutoRenew = true, TermMonths = 12, UpliftPercent = 50 };
                break;
            case ExtendedYear:
                agreement.EndDate = new DateOnly(2027, 11, 30);
                break;
            case Extended or ExtendedHours or ExtendedMonth or Longer:
                agreement.EndDate = new DateOnly(2027, 6, 30);
                break;
            case Earlier:
                agreement.StartDate = new DateOnly(2026, 11, 1);
                break;
            case BilledFrom:
                agreement.TryGet<AgreementBillingTerms>(out var terms);
                terms.BillFrom = new DateOnly(2026, 9, 1);
                agreement.Put(terms);
                break;
            case LineToday or LinePast:
                agreement.Additions.Add(Line("extra", 100m));
                break;
            case PriceToday or WholePriceToday:
                agreement.Additions[0].UnitPrice = 900m;
                break;
            case MilestonePast or MilestoneToday:
                agreement.Milestones.Add(new AgreementMilestone { Id = "new", Name = "Design", Amount = 1500m, DueDate = change == MilestoneToday ? today : today.AddDays(-8) });
                break;
            case FewerHoursUsed or FewerHoursLeft:
                agreement.Entitlements[0].Amount = 300;
                break;
            case NoHours:
                agreement.Entitlements = [];
                break;
            default:
                agreement.Name = "Support";
                break;
        }
    }

    // As the editor and an import check a change before it is saved.
    private static Task<bool> ValidateAsync(AgreementBillingKit kit, string agreementId, string change, ClaimsPrincipal user = null)
        => kit.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var agreement = await manager.FindByIdAsync(agreementId, TestContext.Current.CancellationToken);
            Change(agreement, change, kit.Today);

            if (change == LinePast)
            {
                services.GetRequiredService<AgreementChanges>().State("Agreed", new DateOnly(2026, 11, 1));
            }

            if (user is not null)
            {
                services.GetRequiredService<AgreementChanges>().ActFor(user);
            }

            var result = await manager.ValidateAsync(agreement, TestContext.Current.CancellationToken);

            // Nothing of it is saved.
            services.GetRequiredService<ISession>().Detach(agreement, AgreementsConstants.CollectionName);

            return result.Succeeded;
        });

    // A background task has a request too, of nobody: that is what isUser alone gives.
    internal static Task<AgreementBillingKit> CreateKitAsync(Func<bool> mayIssue, bool isUser, ClaimsPrincipal user = null, Action<IServiceCollection> configure = null)
        => CreateAsync(new AgreementBillingSettings { DefaultCollectionMode = AgreementCollectionMode.AutoPay }, services =>
        {
            var authorization = new Mock<IAuthorizationService>();
            authorization
                .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
                .ReturnsAsync((ClaimsPrincipal _, object _, IEnumerable<IAuthorizationRequirement> requirements) =>
                    mayIssue() && requirements.OfType<PermissionRequirement>().Any(requirement => requirement.Permission.Name == InvoicingPermissions.IssueInvoices.Name)
                        ? AuthorizationResult.Success()
                        : AuthorizationResult.Failed());
            services.AddSingleton(authorization.Object);
            services.AddSingleton(Mock.Of<IHttpContextAccessor>(accessor => accessor.HttpContext == (isUser ? new DefaultHttpContext { User = user ?? new ClaimsPrincipal(new ClaimsIdentity()) } : null)));
            configure?.Invoke(services);
        });

    private static AgreementEntitlement Hours()
        => new() { Id = "h", Name = "Support hours", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month, OverageRate = 120m };
}
