using System.Globalization;
using System.Security.Claims;
using CrestApps.Core;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Commerce.Emails;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.AI;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PersonalData;
using CrestApps.OrchardCore.Proposals;
using CrestApps.OrchardCore.Proposals.Models;
using CrestApps.OrchardCore.Proposals.Services;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.WorkOrders.Core.Services;
using CrestApps.OrchardCore.WorkOrders.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Entities;
using OrchardCore.Modules;
using OrchardCore.Settings;
using static CrestApps.OrchardCore.Tests.Proposals.ProposalBillingKit;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Proposals;

/// <summary>
/// What the client signs is what all later invoices come to: every case is signed and then billed to the end of its term.
/// </summary>
public sealed class ProposalBillingTests
{
    private static readonly DateOnly _midJuly = new(2027, 7, 15);

    private static readonly Dictionary<string, (Func<DocumentLine[]> Lines, int? Months, DateOnly? Start)> _cases = new(StringComparer.Ordinal)
    {
        ["a year from the middle of a month"] = (() => [Line()], 12, null),
        ["a year from the first of a month"] = (() => [Line()], 12, new DateOnly(2027, 8, 1)),
        ["one month"] = (() => [Line()], 1, null),
        ["yearly"] = (() => [Line(price: 1200m, frequency: EstimateRecurringFrequency.Year)], 12, null),
        ["quarterly"] = (() => [Line(price: 1000m, frequency: EstimateRecurringFrequency.Quarter)], 6, null),
        ["every frequency"] = (() => [Line(price: 99.99m, quantity: 3m), Line("Backup", 333.33m, frequency: EstimateRecurringFrequency.Quarter), Line("License", 1000m, frequency: EstimateRecurringFrequency.Year)], 12, null),
        ["a line with months of its own"] = (() => [Line(), Line("Onboarding", 200m, months: 3)], 12, null),
        ["a percentage off"] = (() => [Line(quantity: 3m, price: 33.33m, configure: line => line.DiscountPercent = 10m)], 12, null),
        ["an amount off"] = (() => [Line(quantity: 2m, configure: line => line.DiscountAmount = 50m)], 12, null),
        ["a category of its own"] = (() => [Line(configure: line => line.TaxCategoryCode = "REDUCED")], 12, null),
        ["the category of its product"] = (() => [Line(configure: line => line.ProductId = ReducedProduct)], 12, null),
        ["no tax"] = (() => [Line(configure: line => (line.TaxTreatment, line.TaxTreatmentReason) = (TaxTreatment.Exempt, "Resale")), Line("Backup", 80m)], 12, null),
    };

