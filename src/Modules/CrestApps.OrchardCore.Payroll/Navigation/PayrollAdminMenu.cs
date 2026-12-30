using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Payroll.Navigation;

/// <summary>
/// Adds Payroll &gt; Management to the admin menu: pay schedules and pay codes.
/// </summary>
public sealed class PaySetupAdminMenu : AdminNavigationProvider
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="PaySetupAdminMenu"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public PaySetupAdminMenu(IStringLocalizer<PaySetupAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder.Add(S["Payroll"], S["Payroll"].PrefixPosition("6"), payroll => payroll
            .Id("payroll")
            .AddClass("payroll")
            .AddClass("icon-class-fa-solid")
            .AddClass("icon-class-fa-money-check-dollar")
            .Add(S["Management"], S["Management"].PrefixPosition("90"), management => management
                .Id("payrollManagement")
                .Add(S["Pay schedules"], S["Pay schedules"].PrefixPosition("10"), schedules => schedules
                    .Id("paySchedules")
                    .Action("Index", "PaySchedules", PayrollConstants.Features.Payroll)
                    .Permission(PayrollPermissions.ManagePaySetup)
                    .LocalNav())
                .Add(S["Pay codes"], S["Pay codes"].PrefixPosition("20"), codes => codes
                    .Id("payCodes")
                    .Action("Index", "PayCodes", PayrollConstants.Features.Payroll)
                    .Permission(PayrollPermissions.ManagePaySetup)
                    .LocalNav())));

        return ValueTask.CompletedTask;
    }
}

/// <summary>
/// Payroll &gt; Pay Runs, Liabilities and Filings, and Management &gt; Company (or Employers, with Multiple Employers
/// on), each shown only to users who hold its permission for at least one employer (globally or for that employer), and
/// the payroll settings.
/// </summary>
public sealed class PayrollAdminMenu : AdminNavigationProvider
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IPayrollScopeService _scope;
    private readonly PayrollEmployerOptions _employerOptions;

    internal readonly IStringLocalizer S;

    public PayrollAdminMenu(
        IHttpContextAccessor httpContextAccessor,
        IPayrollScopeService scope,
        IOptions<PayrollEmployerOptions> employerOptions,
        IStringLocalizer<PayrollAdminMenu> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _scope = scope;
        _employerOptions = employerOptions.Value;
        S = stringLocalizer;
    }

    protected override async ValueTask BuildAsync(NavigationBuilder builder)
    {
        // The pages follow permissions per employer, which a menu permission can't express: ask the payroll scope.
        var user = _httpContextAccessor.HttpContext?.User;
        var runs = await AnyAsync(user, PayrollPermissions.ViewPayRuns);
        var employers = await AnyAsync(user, PayrollPermissions.ManagePayrollSettings);
        var filings = await AnyAsync(user, PayrollPermissions.ManagePayrollFilings);

        // A person's pay setup is on their staff profile (Staff > All Staff), not in a Payroll list of its own.
        if (runs || employers || filings)
        {
            builder.Add(S["Payroll"], S["Payroll"].PrefixPosition("6"), payroll =>
            {
                payroll.Id("payroll").AddClass("payroll").AddClass("icon-class-fa-solid").AddClass("icon-class-fa-money-check-dollar");

                if (runs)
                {
                    payroll.Add(S["Pay runs"], S["Pay runs"].PrefixPosition("10"), item => item
                        .Id("payrollPayRuns")
                        .Action("Index", "PayRuns", PayrollConstants.Features.Payroll)
                        .LocalNav());
                }

                if (filings)
                {
                    payroll.Add(S["Liabilities and filings"], S["Liabilities and filings"].PrefixPosition("40"), group => group
                        .Id("payrollFilings")
                        .Add(S["Liabilities"], S["Liabilities"].PrefixPosition("10"), item => item
                            .Id("payrollLiabilities")
                            .Action("Liabilities", "PayrollFilings", PayrollConstants.Features.Payroll)
                            .LocalNav())
                        .Add(S["Missing taxes"], S["Missing taxes"].PrefixPosition("15"), item => item
                            .Id("payrollMissingTaxes")
                            .Action("Index", "MissingTaxes", PayrollConstants.Features.Payroll)
                            .LocalNav())
                        .Add(S["Filings"], S["Filings"].PrefixPosition("20"), item => item
                            .Id("payrollFilingsList")
                            .Action("Index", "PayrollFilings", PayrollConstants.Features.Payroll)
                            .LocalNav())
                        .Add(S["Year end"], S["Year end"].PrefixPosition("30"), item => item
                            .Id("payrollYearEnd")
                            .Action("YearEnd", "PayrollFilings", PayrollConstants.Features.Payroll)
                            .LocalNav())
                        .Add(S["New hires"], S["New hires"].PrefixPosition("40"), item => item
                            .Id("payrollNewHires")
                            .Action("Index", "NewHires", PayrollConstants.Features.Payroll)
                            .LocalNav()));
                }

                if (employers)
                {
                    // The company's own payroll edits the company; Multiple Employers lists every employer instead.
                    payroll.Add(S["Management"], S["Management"].PrefixPosition("90"), management =>
                    {
                        management.Id("payrollManagement");

                        if (_employerOptions.MultipleEmployers)
                        {
                            management.Add(S["Employers"], S["Employers"].PrefixPosition("5"), item => item
                                .Id("payrollEmployers")
                                .Action("Index", "Employers", PayrollConstants.Features.Payroll)
                                .LocalNav());
                        }
                        else
                        {
                            management.Add(S["Company"], S["Company"].PrefixPosition("5"), item => item
                                .Id("payrollCompany")
                                .Action("Index", "Company", PayrollConstants.Features.Payroll)
                                .LocalNav());
                        }
                    });
                }
            });
        }

        builder.Add(S["Settings"], settings => settings
            .Add(S["Payroll"], S["Payroll"].PrefixPosition(), payroll => payroll
                .Id("payrollSettings")
                .Action("Index", "Admin", new Microsoft.AspNetCore.Routing.RouteValueDictionary { { "area", "OrchardCore.Settings" }, { "groupId", PayrollConstants.SettingsGroupId } })
                .Permission(PayrollPermissions.ManagePayrollSettings)
                .LocalNav()));
    }

    private async Task<bool> AnyAsync(System.Security.Claims.ClaimsPrincipal user, global::OrchardCore.Security.Permissions.Permission permission)
        => user?.Identity?.IsAuthenticated == true && !(await _scope.GetScopeAsync(user, permission)).IsEmpty;
}

