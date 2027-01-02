using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation;
using CrestApps.OrchardCore.Taxation.Core.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Admin;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// A payroll filing as a document of e-filing: the manual channel keeps its file and the agency's answer, an accepted
/// filing is filed with its confirmation number, a test files nothing, and a state's combined return has the withholding
/// of pay once.
/// </summary>
public sealed class PayrollEFilingTests
{
    private static readonly ClaimsPrincipal _filer = CalendarTestHarness.User("filer", PayrollPermissions.ManagePayrollFilings.Name);

    [Fact]
    public async Task AFilingFiledByHand_KeepsItsFileAndAnswer_AndIsFiledOnceTheAgencyAcceptsIt()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync(new DateTime(2027, 1, 20, 12, 0, 0, DateTimeKind.Utc));
        var filingId = await PrepareAsync(harness, "12-3456789");

        // Act
        var submitted = await harness.RunAsync(async services =>
        {
            var eFiling = services.GetRequiredService<IEFilingService>();
            var target = await eFiling.FindTargetAsync(PayrollConstants.FilingEFileTargetType, filingId);

            Assert.Equal("~/Admin/payroll/filings/" + filingId, target.Url);

            return await eFiling.SubmitAsync(target, PayrollFilingJsonEFileFormat.FormatName, ManualEFileTransport.TransportName, _filer);
        });
        var waiting = await StatusAsync(harness, filingId);
        var answered = await harness.RunAsync(async services => await services.GetRequiredService<IEFilingService>().RecordAnswerAsync(
            await services.GetRequiredService<IEFileSubmissionManager>().FindByIdAsync(submitted.Submission.ItemId), accepted: true, "EFTPS-77", new DateOnly(2027, 1, 19), null, _filer));
        var filing = await FindAsync(harness, filingId);

