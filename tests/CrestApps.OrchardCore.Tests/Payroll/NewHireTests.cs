using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Controllers;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Reports;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Payroll.ViewModels;
using CrestApps.OrchardCore.Reports;
using CrestApps.OrchardCore.Reports.Models;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Taxation;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// The new hires of an employer: who counts as one after a break, the day each state wants the report by, the mark of a
/// report made by hand, and a tax id shown only to people who may see tax ids. Today is 20 December 2026.
/// </summary>
public sealed class NewHireTests
{
    [Fact]
    public void AFirstHire_IsANewHire()
    {
        Assert.Equal([(new DateOnly(2026, 11, 16), (DateOnly?)null)], Find(new DateOnly(2026, 11, 16)));
        Assert.Empty(Find(null));
    }

    [Theory]
    [InlineData("2026-12-14", 1)]
    [InlineData("2026-12-13", 0)]
    [InlineData("2026-10-20", 0)]
    public void APersonWhoComesBack_IsANewHireAfterSixtyDays(string hiredAgain, int hires)
    {
        // Gone since 15 October: 14 December is the sixtieth day after.
        var day = DateOnly.Parse(hiredAgain, System.Globalization.CultureInfo.InvariantCulture);
        var found = Find(
            day,
            Entry(StaffHistoryFields.TerminationDate, null, "2026-10-15", new DateTime(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc)),
            Entry(StaffHistoryFields.Status, "Active", "Terminated", new DateTime(2026, 10, 16, 3, 0, 0, DateTimeKind.Utc)),
            Entry(StaffHistoryFields.TerminationDate, "2026-10-15", null, day.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc)),
            Entry(StaffHistoryFields.Status, "Terminated", "Active", day.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc)));

        Assert.Equal(hires, found.Count);
        Assert.All(found, hire => Assert.Equal((day, (DateOnly?)new DateOnly(2026, 10, 15)), hire));
    }

    [Fact]
    public void AReturnWithTheFirstHireDateKept_IsTheDayTheStatusChanged()
    {
        // Nobody entered a last working day or a new hire date: the days of the changes are what is known.
        var found = Find(
            new DateOnly(2024, 3, 4),
            Entry(StaffHistoryFields.Status, "Terminated", "Active", new DateTime(2026, 11, 2, 12, 0, 0, DateTimeKind.Utc)),
            Entry(StaffHistoryFields.Status, "Active", "Terminated", new DateTime(2026, 5, 29, 12, 0, 0, DateTimeKind.Utc)));

        Assert.Equal([(new DateOnly(2024, 3, 4), (DateOnly?)null), (new DateOnly(2026, 11, 2), new DateOnly(2026, 5, 29))], found);
    }

    [Fact]
    public void Leave_IsNotABreak()
        => Assert.Single(Find(
            new DateOnly(2026, 1, 5),
            Entry(StaffHistoryFields.Status, "Active", "OnLeave", new DateTime(2026, 2, 2, 12, 0, 0, DateTimeKind.Utc)),
            Entry(StaffHistoryFields.Status, "OnLeave", "Active", new DateTime(2026, 9, 1, 12, 0, 0, DateTimeKind.Utc))));

    [Theory]
    [InlineData("US-CA", "2026-12-06")]
    [InlineData("US-CT", "2026-11-30")]
    [InlineData("US-GA", "2026-11-26")]
    [InlineData("US-IA", "2026-12-01")]
    [InlineData("US-ME", "2026-11-23")]
    [InlineData("US-TX", null)]
    [InlineData(null, null)]
    public void TheDayToReport_IsTheStates(string state, string due)
        => Assert.Equal(due is null ? null : DateOnly.Parse(due, System.Globalization.CultureInfo.InvariantCulture), UnitedStatesNewHires.DueDate(ShippedPayrollRules.NewHireRules(), state, new DateOnly(2026, 11, 16)));

    [Fact]
    public void EveryState_NamesAnOfficialDocumentOfTheRegister()
    {
        using var register = JsonDocument.Parse(File.ReadAllText(Path.Combine(ShippedTaxRules.Root(), "tests", "fixtures", "tax", "sources.json")));
        var sources = register.RootElement.GetProperty("sources").EnumerateArray().Select(source => source.GetProperty("id").GetString()).ToHashSet(StringComparer.Ordinal);

        var rules = ShippedPayrollRules.NewHireRules();

        Assert.Equal(13, rules.Count);
        Assert.All(rules, rule => Assert.True(sources.Contains(rule.Source), rule.Jurisdiction + " " + rule.Source));
        Assert.Equal(rules.Count, rules.Select(rule => rule.Jurisdiction).Distinct().Count());
    }

    [Fact]
    public async Task TheList_HasTheHiresWithTheirState_AndKeepsWhatWasReported()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        var employerId = await SeedAsync(harness);

        // Act
        var before = await ListAsync(harness, employerId);

        await harness.RunAsync(async services =>
        {
            var service = services.GetRequiredService<INewHireService>();
            var hire = (await service.ListHiredAsync(await EmployerAsync(services, employerId), new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30))).Hires.Single();

            await service.MarkReportedAsync(hire, new DateOnly(2026, 11, 20), " NER-9 ", CalendarTestHarness.User("filer"));
        });

        var after = await ListAsync(harness, employerId);
        var earlier = await harness.RunAsync(async services => await services.GetRequiredService<INewHireService>().ListHiredAsync(await EmployerAsync(services, employerId), new DateOnly(2026, 1, 1), new DateOnly(2026, 10, 31)), commit: false);

        // Assert
        var hire = Assert.Single(before.Hires);

        Assert.Equal(("Lee Park", new DateOnly(2026, 11, 16), "US-CA", new DateOnly(2026, 12, 6)), (hire.Name, hire.HiredOn, hire.Jurisdiction, hire.DueDate));
        Assert.Null(hire.Report);
        Assert.Equal((new DateOnly(2026, 11, 20), "NER-9"), (after.Hires[0].Report.ReportedOn, after.Hires[0].Report.Reference));
        Assert.Empty(earlier.Hires);
    }

    [Fact]
    public async Task WithNoPlaceOfWork_TheStateIsTheOneOfTheEmployersAccounts_OrWhereThePersonLives()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        var employerId = await SeedAsync(harness);

        string[] workplaces = [];

        async Task<string> StateAsync(string home, params string[] accounts)
        {
            await harness.RunAsync(async services =>
            {
                var employer = await EmployerAsync(services, employerId);

                employer.WorkJurisdictions = [.. workplaces];
                employer.Registrations = [.. accounts.Select(account => new EmployerTaxRegistration { Jurisdiction = account })];
                await services.GetRequiredService<IEmployerManager>().UpdateAsync(employer);

                var profiles = services.GetRequiredService<IPayProfileManager>();
                var profile = (await profiles.ListByEmployersAsync([employerId])).Single();

                profile.HomeAddress = new CrestApps.OrchardCore.Addresses.Models.Address { Country = "US", Region = home };
                await profiles.UpdateAsync(profile);
            });

            return Assert.Single((await ListAsync(harness, employerId)).Hires).Jurisdiction;
        }

        // Act and assert
        Assert.Equal("US-CA", await StateAsync("NV", "US", "US-CA"));
        Assert.Equal("US-NY", await StateAsync("NY", "US", "US-CA", "US-NY"));
        Assert.Null(await StateAsync("NV", "US", "US-CA", "US-NY"));
        Assert.Null(await StateAsync("CA", "US"));

        // A place of work in "US" names no state either.
        workplaces = ["US"];
        Assert.Equal("US-NY", await StateAsync("NY", "US-CA", "US-NY"));
    }

    [Fact]
    public async Task AMarkTakenBack_StaysInTheHistory_AndTheObserversAreTold()
    {
        // Arrange
        var told = new List<PayrollActivity>();
        var observer = new Mock<IPayrollActivityObserver>();

        observer.Setup(candidate => candidate.DoneAsync(It.IsAny<PayrollActivity>(), It.IsAny<CancellationToken>())).Callback<PayrollActivity, CancellationToken>((activity, _) => told.Add(activity)).Returns(Task.CompletedTask);

        await using var harness = await CreateHarnessAsync(services => services.AddSingleton(observer.Object));
        var employerId = await SeedAsync(harness);

        Task MarkAsync(DateOnly? day, string reference, string user)
            => harness.RunAsync(async services =>
            {
                var service = services.GetRequiredService<INewHireService>();
                var hire = (await service.ListHiredAsync(await EmployerAsync(services, employerId), new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30))).Hires.Single();

                await service.MarkReportedAsync(hire, day, reference, CalendarTestHarness.User(user));
            });

        // Act
        await MarkAsync(new DateOnly(2026, 11, 20), new string('9', 300), "filer");
        await MarkAsync(null, null, "other");

        // Assert
        var reports = await harness.RunAsync(async services => (await services.GetRequiredService<IPayProfileManager>().ListByEmployersAsync([employerId])).Single().NewHireReports, commit: false);
        var report = Assert.Single(reports);

        Assert.Equal(("filer", "other", NewHireReport.LongestReference), (report.ReportedBy, report.RemovedBy, report.Reference.Length));
        Assert.NotNull(report.RemovedUtc);
        Assert.Null(Assert.Single((await ListAsync(harness, employerId)).Hires).Report);
        Assert.Equal([(PayrollActivityKind.NewHireReported, "filer"), (PayrollActivityKind.NewHireReportRemoved, "other")], told.Select(activity => (activity.Kind, activity.Actor)));
    }

    [Fact]
    public async Task TheTaxId_IsShownOnlyToPeopleWhoMaySeeTaxIds()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        var employerId = await SeedAsync(harness);
        var filer = CalendarTestHarness.User("filer", PayrollPermissions.ManagePayrollFilings.Name);
        var trusted = CalendarTestHarness.User("trusted", PayrollPermissions.ManagePayrollFilings.Name, PayrollPermissions.ViewTaxIds.Name);
        var elsewhere = CalendarTestHarness.User("elsewhere", PayrollPermissionTemplates.For(PayrollPermissions.ManagePayrollFilings, "fabrikam").Name);

        // Act
        var (hidden, shown, refused, report, trustedReport) = await harness.RunAsync(async services =>
        {
            var profile = (await services.GetRequiredService<IPayProfileManager>().ListByEmployersAsync([employerId])).Single();

            return (
                await Controller(services, filer).Details(employerId, profile.ItemId, new DateOnly(2026, 11, 16)),
                await Controller(services, trusted).Details(employerId, profile.ItemId, new DateOnly(2026, 11, 16)),
                await Controller(services, elsewhere).Details(employerId, profile.ItemId, new DateOnly(2026, 11, 16)),
                await ReportAsync(services, filer),
                await ReportAsync(services, trusted));
        }, commit: false);

        // Assert
        var hiddenModel = Assert.IsType<NewHireDetailsViewModel>(Assert.IsType<ViewResult>(hidden).Model);
        var shownModel = Assert.IsType<NewHireDetailsViewModel>(Assert.IsType<ViewResult>(shown).Model);

        Assert.Equal((null, false), (hiddenModel.TaxIdHint, hiddenModel.CanRevealTaxId));
        Assert.Equal(("6789", true), (shownModel.TaxIdHint, shownModel.CanRevealTaxId));
        Assert.IsType<ForbidResult>(refused);
        Assert.Equal(string.Empty, report[4]);
        Assert.Equal("6789", trustedReport[4]);
        Assert.Equal("US-CA", report[5]);
    }

    private static async Task<IReadOnlyList<string>> ReportAsync(IServiceProvider services, ClaimsPrincipal user)
    {
        var reader = new PayrollReportReader(services.GetRequiredService<IPayrollScopeService>(), services.GetRequiredService<PayStatementStore>(), services.GetRequiredService<PayRunStore>(), services.GetRequiredService<EmployerStore>(), new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = user } });
        var document = await new NewHiresReport(services.GetRequiredService<INewHireService>(), services.GetRequiredService<IEmployerManager>(), reader, services.GetRequiredService<ILocalClock>(), new CrestApps.OrchardCore.Tests.Telephony.Doubles.PassThroughStringLocalizer<NewHiresReport>())
            .RunAsync(new ReportContext(new ReportFilter()), TestContext.Current.CancellationToken);

        return [.. document.Sections.Single().Rows.Single().Cells];
    }

    private static NewHiresController Controller(IServiceProvider services, ClaimsPrincipal user)
    {
        var controller = new NewHiresController(
            services.GetRequiredService<INewHireService>(),
            services.GetRequiredService<IEmployerManager>(),
            services.GetRequiredService<IPayrollScopeService>(),
            null,
            [],
            services.GetRequiredService<ILocalClock>(),
            Mock.Of<global::OrchardCore.DisplayManagement.Notify.INotifier>(),
            new CrestApps.OrchardCore.Tests.Telephony.Doubles.PassThroughHtmlLocalizer<NewHiresController>(),
            new CrestApps.OrchardCore.Tests.Telephony.Doubles.PassThroughStringLocalizer<NewHiresController>());

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = user,
                RequestServices = new ServiceCollection()
                    .AddSingleton(Mock.Of<Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataDictionaryFactory>())
                    .AddSingleton<Microsoft.AspNetCore.Mvc.ModelBinding.IModelMetadataProvider, Microsoft.AspNetCore.Mvc.ModelBinding.EmptyModelMetadataProvider>()
                    .BuildServiceProvider(),
            },
        };

        return controller;
    }

    private static IReadOnlyList<(DateOnly HiredOn, DateOnly? LeftOn)> Find(DateOnly? hireDate, params StaffHistoryEntry[] history)
        => UnitedStatesNewHires.FindHires(ShippedPayrollRules.NewHireRules(), new StaffMember { HireDate = hireDate }, history, utc => DateOnly.FromDateTime(utc.AddHours(-5)));

    private static StaffHistoryEntry Entry(string field, string from, string to, DateTime changedUtc)
        => new() { Field = field, From = from, To = to, ChangedUtc = changedUtc };

    private static Task<NewHireList> ListAsync(CalendarTestHarness harness, string employerId)
        => harness.RunAsync(async services => await services.GetRequiredService<INewHireService>().ListHiredAsync(await EmployerAsync(services, employerId), new DateOnly(2026, 11, 1), new DateOnly(2026, 12, 20)), commit: false);

    private static Task<Employer> EmployerAsync(IServiceProvider services, string id)
        => services.GetRequiredService<IEmployerManager>().FindByIdAsync(id).AsTask();

    // Lee, hired by Contoso on 16 November to work in California.
    private static async Task<string> SeedAsync(CalendarTestHarness harness)
    {
        var setup = await PayRunTests.SetUpAsync(harness, employerSetup: employer => employer.WorkJurisdictions = ["US-CA"]);

        await harness.RunAsync(async services =>
        {
            var staff = services.GetRequiredService<IStaffMemberManager>();
            var lee = await staff.FindByIdAsync(setup.StaffMemberId);

            lee.HireDate = new DateOnly(2026, 11, 16);
            await staff.UpdateAsync(lee);

            var profiles = services.GetRequiredService<IPayProfileManager>();
            var profile = (await profiles.ListByEmployersAsync([setup.EmployerId])).Single();

            await services.GetRequiredService<IPayProfileService>().SetTaxIdAsync(profile, "123456789");
            await profiles.UpdateAsync(profile);
        });

        return setup.EmployerId;
    }

    private static Task<CalendarTestHarness> CreateHarnessAsync(Action<IServiceCollection> configure = null)
    {
        var history = new Mock<IStaffHistoryService>();

        history.Setup(service => service.ListAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);

        return PayrollFilingsTests.CreateHarnessAsync(services =>
        {
            services.AddSingleton(history.Object);
            configure?.Invoke(services);
        });
    }
}
