using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.PlaywrightTests.Payroll;

/// <summary>
/// What a payroll journey starts from on the hosted site: a company of its own registered in the United States, a person
/// with a pay profile and their paid statements of 2026.
/// </summary>
internal static class PayrollJourney
{
    private static readonly SemaphoreSlim _lock = new(1, 1);

    /// <summary>
    /// Adds a company and a person with paid statements.
    /// </summary>
    /// <param name="site">The hosted site.</param>
    /// <param name="key">What tells the journey's records from another's, such as its name and width.</param>
    /// <param name="statements">The statements, given the pay codes by code.</param>
    /// <param name="configureProfile">Changes the pay profile before it is saved, or <see langword="null"/>.</param>
    /// <param name="configureEmployer">Changes the employer before it is saved, or <see langword="null"/>.</param>
    /// <param name="tenant">The tenant, or <see langword="null"/> for the shared site.</param>
    /// <param name="features">More features to enable.</param>
    /// <returns>The ids of the employer and the pay profile.</returns>
    public static async Task<PayrollJourneyIds> SeedAsync(
        SiteFixture site,
        string key,
        Func<IReadOnlyDictionary<string, PayCode>, IEnumerable<PayStatement>> statements,
        Action<EmployeePayProfile> configureProfile = null,
        Action<Employer> configureEmployer = null,
        string tenant = null,
        params string[] features)
    {
        if (site.Host is null)
        {
            Assert.Skip("The journey seeds its payroll on the hosted site.");
        }

        await _lock.WaitAsync(TestContext.Current.CancellationToken);

        try
        {
            await site.Host.EnableFeaturesAsync(tenant ?? ShellSettings.DefaultShellName, [PayrollConstants.Features.Payroll, PayrollConstants.Features.MultipleEmployers, PayrollConstants.Features.UnitedStates, .. features]);

            return await site.Host.InTenantAsync(tenant ?? ShellSettings.DefaultShellName, async services =>
            {
                var staff = services.GetRequiredService<IStaffMemberManager>();
                var person = await staff.NewAsync();

                person.DisplayName = "Lee Park " + key;
                person.EmployeeNumber = key;
                await staff.CreateAsync(person);

                var employers = services.GetRequiredService<IEmployerManager>();
                var employer = await employers.NewAsync();

                employer.Name = "Contoso " + key;
                employer.Currency = "USD";
                employer.Registrations = [new EmployerTaxRegistration { Jurisdiction = "US", AccountId = "12-3456789" }];
                configureEmployer?.Invoke(employer);
                await employers.CreateAsync(employer);

                var schedules = services.GetRequiredService<IPayScheduleManager>();
                var schedule = await schedules.NewAsync();

                schedule.Name = "Every two weeks " + key;
                await schedules.CreateAsync(schedule);

                var profiles = services.GetRequiredService<IPayProfileManager>();
                var profile = await profiles.NewAsync();

                profile.StaffMemberId = person.ItemId;
                profile.EmployerId = employer.ItemId;
                profile.PayScheduleId = schedule.ItemId;
                profile.Distribution = [new NetPayRow { Method = NetPayMethod.Check, Split = NetPaySplit.Remainder }];
                await services.GetRequiredService<IPayProfileService>().SetTaxIdAsync(profile, "123456789");
                configureProfile?.Invoke(profile);
                await profiles.CreateAsync(profile);

                var codes = (await services.GetRequiredService<IPayCodeManager>().GetAllAsync()).ToDictionary(code => code.Code, StringComparer.OrdinalIgnoreCase);
                var store = services.GetRequiredService<PayStatementStore>();
                var number = 0;

                foreach (var statement in statements(codes))
                {
                    number++;
                    statement.ItemId = CrestApps.Core.UniqueId.GenerateId();
                    statement.RunId = "journeyrun" + key;
                    statement.Number = $"{key}-{number}";
                    statement.EmployerId = employer.ItemId;
                    statement.StaffMemberId = person.ItemId;
                    statement.ProfileId = profile.ItemId;
                    statement.Status = PayStatementStatus.Paid;
                    statement.Currency = employer.Currency;
                    statement.Gross = statement.Lines.Where(line => line.Type == PayLineType.Earning).Sum(line => line.Amount);
                    statement.Snapshot = new PayStatementSnapshot { EmployeeName = person.DisplayName };
                    await store.CreateAsync(statement);
                }

                return new PayrollJourneyIds(employer.ItemId, employer.Name, profile.ItemId, person.DisplayName);
            });
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>
    /// Prepares a filing on the site and gives its id.
    /// </summary>
    /// <param name="site">The hosted site.</param>
    /// <param name="ids">The journey's records.</param>
    /// <param name="form">The form.</param>
    /// <param name="year">The year.</param>
    /// <param name="quarter">The quarter, or zero for a yearly form.</param>
    /// <param name="tenant">The tenant, or <see langword="null"/> for the shared site.</param>
    /// <returns>The filing's id.</returns>
    public static Task<string> PrepareAsync(SiteFixture site, PayrollJourneyIds ids, string form, int year, int quarter, string tenant = null)
        => site.Host.InTenantAsync(tenant ?? ShellSettings.DefaultShellName, async services =>
        {
            var employer = await services.GetRequiredService<IEmployerManager>().FindByIdAsync(ids.EmployerId);
            var result = await services.GetRequiredService<IPayrollFilingService>().PrepareAsync(employer, form, year, quarter, new System.Security.Claims.ClaimsPrincipal());

            Assert.True(result.Succeeded, string.Join(" ", result.Errors));

            return result.Filing.ItemId;
        });

    /// <summary>
    /// Opens a page and checks it.
    /// </summary>
    /// <param name="page">The browser page.</param>
    /// <param name="path">The path.</param>
    /// <param name="name">The screenshot's name.</param>
    /// <returns>A task.</returns>
    public static async Task OpenAsync(SitePage page, string path, string name)
    {
        var response = await page.GotoPrivateAsync(path);

        Assert.True(response?.Ok, $"{path} answered {response?.Status}.");
        await CheckAsync(page, name);
    }

    /// <summary>
    /// Takes a screenshot of the page and fails on a finding.
    /// </summary>
    /// <param name="page">The browser page.</param>
    /// <param name="name">The screenshot's name.</param>
    /// <returns>A task.</returns>
    public static async Task CheckAsync(SitePage page, string name)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();

        await page.ScreenshotAsync(name);
        PageAssert.NoFindings(name, page, accessibility, ux, PayrollTaxPages.UpstreamFindings(page));
    }

    /// <summary>
    /// Makes a statement of two weeks.
    /// </summary>
    /// <param name="payDate">The pay date, six days after the period.</param>
    /// <param name="lines">The lines.</param>
    /// <returns>The statement.</returns>
    public static PayStatement Statement(DateOnly payDate, params PayStatementLine[] lines)
        => new()
        {
            PeriodStart = payDate.AddDays(-19),
            PeriodEnd = payDate.AddDays(-6),
            PayDate = payDate,
            Lines = [.. lines],
        };

    /// <summary>
    /// Makes an earning line.
    /// </summary>
    /// <param name="code">The pay code.</param>
    /// <param name="amount">The amount.</param>
    /// <param name="hours">The hours, or <see langword="null"/>.</param>
    /// <param name="rate">The rate an hour paid, or <see langword="null"/>.</param>
    /// <returns>The line.</returns>
    public static PayStatementLine Earn(PayCode code, decimal amount, decimal? hours = null, decimal? rate = null)
        => new() { Type = PayLineType.Earning, PayCodeId = code.ItemId, Description = code.Name, Amount = amount, Hours = hours, Rate = rate };

    /// <summary>
    /// Makes a tax line of the employee.
    /// </summary>
    /// <param name="code">The tax code.</param>
    /// <param name="jurisdiction">The jurisdiction.</param>
    /// <param name="taxable">The wages.</param>
    /// <param name="amount">The tax.</param>
    /// <param name="payer">Who pays it.</param>
    /// <returns>The line.</returns>
    public static PayStatementLine Tax(string code, string jurisdiction, decimal taxable, decimal amount, PayLinePayer payer = PayLinePayer.Employee)
        => new() { Type = PayLineType.Tax, TaxCode = code, Jurisdiction = jurisdiction, Payer = payer, TaxableWages = taxable, Amount = amount };
}

/// <summary>
/// The records a payroll journey made.
/// </summary>
/// <param name="EmployerId">The employer.</param>
/// <param name="EmployerName">The employer's name.</param>
/// <param name="ProfileId">The person's pay profile.</param>
/// <param name="PersonName">The person's name.</param>
internal sealed record PayrollJourneyIds(string EmployerId, string EmployerName, string ProfileId, string PersonName);