    public static TheoryData<string, bool, bool> Cases
    {
        get
        {
            var data = new TheoryData<string, bool, bool>();

            foreach (var name in _cases.Keys)
            {
                data.Add(name, false, false);
                data.Add(name, true, false);
                data.Add(name, true, true);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task WhatIsSigned_IsWhatIsBilled_OverTheWholeTerm(string name, bool isTaxed, bool pricesIncludeTax)
    {
        // Arrange
        var (lines, months, start) = _cases[name];
        await using var kit = await CreateAsync(isTaxed, pricesIncludeTax);
        kit.GoTo(_midJuly);

        // Act
        var estimate = await kit.SendAsync(Terms(months, start), lines());
        await kit.SignAsync(estimate);
        await kit.BillUntilAsync((start ?? _midJuly).AddMonths(months.Value + 1));

        // Assert
        await kit.AssertBilledAsSignedAsync(estimate);
    }

    [Fact]
    public async Task AProposalSignedInTheEvening_RunsAndCountsItsHours_InTheSitesTimeZone()
    {
        // Arrange: 21:30 on 15 July in New York, when it is 16 July in UTC. Staff who send it see times in Tokyo.
        await using var kit = await CreateAsync();
        await kit.Billing.SetSiteZoneAsync("America/New_York");
        kit.Billing.UserZone = "Asia/Tokyo";
        kit.Billing.Now = new DateTime(2027, 7, 16, 1, 30, 0, DateTimeKind.Utc);
        var terms = Terms(12);
        (terms.IncludedHours, terms.OverageRate) = (10m, 120m);

        // Act: signed, 11 hours are logged at 21:30 on the last day of July, and one a minute after midnight.
        var estimate = await kit.SendAsync(terms, Line());
        var agreementId = await kit.SignAsync(estimate);
        var signed = await kit.Billing.FindAgreementAsync(agreementId);
        kit.Billing.Usage.Add((agreementId, new DateTime(2027, 8, 1, 1, 30, 0, DateTimeKind.Utc), 660));
        kit.Billing.Usage.Add((agreementId, new DateTime(2027, 8, 1, 4, 1, 0, DateTimeKind.Utc), 60));
        kit.Billing.Now = new DateTime(2027, 8, 1, 13, 0, 0, DateTimeKind.Utc);
        var (july, august) = await kit.Billing.RunAsync(async services =>
        {
            var balances = services.GetRequiredService<IAgreementBalanceService>();
            var inJuly = Assert.Single(await balances.GetEntitlementBalancesAsync(signed, new DateOnly(2027, 7, 31), TestContext.Current.CancellationToken));
            var inAugust = Assert.Single(await balances.GetEntitlementBalancesAsync(signed, new DateOnly(2027, 8, 1), TestContext.Current.CancellationToken));

            return (inJuly.Current, inAugust.Current);
        });
        await kit.BillUntilAsync(new DateOnly(2028, 8, 15));

        // Assert: the days are those of where the client signed, and the hours are in the month they were done in there.
        Assert.Equal(("America/New_York", new DateOnly(2027, 7, 15), new DateOnly(2028, 7, 14)), (signed.TimeZoneId, signed.StartDate, signed.EndDate.Value));
        Assert.Equal((660m, 60m, 60m, 0m), (july.Used, july.Overage, august.Used, august.Overage));

        // The offer was worked out in the same time zone, and the hour past July's is billed with July.
        Assert.Equal(signed.TimeZoneId, ProposalAgreements.ReadFrozen(estimate.GetProposalOffer()).TimeZoneId);
        await kit.AssertBilledAsSignedAsync(estimate);
        var past = Assert.Single((await kit.Billing.InvoicesAsync()).SelectMany(invoice => invoice.Lines), line => line.UnitPrice == 120m);
        Assert.Equal((120m, new DateOnly(2027, 7, 31)), (past.Total, past.ServiceEnd));
    }

    [Fact]
    public async Task WhatWasLeftOut_IsNotAgreed_NotSigned_AndNeverBilled()
    {
        // Arrange: of the optional lines, staff offer the license and the workshop, and leave out the backup and the training.
        await using var kit = await CreateAsync();
        kit.GoTo(_midJuly);
        var terms = Terms(12);
        DocumentLine[] lines =
        [
            Line(),
            Line("Backup", 80m, configure: line => MakeOptional(line, isSelected: false)),
            Line("License", 45m, configure: line => MakeOptional(line, isSelected: true)),
            OneTime("Setup", 300m),
            OneTime("Training", 900m, isSelected: false),
            OneTime("Workshop", 200m, isSelected: true),
        ];

        // Act
        var estimate = await kit.SendAsync(terms, lines);
        var offer = estimate.GetProposalOffer();
        var agreementId = await kit.SignAsync(estimate);
        var accepted = await kit.Billing.RunAsync(services => services.GetRequiredService<IEstimateCommandService>().AcceptAsync(estimate.ItemId, new EstimateAcceptanceRequest
        {
            Evidence = new AssentEvidence { SignerName = "Pat Doe", SignedUtc = kit.Billing.Now, DocumentSha256 = "hash" },
        }, TestContext.Current.CancellationToken));
        await kit.BillUntilAsync(_midJuly.AddMonths(13));
        var agreement = await kit.Billing.FindAgreementAsync(agreementId);

        // Assert: neither the document that is signed, the agreement nor any invoice knows of them.
        Assert.True(accepted.Succeeded, string.Join(" ", accepted.Errors));
        Assert.Equal(["Support", "License"], agreement.Additions.Select(addition => addition.Description));
        Assert.Equal(500m, offer.FirstInvoiceTotal);
        Assert.Equal(795m, estimate.MonthlyRecurringTotal);
        Assert.Equal(["Setup", "Workshop"], accepted.Invoice.Lines.Select(line => line.Name));
        Assert.Equal(500m, accepted.Invoice.Totals.Total);
        Assert.Contains("License", offer.DocumentHtml, StringComparison.Ordinal);
        Assert.Contains("Workshop", offer.DocumentHtml, StringComparison.Ordinal);

        foreach (var name in new[] { "Backup", "Training" })
        {
            Assert.DoesNotContain(name, offer.DocumentHtml, StringComparison.Ordinal);
            Assert.DoesNotContain(name, offer.AgreementJson, StringComparison.Ordinal);
            Assert.DoesNotContain(offer.Summary, text => text.Contains(name, StringComparison.Ordinal));
            Assert.DoesNotContain(await kit.Billing.InvoicesAsync(), invoice => invoice.Lines.Any(line => line.Name?.Contains(name, StringComparison.Ordinal) == true));
        }

        await kit.AssertBilledAsSignedAsync(estimate);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhatBecomesAnOrder_IsNotInTheFirstInvoiceTheClientSigns(bool hasSetup)
    {
        // Arrange: the switches are paid with the order they become when the proposal is accepted.
        await using var kit = await CreateAsync();
        kit.GoTo(_midJuly);
        decimal? expected = hasSetup ? 300m : null;
        var hardware = Heading("Hardware");
        hardware.EstimateOptions = new EstimateLineOptions { ConversionTarget = InvoicingConstants.OrderReferenceType };
        DocumentLine[] lines = [Line(), .. hasSetup ? new[] { OneTime("Setup", 300m) } : [], hardware, OneTime("Switches", 360m)];

        // Act
        var estimate = await kit.SendAsync(Terms(12), lines);
        await kit.SignAsync(estimate);
        var accepted = await kit.Billing.RunAsync(services => services.GetRequiredService<IEstimateCommandService>().AcceptAsync(estimate.ItemId, new EstimateAcceptanceRequest
        {
            Evidence = new AssentEvidence { SignerName = "Pat Doe", SignedUtc = kit.Billing.Now, DocumentSha256 = "hash" },
        }, TestContext.Current.CancellationToken));

        // Assert
        Assert.True(accepted.Succeeded, string.Join(" ", accepted.Errors));
        Assert.Equal(expected, estimate.GetProposalOffer().FirstInvoiceTotal);
        Assert.Equal(expected, accepted.Invoice?.Totals.Total);
    }

    [Fact]
    public async Task ASectionThatIsLeftOut_DoesNotStandInTheWayOfTheAgreement()
    {
        // Arrange: two sections recur, which one agreement can't hold, but only one of them is offered.
        await using var kit = await CreateAsync();
        kit.GoTo(_midJuly);
        DocumentLine[] Lines(bool isSelected) =>
        [
            Heading("Managed services"),
            Line(),
            Heading("Cloud", isSelected),
            Line("Hosting", 120m),
        ];

        // Act
        var (both, _) = await kit.TrySendAsync(Terms(12), Lines(isSelected: true));
        var (one, estimate) = await kit.TrySendAsync(Terms(12), Lines(isSelected: false));

        // Assert
        Assert.NotEmpty(both);
        Assert.Empty(one);
        Assert.Equal("Managed services", estimate.GetProposalOffer().SectionId);
        Assert.DoesNotContain("Hosting", estimate.GetProposalOffer().AgreementJson, StringComparison.Ordinal);
        Assert.DoesNotContain("Cloud", estimate.GetProposalOffer().DocumentHtml, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OnceTheOfferIsFrozen_NobodyChoosesOtherOptions(bool isSigned)
    {
        // Arrange
        await using var kit = await CreateAsync();
        kit.GoTo(_midJuly);
        var estimate = await kit.SendAsync(
            Terms(12),
            Line(),
            Line("Backup", 80m, configure: line => MakeOptional(line, isSelected: false)),
            OneTime("Workshop", 200m, isSelected: true));

        if (isSigned)
        {
            await kit.Billing.RunAsync(services => services.GetRequiredService<IEstimateCommandService>().AcceptAsync(estimate.ItemId, new EstimateAcceptanceRequest
            {
                Evidence = new AssentEvidence { SignerName = "Pat Doe", SignedUtc = kit.Billing.Now, DocumentSha256 = "hash" },
            }, TestContext.Current.CancellationToken));
        }

        // Act: the public page of the estimate posts another choice, by itself and with an acceptance.
        var chosen = await kit.Billing.RunAsync(services => services.GetRequiredService<IEstimateCommandService>()
            .ChooseOptionsAsync(estimate.ItemId, ["Backup"], kit.Billing.Today, TestContext.Current.CancellationToken));
        await kit.Billing.RunAsync(services => services.GetRequiredService<IEstimateCommandService>().AcceptAsync(estimate.ItemId, new EstimateAcceptanceRequest
        {
            Name = "Pat Doe",
            Today = kit.Billing.Today,
            SelectedOptionIds = ["Backup"],
        }, TestContext.Current.CancellationToken));
        var stored = await kit.Billing.RunAsync(async services => await services.GetRequiredService<IEstimateManager>().FindByIdAsync(estimate.ItemId, TestContext.Current.CancellationToken));

        // Assert
        Assert.False(chosen.Succeeded);
        Assert.Equal(isSigned, stored.HasAcceptance());
        Assert.False(stored.Lines.Single(line => line.Id == "Backup").EstimateOptions.Selected);
        Assert.True(stored.Lines.Single(line => line.Id == "Workshop").EstimateOptions.Selected);
        Assert.Equal(200m, stored.Totals.Total);
        Assert.True(ProposalFingerprint.Matches(stored, stored.GetProposalOffer()));
    }

    [Fact]
    public async Task AnAgreement_IsStampedWhenItIsMade_NotWhenTheProposalWasSent()
    {
        // Arrange
        await using var kit = await CreateAsync();
        kit.GoTo(_midJuly);
        var estimate = await kit.SendAsync(Terms(12), Line());
        kit.GoTo(_midJuly.AddDays(20));

        // Act
        var agreement = await kit.Billing.FindAgreementAsync(await kit.SignAsync(estimate));

        // Assert
        Assert.Equal(kit.Billing.Now, agreement.CreatedUtc);
    }

    [Fact]
    public async Task AYearFromTheMiddleOfJuly_IsTwelveMonths_NotThirteen()
    {
        // Arrange
        await using var kit = await CreateAsync();
        kit.GoTo(_midJuly);

        // Act
        var estimate = await kit.SendAsync(Terms(12), Line(), Line("License", 1200m, frequency: EstimateRecurringFrequency.Year));
        await kit.SignAsync(estimate);
        await kit.BillUntilAsync(_midJuly.AddMonths(13));

        // Assert: 17 of the 31 days of the first July and 14 of the last, and 11 whole months.
        var charges = estimate.GetProposalOffer().Charges;
        Assert.Equal((13, 411.29m, 338.71m, 9000m), (charges[0].Count, charges[0].First, charges[0].Last, charges[0].Total));

        // The rest of 2027 and the start of 2028, which has a day more.
        Assert.Equal((2, 558.90m), (charges[1].Count, charges[1].First));
        Assert.InRange(charges[1].Total.Value, 1195m, 1205m);
        await kit.AssertBilledAsSignedAsync(estimate);
    }

    [Fact]
    public async Task WithoutAnEnd_TheFirstPart_AndThenEachMonth_AreWhatIsSigned()
    {
        // Arrange
        await using var kit = await CreateAsync(isTaxed: true);
        kit.GoTo(_midJuly);

        // Act
        var estimate = await kit.SendAsync(new ProposalTerms { RequiresSignature = true, SignerName = "Pat Doe", SignerEmail = "pat@example.com", RunsUntilCanceled = true }, Line());
        await kit.SignAsync(estimate);
        await kit.BillUntilAsync(_midJuly.AddMonths(3));

        // Assert
        var offer = estimate.GetProposalOffer();
        var signed = Assert.Single(offer.Charges);
        var billed = (await kit.BilledAsync(offer.AgreementId))[signed.LineId].ToList();
        Assert.Null(signed.Total);
        Assert.Equal([signed.First, signed.Last, signed.Last, signed.Last], billed.Select(line => line.Total));
        Assert.Equal(signed.Last, estimate.RecurringTotals[0].Total);
        Assert.Equal(signed.Last, estimate.Lines[0].Total);
    }

    [Theory]
    [InlineData(EstimateRecurringFrequency.Month, AdditionTiming.Advance, AdditionProRata.Daily)]
    [InlineData(EstimateRecurringFrequency.Month, AdditionTiming.Arrears, AdditionProRata.Daily)]
    [InlineData(EstimateRecurringFrequency.Year, AdditionTiming.Advance, AdditionProRata.Daily)]
    [InlineData(EstimateRecurringFrequency.Year, AdditionTiming.Arrears, AdditionProRata.Daily)]
    [InlineData(EstimateRecurringFrequency.Month, AdditionTiming.Advance, AdditionProRata.None)]
    [InlineData(EstimateRecurringFrequency.Month, AdditionTiming.Arrears, AdditionProRata.None)]
    [InlineData(EstimateRecurringFrequency.Year, AdditionTiming.Advance, AdditionProRata.None)]
    [InlineData(EstimateRecurringFrequency.Year, AdditionTiming.Arrears, AdditionProRata.None)]
    public async Task ARenewal_BillsThePeriodWhereTheTermsMeetOnce(EstimateRecurringFrequency frequency, AdditionTiming timing, AdditionProRata proRata)
    {
        // Arrange: an agreement that ends inside a month, and its renewal at the same price, signed two weeks before.
        await using var kit = await CreateAsync();
        var (first, last) = (new DateOnly(2027, 3, 10), new DateOnly(2028, 3, 9));
        kit.GoTo(first);
        var old = await kit.Billing.CreateAgreementAsync(agreement =>
        {
            agreement.StartDate = first;
            agreement.EndDate = last;
            agreement.RenewalPolicy = new AgreementRenewalPolicy { ByProposal = true };
            agreement.Additions = [new AgreementAddition { Id = "support", Description = "Support", Quantity = 1m, UnitPrice = 366m, Frequency = frequency == EstimateRecurringFrequency.Year ? AdditionFrequency.Year : AdditionFrequency.Month, Timing = timing, ProRata = proRata }];
        });
        Estimate renewal = null;

        // Act
        await kit.BillUntilAsync(new DateOnly(2028, 2, 24));
        renewal = await kit.SendRenewalAsync(old.ItemId);
        await kit.SignAsync(renewal);
        await kit.BillUntilAsync(new DateOnly(2029, 4, 1));

        // Assert: one line, over both agreements, and no day twice.
        var offer = renewal.GetProposalOffer();
        var billed = (await kit.BilledAsync(old.ItemId, offer.AgreementId))["support"].ToList();
        Assert.Equal("support", Assert.Single(offer.Charges).LineId);

        if (proRata == AdditionProRata.Daily)
        {
            await kit.AssertBilledAsSignedAsync(renewal);
            var days = billed.SelectMany(line => Enumerable.Range(0, line.ServiceEnd.Value.DayNumber - line.ServiceStart.Value.DayNumber + 1).Select(line.ServiceStart.Value.AddDays)).ToList();
            Assert.Equal(days.Count, days.Distinct().Count());
            Assert.Equal(new DateOnly(2029, 3, 9).DayNumber - first.DayNumber + 1, days.Count);
        }
        else
        {
            // A whole month or year is billed by one of the two.
            var periods = frequency == EstimateRecurringFrequency.Year ? 3 : 25;
            Assert.Equal(periods * 366m, billed.Sum(line => line.Total));
            Assert.Contains(offer.Summary, text => text.Contains("isn't billed again", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task ARenewalOfAnAgreementWithVisits_SaysThem_AndHoldsThemInWhatIsSigned()
    {
        // Arrange: a visit each half year at 95, and who to meet there.
        await using var kit = await CreateAsync(configure: services => services
            .AddAgreementPartDescriber<WorkOrderAgreementPartDescriber>()
            .AddAgreementPartPersonalData<WorkOrderAgreementPersonalData>());
        kit.GoTo(new DateOnly(2027, 1, 1));
        var old = await kit.Billing.CreateAgreementAsync(agreement =>
        {
            agreement.StartDate = new DateOnly(2027, 1, 1);
            agreement.EndDate = new DateOnly(2027, 12, 31);
            agreement.Additions = [new AgreementAddition { Id = "support", Description = "Support", Quantity = 1m, UnitPrice = 100m }];
            agreement.Put(new WorkOrderAgreementTerms
            {
                Contact = new WorkOrderContact { Name = "Lee Roe", Email = "lee@example.com" },
                AccessNotes = "Ask Lee Roe for the key",
                Schedules = [new AgreementSchedule { Id = "s", Name = "Maintenance", Rule = "FREQ=MONTHLY;INTERVAL=6" }],
                Pricing = AgreementPricing.PerVisit,
                PricePerVisit = 95m,
            });
        });
        kit.GoTo(new DateOnly(2027, 12, 15));

        // Act
        var renewal = await kit.SendRenewalAsync(old.ItemId);
        var offer = renewal.GetProposalOffer();

        // Assert
        Assert.Contains("Maintenance: a visit every 6 months", offer.Summary);
        Assert.Contains(offer.Summary, text => text.Contains("Each visit is invoiced at", StringComparison.Ordinal) && text.Contains("95", StringComparison.Ordinal));
        Assert.Contains("/WorkOrderAgreementTerms/Contact/Name", offer.AgreementPersonalPaths);
        Assert.Contains("/WorkOrderAgreementTerms/AccessNotes", offer.AgreementPersonalPaths);
        Assert.DoesNotContain(offer.AgreementPersonalPaths, path => path.Contains("Price", StringComparison.Ordinal) || path.Contains("Schedules", StringComparison.Ordinal) || path.StartsWith("/AgreementBillingTerms", StringComparison.Ordinal));
        Assert.True(ProposalFingerprint.Matches(renewal, offer));
    }

    [Theory]
    [InlineData(50)]
    [InlineData(0)]
    public async Task ARenewedLineThatIsCounted_ShowsTodaysCount_AndGoesOnBeingCounted(int count)
    {
        // Arrange
        await using var kit = await CreateAsync(isTaxed: true);
        kit.GoTo(new DateOnly(2027, 1, 1));
        kit.Billing.Quantity = count;
        var old = await kit.Billing.CreateAgreementAsync(agreement =>
        {
            agreement.StartDate = new DateOnly(2027, 1, 1);
            agreement.EndDate = new DateOnly(2027, 12, 31);
            agreement.Additions =
            [
                new AgreementAddition { Id = "devices", Description = "Devices", Quantity = 1m, UnitPrice = 10m, QuantitySource = "Test", ProRata = AdditionProRata.Daily, UnitCost = 3m },
                new AgreementAddition { Id = "support", Description = "Support", Quantity = 1m, UnitPrice = 100m, ProRata = AdditionProRata.Daily, Start = new DateOnly(2028, 2, 1), End = new DateOnly(2028, 6, 30) },
            ];
        });
        kit.GoTo(new DateOnly(2027, 12, 15));

        // Act
        var renewal = await kit.SendRenewalAsync(old.ItemId);
        await kit.SignAsync(renewal);
        var offer = renewal.GetProposalOffer();
        var agreement = await kit.Billing.FindAgreementAsync(offer.AgreementId);

        // Assert
        var devices = agreement.Additions.Single(addition => addition.Id == "devices");
        var support = agreement.Additions.Single(addition => addition.Id == "support");
        Assert.Equal(("Test", 3m, AdditionProRata.Daily), (devices.QuantitySource, devices.UnitCost, devices.ProRata));
        Assert.Equal((new DateOnly(2028, 2, 1), new DateOnly(2028, 6, 30)), (support.Start, support.End));
        Assert.Equal(count, renewal.Lines[0].Quantity);
        Assert.Contains(offer.Summary, text => text.Contains($"Today it is {count}", StringComparison.Ordinal));

        // While the count stays, it is billed as signed; another one is billed as counted.
        if (count > 0)
        {
            await kit.BillUntilAsync(new DateOnly(2029, 1, 31));
            await kit.AssertBilledAsSignedAsync(renewal);
        }
        else
        {
            kit.Billing.Quantity = 7;
            await kit.BillUntilAsync(new DateOnly(2028, 1, 31));
            Assert.Equal(70m, (await kit.BilledAsync(offer.AgreementId))["devices"].First().Net);
        }
    }

    [Fact]
    public async Task ACopyOfARenewedLine_IsALineOfItsOwn()
    {
        // Arrange
        await using var kit = await CreateAsync();
        kit.GoTo(new DateOnly(2027, 1, 1));
        var old = await kit.Billing.CreateAgreementAsync(agreement =>
        {
            agreement.StartDate = new DateOnly(2027, 1, 1);
            agreement.EndDate = new DateOnly(2027, 12, 31);
            agreement.Additions = [new AgreementAddition { Id = "support", Description = "Support", Quantity = 1m, UnitPrice = 100m, ProRata = AdditionProRata.Daily }];
        });

        // Act
        var renewal = await kit.SendRenewalAsync(old.ItemId, estimate => estimate.Lines.Add(Line("Copy", 40m, configure: line => (line.SourceType, line.SourceId) = (ProposalsConstants.AgreementLineSource, "support"))));

        // Assert
        var ids = renewal.GetProposalOffer().Charges.Select(charge => charge.LineId).ToList();
        Assert.Equal("support", ids[0]);
        Assert.NotEqual("support", ids[1]);
    }

    [Theory]
    [InlineData("quantity")]
    [InlineData("discount")]
    [InlineData("rounding")]
    public async Task WhatCanNotBeBilledAsShown_IsNotSent(string problem)
    {
        // Arrange
        await using var kit = await CreateAsync();

        // Act
        var (errors, estimate) = await kit.TrySendAsync(Terms(12), Line(configure: line =>
        {
            if (problem == "quantity")
            {
                line.Quantity = 0m;
            }
            else if (problem == "rounding")
            {
                // A third of a cent less for each of ten million.
                (line.Quantity, line.UnitPrice, line.DiscountAmount) = (30_000_000m, 1m, 10m);
            }
            else
            {
                (line.Quantity, line.DiscountAmount) = (0m, 5m);
            }
        }));

        // Assert
        Assert.NotEmpty(errors);
        Assert.Null(estimate.GetProposalOffer());
    }

    [Theory]
    [InlineData(-14, false)]
    [InlineData(5, true)]
    public async Task ARenewalTheSiteMakesTooLate_IsNotSentByItself_AndTheAccountManagerIsTold(int daysPastTheEnd, bool isTooLate)
    {
        // Arrange: charged automatically, and the notice that it ends is told days after its end, as when the site was down.
        var reasons = new List<string>();
        var refusals = new List<string>();
        await using var kit = await CreateAsync(configure: services => SendRenewals(services, reasons, provider => Commands(provider, refusals)));
        var agreementId = await SignUntilTheEndOf2027Async(kit, AgreementCollectionMode.AutoPay, signer => signer.Email);
        kit.GoTo(new DateOnly(2027, 12, 31).AddDays(daysPastTheEnd));

        // Act
        var drafted = await kit.Billing.RunAsync(services => services.GetRequiredService<ProposalRenewalService>().CreateAsync(agreementId, isMadeByPolicy: true));

        // Assert
        Assert.True(drafted.Succeeded, string.Join(" ", drafted.Errors));
        Assert.Equal(EstimateStatus.Draft, drafted.Estimate.Status);
        Assert.Equal(isTooLate ? ["The renewal starts before today and is charged automatically, so the days before today are charged as soon as the client signs. Only someone who may issue invoices can send it."] : [], refusals);
        Assert.Contains(isTooLate ? "Only someone who may issue invoices can send it." : "No e-mail is sent here.", Assert.Single(reasons), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheAccountAutomaticCollectionWasChosenFor_IsWrittenOnTheAgreement()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var terms = Terms(12);
        terms.CollectionMode = AgreementCollectionMode.AutoPay;

        // Act
        var estimate = await kit.SendAsync(terms, Line());
        var id = await kit.SignAsync(estimate);
        var agreement = await kit.Billing.FindAgreementAsync(id);

        // Assert: billing charges automatically only while the agreement is of the account this was chosen for.
        Assert.True(agreement.TryGet<AgreementBillingTerms>(out var billing));
        Assert.Equal((AgreementCollectionMode.AutoPay, agreement.AccountId), (billing.CollectionMode, billing.CollectionAccountId));
        Assert.Equal(AgreementCollectionMode.AutoPay, (await kit.Billing.FindAsync(id)).CollectionMode);
    }

    [Theory]
    [InlineData("address", "2028-01-05")]
    [InlineData("address", "2027-12-15")]
    [InlineData("error", "2028-01-05")]
    [InlineData("error", "2027-12-15")]
    [InlineData("timeout", "2027-12-15")]
    public async Task ARenewalTheSiteCanNotSend_IsToldToTheAccountManagerOnce(string problem, string today)
    {
        // Arrange: whoever signed before has no address, or something fails while it is sent, before the end or after it.
        var reasons = new List<string>();
        await using var kit = await CreateAsync(configure: services => SendRenewals(services, reasons, provider =>
        {
            var commands = new Mock<IEstimateCommandService>();
            commands.Setup(value => value.SendAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(problem == "timeout" ? new TaskCanceledException("Broken.") : new InvalidOperationException("Broken."));

            return problem == "address" ? Commands(provider, []) : commands.Object;
        }));
        var agreementId = await SignUntilTheEndOf2027Async(kit, AgreementCollectionMode.Manual, signer => problem == "address" ? null : signer.Email);
        kit.GoTo(DateOnly.Parse(today, CultureInfo.InvariantCulture));

        // Act
        var drafted = await RenewAsync(kit, agreementId);
        var again = await RenewAsync(kit, agreementId);

        // Assert
        Assert.True(drafted.Succeeded, string.Join(" ", drafted.Errors));
        Assert.True(again.AlreadyDone);
        var reason = Assert.Single(reasons);
        Assert.DoesNotContain("Broken", reason, StringComparison.Ordinal);
        Assert.Contains(problem == "address" ? "no e-mail address" : "something went wrong", reason, StringComparison.OrdinalIgnoreCase);
        var stored = await kit.Billing.RunAsync(services => services.GetRequiredService<IEstimateManager>().FindByIdAsync(drafted.Estimate.ItemId).AsTask());
        Assert.Equal((EstimateStatus.Draft, "Pat Doe"), (stored.Status, stored.GetProposalTerms().SignerName));
    }

    [Theory]
    [InlineData(1, "No e-mail is sent here.")]
    [InlineData(9, "Busy.")]
    public async Task ARenewalThatIsBusy_IsTriedAgain_BeforeAnyoneIsTold(int busyTimes, string expected)
    {
        // Arrange
        var reasons = new List<string>();
        var calls = 0;
        await using var kit = await CreateAsync(configure: services => SendRenewals(services, reasons, provider =>
        {
            var commands = new Mock<IEstimateCommandService>();
            commands.Setup(value => value.SendAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Returns((string id, CancellationToken cancellationToken) => ++calls <= busyTimes
                    ? Task.FromResult(new EstimateCommandResult { IsBusy = true }.Fail("Busy."))
                    : Commands(provider, []).SendAsync(id, cancellationToken));

            return commands.Object;
        }));
        var agreementId = await SignUntilTheEndOf2027Async(kit, AgreementCollectionMode.Manual, signer => signer.Email);
        kit.GoTo(new DateOnly(2027, 12, 15));

        // Act
        await RenewAsync(kit, agreementId);

        // Assert
        Assert.Contains(expected, Assert.Single(reasons), StringComparison.Ordinal);
        Assert.Equal(Math.Min(busyTimes + 1, 3), calls);
    }

    [Fact]
    public async Task ATimeOutWhileOneIsToldOfAFailedRenewal_DoesNotKeepItFromTheOthers()
    {
        // Arrange: the first to be told times out, which is a canceled operation, and the signer has no address.
        var reasons = new List<string>();
        await using var kit = await CreateAsync(configure: services =>
        {
            var slow = new Mock<IAgreementObserver>();
            slow.Setup(value => value.OnRenewalFailedAsync(It.IsAny<Agreement>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ThrowsAsync(new TaskCanceledException("Too slow."));
            services.AddSingleton(slow.Object);
            SendRenewals(services, reasons, provider => Commands(provider, []));
        });
        var agreementId = await SignUntilTheEndOf2027Async(kit, AgreementCollectionMode.Manual, _ => null);
        kit.GoTo(new DateOnly(2027, 12, 15));

        // Act
        var drafted = await RenewAsync(kit, agreementId);

        // Assert
        Assert.True(drafted.Succeeded, string.Join(" ", drafted.Errors));
        Assert.Single(reasons);
    }

    [Fact]
    public async Task ARenewalThatFailsBecauseTheAgreementWasCanceledMeanwhile_IsToldToNobody()
    {
        // Arrange
        var reasons = new List<string>();
        ProposalBillingKit running = null;
        string agreementId = null;
        await using var kit = await CreateAsync(configure: services => SendRenewals(services, reasons, _ =>
        {
            var commands = new Mock<IEstimateCommandService>();
            commands.Setup(value => value.SendAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Returns(async () =>
                {
                    await running.Billing.RunAsync(services => services.GetRequiredService<IAgreementLifecycleService>().ApplyAsync(agreementId, AgreementAction.Cancel));

                    return new EstimateCommandResult().Fail("Only a draft estimate can be sent.");
                });

            return commands.Object;
        }));
        running = kit;
        agreementId = await SignUntilTheEndOf2027Async(kit, AgreementCollectionMode.Manual, signer => signer.Email);
        kit.GoTo(new DateOnly(2027, 12, 15));

        // Act
        await RenewAsync(kit, agreementId);

        // Assert
        Assert.Equal(AgreementStatus.Canceled, (await kit.Billing.FindAgreementAsync(agreementId)).Status);
        Assert.Empty(reasons);
    }

    [Fact]
    public async Task ASignerWithoutAnEmailAddress_IsFoundByName_AndTheSendToolSendsIt()
    {
        // Arrange
        var refusals = new List<string>();
        await using var kit = await CreateAsync(configure: services =>
        {
            services.AddAgreementPartDescriber<WorkOrderAgreementPartDescriber>().AddAgreementPartPersonalData<WorkOrderAgreementPersonalData>();
            services.AddScoped(provider => Commands(provider, refusals));
            SendRenewals(services, [], provider => Commands(provider, refusals), canSend: false);
        });
        var old = await CreateVisitsAsync(kit, "Maintenance, ask Pat Doe for the key");
        var draft = await kit.Billing.RunAsync(services => services.GetRequiredService<ProposalRenewalService>().CreateAsync(old.ItemId));

        // Act
        var (errors, sent) = await kit.FreezeAsync(draft.Estimate.ItemId, item => SetSigner(item, "Pat Doe", null));
        await kit.Billing.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IEstimateManager>();
            var item = await manager.FindByIdAsync(draft.Estimate.ItemId);
            item.Status = EstimateStatus.Draft;
            await manager.UpdateAsync(item);

            return true;
        });
        var answer = await kit.Billing.RunAsync(async services =>
        {
            services.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "staff-1")], "Test")) };

            return (await new SendEstimateTool().InvokeAsync(new AIFunctionArguments { Services = services, ["estimate"] = draft.Estimate.ItemId }))?.ToString();
        });

        // Assert: the tool reached the end, where this test's command stops.
        Assert.Empty(errors);
        Assert.Contains("/WorkOrderAgreementTerms/Schedules/0/Name", sent.GetProposalOffer().AgreementPersonalPaths);
        Assert.Empty(refusals);
        Assert.Contains("No e-mail is sent here.", answer, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AJunkPhoneNumberOnTheRecordOfTheSigner_MakesNoTermPersonal()
    {
        // Arrange
        var contact = new ContentItem { ContentItemId = "contact-1", DisplayText = "Pat Doe" };
        await using var kit = await CreateAsync(configure: services =>
        {
            var contents = new Mock<IContentManager>();
            contents.Setup(value => value.GetAsync("contact-1", It.IsAny<VersionOptions>())).ReturnsAsync(contact);
            var methods = new Mock<IContactMethodsAccessor>();
            methods.Setup(value => value.Get(contact)).Returns(new ContactMethodSet([new ContactPhoneNumber { PhoneNumber = "1" }, new ContactPhoneNumber { PhoneNumber = "x-2" }], []));
            services.AddSingleton(contents.Object).AddSingleton(methods.Object);
            services.AddAgreementPartDescriber<WorkOrderAgreementPartDescriber>().AddAgreementPartPersonalData<WorkOrderAgreementPersonalData>();
        });
        var old = await CreateVisitsAsync(kit, "Visit 1 of the year, by 2 people");

        // Act
        var renewal = await kit.SendRenewalAsync(old.ItemId, item => SetSigner(item, "Pat Doe", "pat@example.com", new PartyRef(PartyKinds.Contact, "contact-1")));

        // Assert: all of the visits is still compared with what was signed.
        Assert.DoesNotContain(renewal.GetProposalOffer().AgreementPersonalPaths, path => path.StartsWith("/WorkOrderAgreementTerms/Schedules", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Maintenance, call +17025550142 first")]
    [InlineData("Maintenance, write to pat.home@example.com first")]
    public async Task WhatTheRecordOfTheSignerKnows_IsPersonalToo_AndStaysErased(string scheduleName)
    {
        // Arrange: a contact with another address and a second phone number than the proposal is sent to.
        var contact = new ContentItem { ContentItemId = "contact-1", DisplayText = "Pat Doe" };
        await using var kit = await CreateAsync(configure: services =>
        {
            var contents = new Mock<IContentManager>();
            contents.Setup(value => value.GetAsync("contact-1", It.IsAny<VersionOptions>())).ReturnsAsync(contact);
            var methods = new Mock<IContactMethodsAccessor>();
            methods.Setup(value => value.Get(contact)).Returns(new ContactMethodSet(
                [new ContactPhoneNumber { PhoneNumber = "+17025550141" }, new ContactPhoneNumber { PhoneNumber = "+17025550142" }],
                [new ContactEmailAddress { Email = "pat@example.com" }, new ContactEmailAddress { Email = "pat.home@example.com" }]));
            services.AddSingleton(contents.Object).AddSingleton(methods.Object);
            services.AddAgreementPartDescriber<WorkOrderAgreementPartDescriber>().AddAgreementPartPersonalData<WorkOrderAgreementPersonalData>();
        });
        var old = await CreateVisitsAsync(kit, scheduleName);

        // Act: sent, signed, and then the person asks to be erased.
        var renewal = await kit.SendRenewalAsync(old.ItemId, item => SetSigner(item, "Pat Doe", "pat@example.com", new PartyRef(PartyKinds.Contact, "contact-1")));
        var offer = renewal.GetProposalOffer();
        var kept = await kit.Billing.RunAsync(services =>
        {
            var agreement = ProposalAgreements.ReadFrozen(offer);
            var subject = new PersonalDataSubject(email: "pat.home@example.com", phoneNumber: "+17025550142");
            services.GetRequiredService<AgreementPersonalDataEraser>().Erase(agreement, new PersonalDataAnonymizeContext(subject, "erased", new PersonalDataAnonymizeResult()));

            return Task.FromResult(ProposalFingerprint.KeepTerms(offer, ProposalAgreements.Write(agreement)));
        });

        // Assert
        Assert.Contains("/WorkOrderAgreementTerms/Schedules/0/Name", offer.AgreementPersonalPaths);
        Assert.DoesNotContain("5550142", kept, StringComparison.Ordinal);
        Assert.DoesNotContain("pat.home", kept, StringComparison.Ordinal);
        Assert.Contains("FREQ=MONTHLY", kept, StringComparison.Ordinal);
    }

    // As the notice that an agreement ends soon does.
    private static Task<EstimateCommandResult> RenewAsync(ProposalBillingKit kit, string agreementId)
        => kit.Billing.RunAsync(services => services.GetRequiredService<ProposalRenewalService>().CreateAsync(agreementId, isMadeByPolicy: true));

    private static void SetSigner(Estimate estimate, string name, string email, PartyRef party = default)
    {
        var terms = estimate.GetProposalTerms();
        (terms.SignerName, terms.SignerEmail, terms.SignerParty) = (name, email, party);
        estimate.Put(terms);

        if (email is null)
        {
            estimate.BillTo.Contact = null;
        }
    }

    private static Task<Agreement> CreateVisitsAsync(ProposalBillingKit kit, string scheduleName)
    {
        kit.GoTo(new DateOnly(2027, 12, 15));

        return kit.Billing.CreateAgreementAsync(agreement =>
        {
            agreement.StartDate = new DateOnly(2027, 1, 1);
            agreement.EndDate = new DateOnly(2027, 12, 31);
            agreement.Additions = [new AgreementAddition { Id = "support", Description = "Support", Quantity = 1m, UnitPrice = 100m }];
            agreement.Put(new WorkOrderAgreementTerms
            {
                Schedules = [new AgreementSchedule { Id = "s", Name = scheduleName, Rule = "FREQ=MONTHLY;INTERVAL=6" }],
                Pricing = AgreementPricing.PerVisit,
                PricePerVisit = 95m,
            });
        });
    }

    // An agreement of a year that a proposal made, on a site that sends its renewal proposals.
    private static async Task<string> SignUntilTheEndOf2027Async(ProposalBillingKit kit, AgreementCollectionMode mode, Func<ProposalSigner, string> email)
    {
        kit.GoTo(new DateOnly(2027, 1, 1));

        // Before anything reads them: the site keeps the settings it read.
        await kit.Billing.RunAsync(async services =>
        {
            (await services.GetRequiredService<ISiteService>().GetSiteSettingsAsync()).Put(new ProposalSettings { SendRenewalProposals = true });

            return true;
        });
        var terms = Terms(12);
        terms.CollectionMode = mode;
        var signed = await kit.SendAsync(terms, Line());
        var agreementId = await kit.SignAsync(signed);
        await kit.Billing.RunAsync(async services =>
        {
            // Converted, so its signer is known to sign the renewal too.
            var manager = services.GetRequiredService<IEstimateManager>();
            var estimate = await manager.FindByIdAsync(signed.ItemId);
            var offer = estimate.GetProposalOffer();
            offer.Signer.Email = email(offer.Signer);
            estimate.Put(offer);
            estimate.Put(new ProposalConversion { AgreementId = agreementId, ConvertedUtc = kit.Billing.Now });
            await manager.UpdateAsync(estimate);

            return true;
        });

        return agreementId;
    }

    // What sends a renewal proposal, and who is told when it can't be.
    private static void SendRenewals(IServiceCollection services, List<string> reasons, Func<IServiceProvider, IEstimateCommandService> commands, bool canSend = true)
    {
        var observer = new Mock<IAgreementObserver>();
        observer.Setup(value => value.OnRenewalFailedAsync(It.IsAny<Agreement>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((Agreement _, string reason, CancellationToken _) =>
            {
                reasons.Add(reason);

                return Task.CompletedTask;
            });
        services.AddSingleton(observer.Object);
        var email = new Mock<ICommerceEmailSender>();
        email.Setup(value => value.CanSend).Returns(canSend);
        services.AddScoped(provider => new EstimateSender(
            provider.GetRequiredService<IEstimateStore>(),
            commands(provider),
            pdf: null,
            links: null,
            amounts: null,
            email.Object,
            provider.GetRequiredService<ISession>(),
            provider.GetRequiredService<IClock>(),
            provider.GetRequiredService<IHttpContextAccessor>(),
            NullLogger<EstimateSender>.Instance,
            new PassThroughStringLocalizer<EstimateSender>()));
    }

    // Freezes the offer as sending does, with nobody signed in, and keeps what is in the way. The e-mail isn't made here, so
    // an offer that could be frozen fails after it.
    private static IEstimateCommandService Commands(IServiceProvider services, List<string> refusals)
    {
        var commands = new Mock<IEstimateCommandService>();
        commands.Setup(value => value.SendAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(async (string id, CancellationToken cancellationToken) =>
            {
                var estimate = await services.GetRequiredService<IEstimateManager>().FindByIdAsync(id, cancellationToken);
                var result = new EstimateCommandResult { Estimate = estimate };

                foreach (var error in await services.GetRequiredService<ProposalOfferBuilder>().FreezeAsync(estimate, estimate.GetProposalTerms(), cancellationToken))
                {
                    refusals.Add(error);
                    result.Fail(error);
                }

                return refusals.Count > 0 ? result : result.Fail("No e-mail is sent here.");
            });

        return commands.Object;
    }

    private static DocumentLine OneTime(string name, decimal price, bool? isSelected = null)
    {
        var line = new DocumentLine { Id = name, Kind = DocumentLineKind.Item, Name = name, Quantity = 1m, UnitPrice = price };

        return isSelected is { } selected ? MakeOptional(line, selected) : line;
    }

    private static DocumentLine Heading(string name, bool? isSelected = null)
    {
        var line = new DocumentLine { Id = name, Kind = DocumentLineKind.Section, Name = name };

        return isSelected is { } selected ? MakeOptional(line, selected) : line;
    }

    private static DocumentLine MakeOptional(DocumentLine line, bool isSelected)
    {
        line.EstimateOptions ??= new EstimateLineOptions();
        (line.EstimateOptions.Optional, line.EstimateOptions.Selected) = (true, isSelected);

        return line;
    }

    private static ProposalTerms Terms(int? months, DateOnly? start = null)
        => new() { RequiresSignature = true, AgreementName = "Managed services", TermMonths = months, StartDate = start, SignerName = "Pat Doe", SignerEmail = "pat@example.com" };
}
