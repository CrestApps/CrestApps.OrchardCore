using CrestApps.OrchardCore.Banking.AchOrigination.Models;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Reports;

/// <summary>
/// What one originator sent one way in a period and what of it came back.
/// </summary>
/// <param name="Profile">The originator.</param>
/// <param name="IsDebit">Whether these are the debits, which the limits are for, or the credits.</param>
/// <param name="Sent">The entries sent.</param>
/// <param name="Returned">Those the bank returned.</param>
/// <param name="Unauthorized">Those returned as unauthorized.</param>
/// <param name="Administrative">Those returned for an administrative reason, such as a closed account.</param>
internal sealed record AchReturnRates(AchOriginatorProfile Profile, bool IsDebit, int Sent, int Returned, int Unauthorized, int Administrative)
{
    public decimal UnauthorizedRate => Rate(Unauthorized);

    public decimal AdministrativeRate => Rate(Administrative);

    public decimal OverallRate => Rate(Returned);

    public bool IsOverUnauthorized => IsDebit && UnauthorizedRate * 100 > Profile.UnauthorizedReturnRateLimit;

    public bool IsOverAdministrative => IsDebit && AdministrativeRate * 100 > Profile.AdministrativeReturnRateLimit;

    public bool IsOverOverall => IsDebit && OverallRate * 100 > Profile.OverallReturnRateLimit;

    public bool IsOverAnyLimit => IsOverUnauthorized || IsOverAdministrative || IsOverOverall;

    private decimal Rate(int count)
        => Sent == 0 ? 0 : (decimal)count / Sent;
}
