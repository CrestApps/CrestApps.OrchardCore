using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Core.TaxForms;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.DataSources;
using CrestApps.OrchardCore.Payroll.Drivers;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Taxation.Core.TaxForms;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// The record around an employer's filings: who may type an amount and who is told, who hears that their form is ready,
/// what an amendment may correct, and which sales tax return a state's withholding may go on.
/// </summary>
public sealed class PayrollFilingRecordsTests
{
    [Fact]
    public async Task AnAmountOnOnesOwnStatement_IsSomeoneElsesToType_AndEachChangeIsRecorded()
    {
        // Arrange
        var told = new List<PayrollActivity>();
        var observer = new Mock<IPayrollActivityObserver>();

        observer.Setup(candidate => candidate.DoneAsync(It.IsAny<PayrollActivity>(), It.IsAny<CancellationToken>())).Callback<PayrollActivity, CancellationToken>((activity, _) => told.Add(activity)).Returns(Task.CompletedTask);

        await using var harness = await PayRunTests.CreateHarnessAsync(services => services.AddPayrollFilingsCore().AddTaxFormFunctions<UnitedStatesTaxFormFunctions>().AddSingleton(observer.Object));
        var setup = await PayRunTests.SetUpAsync(harness);
        var lee = CalendarTestHarness.User("lee-user", PayrollPermissions.ManagePayrollFilings.Name);
        var filer = CalendarTestHarness.User("filer", PayrollPermissions.ManagePayrollFilings.Name);

        await PayrollTaxFormRecipes.SeedAsync(harness, PayrollTaxFormRecipes.UnitedStates, UnitedStatesTaxForms.FormW2);
        await harness.RunAsync(async services =>
        {
            var staff = services.GetRequiredService<IStaffMemberManager>();
            var member = await staff.FindByIdAsync(setup.StaffMemberId);

            member.UserId = "lee-user";
            await staff.UpdateAsync(member);
        });

        // Act
        var (own, added, ownRemoval, longReason, draftByLee, draftByFiler) = await harness.RunAsync(async services =>
        {
            var profile = (await services.GetRequiredService<IPayProfileManager>().ListByEmployersAsync([setup.EmployerId])).Single();

            await services.GetRequiredService<PayStatementStore>().CreateAsync(new PayStatement
            {
                ItemId = "statement0000000000000000a",
                EmployerId = setup.EmployerId,
                StaffMemberId = setup.StaffMemberId,
                ProfileId = profile.ItemId,
                RunId = setup.RunId,
                Currency = "USD",
                PeriodStart = new DateOnly(2026, 11, 1),
                PeriodEnd = new DateOnly(2026, 11, 14),
                PayDate = new DateOnly(2026, 11, 20),
                Status = PayStatementStatus.Paid,
                Gross = 1000,
                Snapshot = new PayStatementSnapshot { EmployeeName = "Lee Park" },
                Lines = [new PayStatementLine { Type = PayLineType.Earning, PayCodeId = setup.BonusCodeId, Amount = 1000 }],
            });

            var service = services.GetRequiredService<IPayrollFilingService>();
            var employer = await services.GetRequiredService<IEmployerManager>().FindByIdAsync(setup.EmployerId);
            var filing = (await service.PrepareAsync(employer, UnitedStatesTaxForms.FormW2, 2026, 0, filer)).Filing;

            PayrollFilingCorrection Typed(string reason = "From the paper records")
                => new() { ProfileId = profile.ItemId, Box = "12TT", Amount = 125.50m, Reason = reason };

            var refused = await service.CorrectAsync(filing, Typed(), false, lee);
            var tooLong = await service.CorrectAsync(filing, Typed(new string('x', PayrollFilingCorrections.LongestReason + 1)), false, filer);
            var typed = await service.CorrectAsync(filing, Typed(), false, filer);
            var takenBack = await service.CorrectAsync(typed.Filing ?? filing, Typed(), true, lee);

            // Removing the draft would take the amount back too.
            var filings = services.GetRequiredService<IPayrollFilingManager>();
            var byLee = await PayrollFilingCorrections.RemoveDraftAsync(services, filings, typed.Filing, lee, TestContext.Current.CancellationToken);
            var byFiler = await PayrollFilingCorrections.RemoveDraftAsync(services, filings, typed.Filing, filer, TestContext.Current.CancellationToken);

            return (refused, typed, takenBack, tooLong, byLee, byFiler);
        });

        // Assert
        Assert.Contains("your own statement", Assert.Single(own.Errors), StringComparison.Ordinal);
        Assert.Contains("your own statement", Assert.Single(ownRemoval.Errors), StringComparison.Ordinal);
        Assert.False(longReason.Succeeded);
        Assert.True(added.Succeeded, string.Join(" ", added.Errors));

        Assert.Equal((false, true), (draftByLee, draftByFiler));
        Assert.Equal([PayrollActivityKind.FilingAmountAdded, PayrollActivityKind.FilingAmountRemoved], told.Select(activity => activity.Kind));

        var activity = told[0];

        Assert.Equal((PayrollActivityKind.FilingAmountAdded, "filer", setup.StaffMemberId), (activity.Kind, activity.Actor, activity.StaffMemberId));
        Assert.Contains("12TT", activity.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void AnAmendment_TellsWhoseStatementChanged_AndWhoHasNoneAnyMore()
    {
        var first = Filing(Person("ann", 100), Person("bo", 200), Person("cy", 300), Person("di", 400, "CA-ON"), Person("di", 50, "CA-MB"));
        var second = Filing(Person("ann", 100), Person("bo", 250), Person("di", 400, "CA-ON"), Person("ed", 500));

        // Two slips, told once.
        var (everyone, _) = PayrollFilingNotices.Told(first, null);

        Assert.Equal(["ann", "bo", "cy", "di"], everyone);

        var (ready, cancelled) = PayrollFilingNotices.Told(second, first);

        Assert.Equal(["bo", "ed"], ready);

        // Di still has a slip of the other province.
        Assert.Equal(["cy"], cancelled);
    }

    [Fact]
    public async Task AnAmendment_CorrectsOnlyAFilingOfTheSameEmployerFormAndPeriod()
    {
        await using var harness = await PayRunTests.CreateHarnessAsync(services => services.AddPayrollFilingsCore());

        await harness.RunAsync(async services => await services.GetRequiredService<PayrollFilingStore>().CreateAsync(new PayrollFiling { ItemId = "filed000000000000000000001", EmployerId = "contoso", Form = "T4", Year = 2026 }));

        async Task<bool> AmendsAsync(string employerId, string form, int year)
            => await harness.RunAsync(async services =>
            {
                var filing = new PayrollFiling { EmployerId = employerId, Form = form, Year = year, AmendsId = "filed000000000000000000001" };
                var context = new ValidatingContext<PayrollFiling>(filing);

                await new PayrollFilingAmendsHandler(services.GetRequiredService<PayrollFilingStore>(), new PassThroughStringLocalizer<PayrollFilingAmendsHandler>()).ValidatingAsync(context, TestContext.Current.CancellationToken);

                return context.Result.Succeeded;
            }, commit: false);

        // A recipe can add the amendment first, so it is asked again wherever the filing it names is read.
        Task<PayrollFiling> AmendedAsync(string employerId)
            => harness.RunAsync(services => services.GetRequiredService<IPayrollFilingManager>().FindAmendedAsync(new PayrollFiling { EmployerId = employerId, Form = "T4", Year = 2026, AmendsId = "filed000000000000000000001" }), commit: false);

        Assert.NotNull(await AmendedAsync("contoso"));
        Assert.Null(await AmendedAsync("fabrikam"));

        Assert.True(await AmendsAsync("contoso", "T4", 2026));
        Assert.False(await AmendsAsync("fabrikam", "T4", 2026));
        Assert.False(await AmendsAsync("contoso", "W2", 2026));
        Assert.False(await AmendsAsync("contoso", "T4", 2025));
    }

    [Fact]
    public void TheEmployersPartsOfTheSlips_AddUpToTheFiling()
    {
        var filing = Filing(Person("ann", 0), Person("bo", 0), Person("cy", 0));

        filing.Boxes["27"] = 100m;
        filing.Boxes["19"] = 28m;

        foreach (var person in filing.People)
        {
            person.Boxes["16"] = 33m;
        }

        filing.People[1].Boxes["18"] = 20m;

        var shares = T4EmployerShare.Of(filing);

        Assert.Equal(100m, shares.Values.Sum(share => share.Cpp));
        Assert.All(shares.Values, share => Assert.InRange(share.Cpp, 33.33m, 33.34m));
        Assert.Equal((28m, 0m), (shares[filing.People[1]].Ei, shares[filing.People[0]].Ei));
    }

    [Theory]
    [InlineData("US-CO", "US-CO", null, null, true)]
    [InlineData("us-co", null, "US", "CO", true)]
    [InlineData("US-CO", "US-KS", "US", "KS", false)]
    public async Task AStatesWithholding_GoesOnlyOnAReturnOfThatState(string state, string code, string country, string region, bool expected)
    {
        var jurisdictions = new InMemoryNamedCatalog<TaxJurisdiction>();

        jurisdictions.Entries.Add(new TaxJurisdiction { ItemId = "place", Name = "A state", Code = code, Country = country, Region = region, Level = JurisdictionLevel.State });

        Assert.Equal(expected, await EmployerCombinedReturns.IsOfAsync(jurisdictions, new MerchantTaxRegistration { JurisdictionId = "place" }, state, TestContext.Current.CancellationToken));

        // A city of the state has returns of its own.
        jurisdictions.Entries[0].Level = JurisdictionLevel.City;

        Assert.False(await EmployerCombinedReturns.IsOfAsync(jurisdictions, new MerchantTaxRegistration { JurisdictionId = "place" }, state, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AnEmployer_IsRefusedAnotherStatesReturn_AndOneThatIsNotOnTheSiteYetIsLeftAlone()
    {
        var registrations = new Mock<IMerchantTaxRegistrationStore>();
        var jurisdictions = new InMemoryNamedCatalog<TaxJurisdiction>();

        jurisdictions.Entries.Add(new TaxJurisdiction { ItemId = "kansas", Name = "Kansas", Code = "US-KS", Level = JurisdictionLevel.State });
        registrations.Setup(store => store.FindByIdAsync("kansas-sales", It.IsAny<CancellationToken>())).ReturnsAsync(new MerchantTaxRegistration { ItemId = "kansas-sales", Name = "Kansas sales tax", JurisdictionId = "kansas" });

        await using var services = new ServiceCollection().AddSingleton(registrations.Object).AddSingleton<INamedCatalog<TaxJurisdiction>>(jurisdictions).BuildServiceProvider();

        async Task<int> ErrorsAsync(string state, string registrationId)
        {
            var employer = new Employer { Registrations = [new EmployerTaxRegistration { Jurisdiction = state, CombinedReturnRegistrationId = registrationId }] };
            var context = new ValidatingContext<Employer>(employer);

            await EmployerCombinedReturns.ValidateAsync(services, context, employer, new PassThroughStringLocalizer<EmployerHandler>(), TestContext.Current.CancellationToken);

            return context.Result.Errors.Count;
        }

        Assert.Equal(1, await ErrorsAsync("US-CO", "kansas-sales"));
        Assert.Equal(0, await ErrorsAsync("US-KS", "kansas-sales"));
        Assert.Equal(0, await ErrorsAsync("US-CO", "not-there-yet"));
        Assert.Equal(0, await ErrorsAsync("US-CO", null));
    }

    [Fact]
    public void ANewLinkToAReturn_IsAChange_AndARegistrationThatIsGoneIsNone()
    {
        static EmployerTaxRegistration Registration(string state, string link)
            => new() { Jurisdiction = state, CombinedReturnRegistrationId = link };

        EmployerTaxRegistration[] stored = [Registration("US-CO", "a"), Registration("US-KS", null)];

        Assert.False(EmployerDisplayDriver.ChangesCombinedReturns(stored, [Registration("us-co", "a"), Registration("US-KS", string.Empty), Registration("US-TX", null)]));
        Assert.False(EmployerDisplayDriver.ChangesCombinedReturns(stored, [Registration("US-KS", null)]));
        Assert.True(EmployerDisplayDriver.ChangesCombinedReturns(stored, [Registration("US-CO", "b")]));
        Assert.True(EmployerDisplayDriver.ChangesCombinedReturns(stored, [Registration("US-CO", null)]));
        Assert.True(EmployerDisplayDriver.ChangesCombinedReturns(null, [Registration("US-CO", "a")]));
    }

    [Fact]
    public void ThePartOfATaxTheEmployerPays_IsInTheTax_AndItsWagesCountOnce()
    {
        PayStatementLine Tax(string code, decimal amount)
            => new() { Type = PayLineType.Tax, TaxCode = code, Jurisdiction = "US-CO", TaxableWages = 1000, SubjectWages = 1000, Amount = amount };

        PayStatement[] statements = [new PayStatement { Lines = [Tax("US-CO-FAMLI", 2.25m), Tax(IncomeTaxPayerValueKinds.PaidCode("US-CO-FAMLI"), 2.25m)] }];

        Assert.Equal(4.50m, PayrollFilingSums.Tax(statements, "US-CO-FAMLI"));
        Assert.Equal(1000m, PayrollFilingSums.Taxable(statements, "US-CO-FAMLI"));
    }

    private static PayrollFiling Filing(params PayrollFilingPerson[] people)
        => new() { Form = "T4", Year = 2026, People = [.. people] };

    private static PayrollFilingPerson Person(string id, decimal amount, string jurisdiction = null)
        => new() { StaffMemberId = id, ProfileId = "profile-" + id, Name = id, Jurisdiction = jurisdiction, Boxes = new Dictionary<string, decimal>(StringComparer.Ordinal) { ["14"] = amount } };
}
