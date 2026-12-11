using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Staff.Services;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Payroll's "Allow changing own pay" setting, applied to the staff Pay card and the <c>setStaffPay</c> AI tool as
/// <see cref="IPayProfileService.MayChangePayOfAsync"/> applies it to the Payroll pages and tools.
/// </summary>
public sealed class PayrollOwnPayPolicy : IStaffOwnPayPolicy
{
    private readonly ISiteService _siteService;

    /// <summary>
    /// Initializes a new instance of the <see cref="PayrollOwnPayPolicy"/> class.
    /// </summary>
    /// <param name="siteService">The site service.</param>
    public PayrollOwnPayPolicy(ISiteService siteService)
    {
        _siteService = siteService;
    }

    /// <inheritdoc/>
    public async Task<bool> AllowsChangingOwnPayAsync(CancellationToken cancellationToken = default)
        => (await _siteService.GetSettingsAsync<PayrollSettings>())?.AllowChangingOwnPay == true;
}
