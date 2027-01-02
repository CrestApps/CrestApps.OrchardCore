using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Payroll.Navigation;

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