/// <summary>
/// Adds Payroll &gt; Garnishments for a user who manages the garnishments of some employer.
/// </summary>
public sealed class GarnishmentsAdminMenu : AdminNavigationProvider
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IPayrollScopeService _scope;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="GarnishmentsAdminMenu"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="scope">The payroll scope.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public GarnishmentsAdminMenu(IHttpContextAccessor httpContextAccessor, IPayrollScopeService scope, IStringLocalizer<GarnishmentsAdminMenu> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _scope = scope;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    protected override async ValueTask BuildAsync(NavigationBuilder builder)
    {
        // Shown to a user who manages the garnishments of some employer.
        if (_httpContextAccessor.HttpContext?.User is not { } user || (await _scope.GetScopeAsync(user, PayrollPermissions.ManageGarnishments)).IsEmpty)
        {
            return;
        }

        builder.Add(S["Payroll"], S["Payroll"].PrefixPosition("6"), payroll => payroll
            .Id("payroll")
            .AddClass("payroll")
            .AddClass("icon-class-fa-solid")
            .AddClass("icon-class-fa-money-check-dollar")
            .Add(S["Garnishments"], S["Garnishments"].PrefixPosition("30"), item => item
                .Id("payrollGarnishments")
                .Action("Index", "Garnishments", PayrollConstants.Features.Payroll)
                .LocalNav()));
    }
}

/// <summary>
/// Adds Payroll &gt; Liabilities and filings &gt; Records of employment for a user who manages the filings of some
/// employer, and Management &gt; File schemas.
/// </summary>
public sealed class CanadaPayrollAdminMenu : AdminNavigationProvider
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IPayrollScopeService _scope;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="CanadaPayrollAdminMenu"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="scope">The payroll scope.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public CanadaPayrollAdminMenu(IHttpContextAccessor httpContextAccessor, IPayrollScopeService scope, IStringLocalizer<CanadaPayrollAdminMenu> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _scope = scope;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    protected override async ValueTask BuildAsync(NavigationBuilder builder)
    {
        var filings = _httpContextAccessor.HttpContext?.User is { } user && !(await _scope.GetScopeAsync(user, PayrollPermissions.ManagePayrollFilings)).IsEmpty;

        builder.Add(S["Payroll"], S["Payroll"].PrefixPosition("6"), payroll =>
        {
            payroll.Id("payroll").AddClass("payroll").AddClass("icon-class-fa-solid").AddClass("icon-class-fa-money-check-dollar");

            if (filings)
            {
                payroll.Add(S["Liabilities and filings"], S["Liabilities and filings"].PrefixPosition("40"), group => group
                    .Id("payrollFilings")
                    .Add(S["Records of employment"], S["Records of employment"].PrefixPosition("25"), item => item
                        .Id("payrollRecordsOfEmployment")
                        .Action("Index", "RecordsOfEmployment", PayrollConstants.Features.Payroll)
                        .LocalNav()));
            }

            payroll.Add(S["Management"], S["Management"].PrefixPosition("90"), management => management
                .Id("payrollManagement")
                .Add(S["File schemas"], S["File schemas"].PrefixPosition("80"), item => item
                    .Id("payrollFileSchemas")
                    .Action("Index", "AgencyXmlSchemas", PayrollConstants.Features.Payroll)
                    .Permission(PayrollPermissions.ManagePayrollSettings)
                    .LocalNav()));
        });
    }
}