        // Assert
        Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));
        Assert.Equal((EFileSubmissionStatus.Submitted, "US-941-2026-Q4.json"), (submitted.Submission.Status, submitted.Submission.FileName));
        Assert.Equal(PayrollFilingStatus.Draft, waiting);
        Assert.True(answered.Succeeded, string.Join(" ", answered.Errors));
        Assert.Equal((PayrollFilingStatus.Filed, new DateOnly(2027, 1, 19), "EFTPS-77"), (filing.Status, filing.FiledOn, filing.Reference));
    }

    [Fact]
    public async Task ATestSubmission_FilesNothing()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync(new DateTime(2027, 1, 20, 12, 0, 0, DateTimeKind.Utc), services => services.AddEFileTransport<TestGateway>());
        var filingId = await PrepareAsync(harness, "12-3456789");

        // Act
        var result = await harness.RunAsync(async services =>
        {
            var eFiling = services.GetRequiredService<IEFilingService>();

            return await eFiling.SubmitAsync(new EFileSubmissionRequest
            {
                Target = await eFiling.FindTargetAsync(PayrollConstants.FilingEFileTargetType, filingId),
                Format = PayrollFilingJsonEFileFormat.FormatName,
                Transport = TestGateway.TransportName,
                IsTest = true,
            }, _filer);
        });

        // Assert
        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        Assert.Equal((EFileSubmissionStatus.Accepted, true), (result.Submission.Status, result.Submission.IsTest));
        Assert.Equal(PayrollFilingStatus.Draft, await StatusAsync(harness, filingId));
    }

    [Fact]
    public async Task AFiling_WaitsForTheEndOfItsPeriod_AndIsForThePeopleWhoFileForTheEmployer()
    {
        // Arrange: 20 December, before the quarter is over.
        await using var harness = await CreateHarnessAsync(new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc));
        var filingId = await PrepareAsync(harness, "12-3456789");

        // Act
        var (reason, mine, others) = await harness.RunAsync(async services =>
        {
            var provider = services.GetServices<IEFileTargetProvider>().Single(item => item.TargetType == PayrollConstants.FilingEFileTargetType);
            var target = await provider.FindAsync(filingId);

            return (
                target.NotFileableReason,
                await provider.CanFileAsync(CalendarTestHarness.User("clerk", PayrollPermissionTemplates.For(PayrollPermissions.ManagePayrollFilings, ((PayrollFiling)target.Document).EmployerId).Name), target),
                await provider.CanFileAsync(CalendarTestHarness.User("other", PayrollPermissionTemplates.For(PayrollPermissions.ManagePayrollFilings, "fabrikam").Name), target));
        }, commit: false);

        // Assert
        Assert.StartsWith("The period ends on", reason, StringComparison.Ordinal);
        Assert.True(mine);
        Assert.False(others);
    }

    [Fact]
    public async Task TheFile_HasTheBoxesAndTheAccount_AndNobodysData()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync(new DateTime(2027, 1, 20, 12, 0, 0, DateTimeKind.Utc));
        var filingId = await PrepareAsync(harness, "12-3456789", UnitedStatesTaxForms.FormW2, 0);
        var withoutAccount = await PrepareAsync(harness, null, UnitedStatesTaxForms.Form941, 4);

        // Act
        var (file, refused) = await harness.RunAsync(async services =>
        {
            var eFiling = services.GetRequiredService<IEFilingService>();
            var format = services.GetServices<IEFileFormat>().Single(item => item.Name == PayrollFilingJsonEFileFormat.FormatName);
            var problems = (await format.WriteAsync(await eFiling.FindTargetAsync(PayrollConstants.FilingEFileTargetType, withoutAccount), new EFileSubmission())).Problems;
            var employers = services.GetRequiredService<IEmployerManager>();
            var employer = (await employers.GetAllAsync()).Single();

            employer.Registrations[0].AccountId = "12-3456789";
            await employers.UpdateAsync(employer);

            return (Encoding.UTF8.GetString((await format.WriteAsync(await eFiling.FindTargetAsync(PayrollConstants.FilingEFileTargetType, filingId), new EFileSubmission())).Content), problems);
        });
        using var json = JsonDocument.Parse(file);

        // Assert
        Assert.Equal(("12-3456789", 1, 7500m), (json.RootElement.GetProperty("AccountId").GetString(), json.RootElement.GetProperty("People").GetInt32(), json.RootElement.GetProperty("Boxes").GetProperty("1").GetDecimal()));
        Assert.DoesNotContain("Lee", file, StringComparison.Ordinal);
        Assert.DoesNotContain("6789\"", file.Replace("12-3456789", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Equal(["The employer has no account ID for US: add the one the agency gave to its tax registrations."], refused);
    }

    [Fact]
    public async Task ACombinedReturn_HasTheStatesWithholdingOnce_AndOnlyForTheRegistrationThatReportsIt()
    {
        // Arrange: 100 of Michigan's own tax on 2,000 and 20 of a city's tax the state collects, in November; December's
        // pay and another state's tax stay out.
        await using var harness = await CreateHarnessAsync(new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc));
        var (setup, _) = await PayrollFilingsTests.SeedAsync(harness);

        await harness.RunAsync(async services =>
        {
            var employers = services.GetRequiredService<IEmployerManager>();
            var employer = await employers.FindByIdAsync(setup.EmployerId);

            // The state's withholding and unemployment accounts: two registrations, one combined return.
            employer.Registrations.Add(new EmployerTaxRegistration { Jurisdiction = "US-MI", AccountId = "MI-1", Categories = [IncomeTaxCategories.IncomeTax], CombinedReturnRegistrationId = "mi-sales" });
            employer.Registrations.Add(new EmployerTaxRegistration { Jurisdiction = "US-MI", AccountId = "MI-2", Categories = [IncomeTaxCategories.Unemployment], CombinedReturnRegistrationId = "mi-sales" });
            await employers.UpdateAsync(employer);

            var statements = services.GetRequiredService<PayStatementStore>();

            static PayStatementLine Tax(string jurisdiction, decimal taxable, decimal amount, string remittedTo = null)
                => new() { Type = PayLineType.Tax, TaxCode = jurisdiction + "-SIT", TaxCategory = IncomeTaxCategories.IncomeTax, Jurisdiction = jurisdiction, RemittedTo = remittedTo, Payer = PayLinePayer.Employee, TaxableWages = taxable, Amount = amount };

            foreach (var (id, payDate) in new[] { ("statement00000000000000003", new DateOnly(2026, 11, 25)), ("statement00000000000000004", new DateOnly(2026, 12, 9)) })
            {
                await statements.CreateAsync(new PayStatement
                {
                    ItemId = id,
                    Number = id,
                    EmployerId = setup.EmployerId,
                    StaffMemberId = setup.StaffMemberId,
                    PayDate = payDate,
                    PeriodStart = payDate.AddDays(-20),
                    PeriodEnd = payDate.AddDays(-7),
                    Status = PayStatementStatus.Paid,
                    Currency = "USD",
                    Gross = 2000,
                    Lines = [Tax("US-MI", 2000, 100), Tax("US-MI-TOWN", 2000, 20, "US-MI"), Tax("US-OH", 2000, 50)],
                });
            }
        });

        // Act
        var (combined, other) = await harness.RunAsync(async services => (
            await LinesAsync(services, "mi-sales"),
            await LinesAsync(services, "oh-sales")), commit: false);

        // Assert
        var line = Assert.Single(combined);

        Assert.Equal((TaxReturnLineKinds.Withholding, 2000m, 120m), (line.Kind, line.Amount, line.TaxAmount));
        Assert.Empty(other);
    }

    private static async Task<IList<TaxReturnLine>> LinesAsync(IServiceProvider services, string registrationId)
    {
        var context = new TaxReturnDataContext
        {
            Registration = new MerchantTaxRegistration { ItemId = registrationId, JurisdictionId = "us-mi" },
            Return = new TaxReturn { Currency = "USD" },
            Period = new TaxReturnPeriod(TaxFilingFrequencies.Monthly, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)),
        };

        var jurisdictions = new CrestApps.OrchardCore.Tests.Doubles.InMemoryNamedCatalog<TaxJurisdiction>();

        jurisdictions.Entries.Add(new TaxJurisdiction { ItemId = "us-mi", Name = "Michigan", Code = "US-MI", Level = JurisdictionLevel.State });

        await ActivatorUtilities.CreateInstance<PayrollTaxReturnDataProvider>(services, jurisdictions, new CrestApps.OrchardCore.Tests.Telephony.Doubles.PassThroughStringLocalizer<PayrollTaxReturnDataProvider>()).ContributeAsync(context);

        return context.Lines;
    }

    private static async Task<string> PrepareAsync(CalendarTestHarness harness, string accountId, string form = UnitedStatesTaxForms.Form941, int quarter = 4)
    {
        var seeded = await harness.RunAsync(async services => (await services.GetRequiredService<IEmployerManager>().GetAllAsync()).FirstOrDefault()?.ItemId, commit: false)
            ?? (await PayrollFilingsTests.SeedAsync(harness)).Setup.EmployerId;

        return await harness.RunAsync(async services =>
        {
            var employers = services.GetRequiredService<IEmployerManager>();
            var employer = await employers.FindByIdAsync(seeded);

            employer.Registrations[0].AccountId = accountId;
            await employers.UpdateAsync(employer);

            return (await services.GetRequiredService<IPayrollFilingService>().PrepareAsync(employer, form, 2026, quarter, _filer)).Filing.ItemId;
        });
    }

    private static Task<PayrollFiling> FindAsync(CalendarTestHarness harness, string id)
        => harness.RunAsync(services => services.GetRequiredService<IPayrollFilingManager>().FindByIdAsync(id).AsTask(), commit: false);

    private static async Task<PayrollFilingStatus> StatusAsync(CalendarTestHarness harness, string id)
        => (await FindAsync(harness, id)).Status;

    private static Task<CalendarTestHarness> CreateHarnessAsync(DateTime now, Action<IServiceCollection> configure = null)
        => PayrollFilingsTests.CreateHarnessAsync(services =>
        {
            services.AddSingleton<IClock>(new CrestApps.OrchardCore.Tests.Taxation.Fakes.TestClock(now));
            services.AddSingleton<ILocalClock>(new CrestApps.OrchardCore.Tests.Doubles.FixedOffsetLocalClock(() => now, TimeSpan.Zero));
            services.AddTaxReturnsCore();
            services.AddEFilingCore();
            services.AddScoped<ICatalogEntryHandler<EFileSubmission>, EFileSubmissionHandler>();
            services.AddEFileTargetProvider<PayrollFilingEFileTargetProvider>();
            services.AddEFileFormat<PayrollFilingJsonEFileFormat>();
            services.Configure<AdminOptions>(options => options.AdminUrlPrefix = "Admin");
            configure?.Invoke(services);
        });

    // An agency's channel with a test mode, which accepts what it gets.
    private sealed class TestGateway : IEFileTransport
    {
        public const string TransportName = "PayrollTestGateway";

        public string Name
            => TransportName;

        [JsonIgnore]
        public LocalizationSource DisplayName
            => LocalizationSource.Create<TestGateway>("Agency gateway");

        public bool IsManual
            => false;

        public bool SupportsTestSubmissions
            => true;

        public bool CanSend(EFileTarget target, string format)
            => true;

        public Task<EFileTransportResult> SendAsync(EFileSubmission submission, EFilePayload payload, CancellationToken cancellationToken = default)
            => Task.FromResult(new EFileTransportResult { Status = EFileSubmissionStatus.Accepted, ConfirmationNumber = "GW-1", FiledOn = new DateOnly(2027, 1, 20) });

        public Task<EFileTransportResult> CheckAsync(EFileSubmission submission, CancellationToken cancellationToken = default)
            => Task.FromResult(new EFileTransportResult { Status = EFileSubmissionStatus.Submitted });
    }
}
