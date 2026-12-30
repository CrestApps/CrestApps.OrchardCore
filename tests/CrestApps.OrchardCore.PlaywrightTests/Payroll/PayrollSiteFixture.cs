using CrestApps.Core;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.PlaywrightTests.Payroll;

/// <summary>
/// A tenant of its own with United States Payroll Filings, and Contoso, a company registered with the IRS that pays every
/// two weeks. Each test class gets one, so the rules and pay of one journey change no other journey's pages.
/// </summary>
public sealed class PayrollSiteFixture : IAsyncLifetime
{
    private readonly SiteFixture _site;
    private Uri _address;

    /// <summary>
    /// Initializes a new instance of the <see cref="PayrollSiteFixture"/> class.
    /// </summary>
    /// <param name="site">The shared site, for its host and browser.</param>
    public PayrollSiteFixture(SiteFixture site)
    {
        _site = site;
    }

    /// <summary>
    /// Gets the tenant's name.
    /// </summary>
    public string Tenant { get; private set; }

    /// <summary>
    /// Gets the company.
    /// </summary>
    public string EmployerId { get; private set; }

    /// <summary>
    /// Gets the company's pay schedule.
    /// </summary>
    public string PayScheduleId { get; private set; }

    /// <summary>
    /// Gets the site's day.
    /// </summary>
    public DateOnly Today { get; private set; }

    /// <inheritdoc />
    public async ValueTask InitializeAsync()
    {
        if (_site.SkipReason is not null || _site.Host is null)
        {
            return;
        }

        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, "OrchardCore.Recipes", PayrollConstants.Features.UnitedStates);

        Tenant = tenant.Name;
        _address = tenant.BaseAddress;

        await InTenantAsync(async services =>
        {
            Today = DateOnly.FromDateTime((await services.GetRequiredService<ILocalClock>().GetLocalNowAsync()).DateTime);

            var employers = services.GetRequiredService<IEmployerManager>();
            var employer = await employers.NewAsync();

            employer.Name = "Contoso";
            employer.Currency = "USD";
            employer.Registrations = [new EmployerTaxRegistration { Jurisdiction = "US", AccountId = "12-3456789" }];
            await employers.CreateAsync(employer);

            var schedules = services.GetRequiredService<IPayScheduleManager>();
            var schedule = await schedules.NewAsync();

            schedule.Name = "Every two weeks";
            await schedules.CreateAsync(schedule);

            EmployerId = employer.ItemId;
            PayScheduleId = schedule.ItemId;
        });
        await InTenantAsync(services => services.GetRequiredService<IPayrollCompanyService>().SetCompanyAsync(EmployerId));
    }

    /// <summary>
    /// Opens a page of the tenant, signed in.
    /// </summary>
    /// <param name="viewportName">The viewport.</param>
    /// <returns>The page.</returns>
    public async Task<SitePage> OpenAsync(string viewportName)
    {
        if (_site.SkipReason is null && _site.Host is null)
        {
            Assert.Skip("The test makes its records on the hosted site.");
        }

        // The address is not set when the tests are skipped, and the shared fixture skips before it is read.
        var page = await _site.OpenAsync(_address ?? _site.SiteUrl, Viewport.Named(viewportName));

        await page.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);

        return page;
    }

    /// <summary>
    /// Works with the tenant's services.
    /// </summary>
    /// <param name="operation">What to do.</param>
    /// <returns>A task.</returns>
    public Task InTenantAsync(Func<IServiceProvider, Task> operation)
        => _site.Host.InTenantAsync(Tenant, operation);

    /// <summary>
    /// Works with the tenant's services.
    /// </summary>
    /// <typeparam name="T">The result.</typeparam>
    /// <param name="operation">What to do.</param>
    /// <returns>The result.</returns>
    public Task<T> InTenantAsync<T>(Func<IServiceProvider, Task<T>> operation)
        => _site.Host.InTenantAsync(Tenant, operation);

    /// <summary>
    /// Adds a person the company pays.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>The pay profile.</returns>
    public Task<EmployeePayProfile> AddPersonAsync(string name)
        => InTenantAsync(async services =>
        {
            var staff = services.GetRequiredService<IStaffMemberManager>();
            var person = await staff.NewAsync();

            person.DisplayName = name;
            person.Put(new StaffPayRates { Rates = [new StaffPayRate { EffectiveFrom = new DateOnly(2020, 1, 1), HourlyRate = 25 }] });
            await staff.CreateAsync(person);

            var profiles = services.GetRequiredService<IPayProfileManager>();
            var profile = await profiles.NewAsync();

            profile.StaffMemberId = person.ItemId;
            profile.EmployerId = EmployerId;
            profile.PayScheduleId = PayScheduleId;
            profile.Distribution = [new NetPayRow { Method = NetPayMethod.Check, Split = NetPaySplit.Remainder }];
            profile.Elections = [new TaxElection { Jurisdiction = "US", EffectiveFrom = new DateOnly(2020, 1, 1) }];
            await services.GetRequiredService<IPayProfileService>().SetTaxIdAsync(profile, "123456789");
            await profiles.CreateAsync(profile);

            return profile;
        });

    /// <summary>
    /// Adds a final pay statement of a person.
    /// </summary>
    /// <param name="profile">The person's pay profile.</param>
    /// <param name="name">The name it prints.</param>
    /// <param name="payDate">The pay date.</param>
    /// <param name="gross">The pay.</param>
    /// <param name="taxes">The taxes, or none.</param>
    /// <returns>The statement's id.</returns>
    public Task<string> AddStatementAsync(EmployeePayProfile profile, string name, DateOnly payDate, decimal gross, params PayStatementLine[] taxes)
        => InTenantAsync(async services =>
        {
            var statement = new PayStatement
            {
                ItemId = CrestApps.Core.UniqueId.GenerateId(),
                Number = payDate.DayNumber.ToString(System.Globalization.CultureInfo.InvariantCulture),
                EmployerId = EmployerId,
                StaffMemberId = profile.StaffMemberId,
                ProfileId = profile.ItemId,
                PeriodStart = payDate.AddDays(-19),
                PeriodEnd = payDate.AddDays(-6),
                PayDate = payDate,
                Status = PayStatementStatus.Paid,
                Currency = "USD",
                Gross = gross,
                Net = gross - taxes.Where(tax => tax.Payer == PayLinePayer.Employee).Sum(tax => tax.Amount),
                Snapshot = new PayStatementSnapshot { EmployeeName = name },
                Lines = [new PayStatementLine { Type = PayLineType.Earning, Description = "Regular pay", PayCodeId = (await services.GetRequiredService<IPayCodeManager>().FindByCodeAsync("REG"))?.ItemId, Amount = gross }, .. taxes],
            };

            await services.GetRequiredService<PayStatementStore>().CreateAsync(statement);

            return statement.ItemId;
        });

    /// <inheritdoc />
    public ValueTask DisposeAsync()
        => ValueTask.CompletedTask;
}
