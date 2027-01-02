using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// A person a form is for, with the full tax id, which only goes into the call to TaxBandits.
/// </summary>
/// <param name="Profile">The pay profile, or <see langword="null"/> when it is gone.</param>
/// <param name="TaxId">The full tax id as typed, or <see langword="null"/>.</param>
public sealed record TaxBanditsRecipient(EmployeePayProfile Profile, string TaxId)
{
    /// <summary>
    /// Gets a value indicating whether a tax id is on file but can't be read on this site.
    /// </summary>
    public bool IsUnreadable
        => TaxId is null && Profile?.TaxId is { HasValue: true };

    /// <inheritdoc />
    public override string ToString()
        => nameof(TaxBanditsRecipient);
}
