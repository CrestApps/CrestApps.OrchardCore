using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.Eft;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Banking.Core.Services;

/// <summary>
/// Checks Canadian bank numbers: the transit (5) and institution (3) with a dash between them, in either order, or the nine
/// digits a bank file holds, and an account number of 5 to 12 digits. The nine digits are what is kept.
/// </summary>
public sealed class CanadianBankRoutingValidator : IBankRoutingValidator
{
    private const int MinAccountNumberLength = 5;

    /// <inheritdoc />
    public string Country => BankingConstants.Countries.Canada;

    /// <inheritdoc />
    public bool TryNormalizeRoutingNumber(string value, out string normalized)
        => CanadianInstitutionNumbers.TryNormalize(value, out normalized);

    /// <inheritdoc />
    public string DescribeRoutingNumber(string routingNumber, IStringLocalizer S)
        => CanadianInstitutionNumbers.TrySplit(routingNumber, out var institution, out var transit)
            ? S["Institution {0}, transit {1}", institution, transit]
            : null;

    /// <inheritdoc />
    public bool TryNormalizeAccountNumber(string value, out string normalized)
    {
        normalized = BankNumberFormat.Clean(value);

        if (!BankNumberFormat.HasForm(normalized, MinAccountNumberLength, Cpa005Format.AccountNumberLength, digitsOnly: true))
        {
            normalized = null;

            return false;
        }

        return true;
    }
}
