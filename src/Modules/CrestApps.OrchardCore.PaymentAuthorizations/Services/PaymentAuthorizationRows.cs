using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.ViewModels;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Services;

/// <summary>
/// Puts authorizations into the words of the pages.
/// </summary>
internal sealed class PaymentAuthorizationRows
{
    private readonly PaymentAuthorizationDescriptions _descriptions;
    private readonly SiteCalendar _calendar;

    public PaymentAuthorizationRows(
        PaymentAuthorizationDescriptions descriptions,
        SiteCalendar calendar)
    {
        _descriptions = descriptions;
        _calendar = calendar;
    }

    /// <summary>
    /// Describes an authorization as it is today.
    /// </summary>
    /// <param name="authorization">The authorization.</param>
    /// <returns>The row.</returns>
    public async Task<PaymentAuthorizationRow> CreateAsync(PaymentAuthorization authorization)
        => new()
        {
            Authorization = authorization,
            Status = authorization.GetStatus(await _calendar.GetTodayAsync()),
            RailName = _descriptions.GetRail(authorization.Rail),
            MaxAmount = _descriptions.GetMaxAmount(authorization.Scope),
            Coverage = _descriptions.GetCoverage(authorization.Scope),
            Description = authorization.Scope.SourceDescription,
            Frequency = _descriptions.GetFrequency(authorization.Scope),
        };
}
