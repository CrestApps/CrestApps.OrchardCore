using System.Security.Cryptography;
using CrestApps.OrchardCore.Payroll.Models;
using Microsoft.AspNetCore.DataProtection;

namespace CrestApps.OrchardCore.Payroll.DataSources;

/// <summary>
/// Carries a person's full tax id from a filing data set (the W-2 wage records, the T4 slips) to the file format that
/// writes the agency's file. The rows hold only an encrypted note of whose number it is: a preview, a CSV or any other
/// file shows ciphertext, and the number is read, and the reading recorded, when an agency's file is written
/// (<see cref="FileTaxIdReader"/>), within a day. A value a pipeline step made up can't be read.
/// </summary>
public static class FileTaxIds
{
    private const string Purpose = "CrestApps.OrchardCore.Payroll.FileTaxIds";

    private const string ReferencePurpose = Purpose + ".Reference";

    private static readonly TimeSpan _lifetime = TimeSpan.FromDays(1);

    /// <summary>
    /// Encrypts a tax id for a file format.
    /// </summary>
    /// <param name="provider">The data protection provider.</param>
    /// <param name="taxId">The full tax id.</param>
    /// <returns>The encrypted value, or <see langword="null"/>.</returns>
    public static string Protect(IDataProtectionProvider provider, string taxId)
    {
        ArgumentNullException.ThrowIfNull(provider);

        return string.IsNullOrEmpty(taxId) ? null : Protector(provider, Purpose).Protect(taxId, _lifetime);
    }

    /// <summary>
    /// Encrypts whose tax id a file format may read. The reader of the data set must be allowed to see it.
    /// </summary>
    /// <param name="provider">The data protection provider.</param>
    /// <param name="profile">The pay profile that has the tax id.</param>
    /// <param name="reason">What it is read for, as the record of the reading says it.</param>
    /// <returns>The encrypted value, or <see langword="null"/> when the profile has none.</returns>
    public static string ProtectReference(IDataProtectionProvider provider, EmployeePayProfile profile, string reason)
    {
        ArgumentNullException.ThrowIfNull(provider);

        return profile?.TaxId?.HasValue == true
            ? Protector(provider, ReferencePurpose).Protect(profile.ItemId + "|" + reason, _lifetime)
            : null;
    }

    /// <summary>
    /// Reads back whose tax id a data set gave.
    /// </summary>
    /// <param name="provider">The data protection provider.</param>
    /// <param name="value">The encrypted value.</param>
    /// <returns>The pay profile and the reason, or nothing when the value isn't such a reference.</returns>
    internal static (string ProfileId, string Reason) ReadReference(IDataProtectionProvider provider, string value)
        => Read(provider, ReferencePurpose, value)?.Split('|', 2) is [var profileId, var reason] ? (profileId, reason) : default;

    /// <summary>
    /// Reads back a tax id a data set encrypted.
    /// </summary>
    /// <param name="provider">The data protection provider.</param>
    /// <param name="value">The encrypted value.</param>
    /// <returns>The tax id, or <see langword="null"/> when the value is empty, expired or not one this site encrypted.</returns>
    public static string Unprotect(IDataProtectionProvider provider, string value)
    {
        ArgumentNullException.ThrowIfNull(provider);

        return Read(provider, Purpose, value);
    }

    private static ITimeLimitedDataProtector Protector(IDataProtectionProvider provider, string purpose)
        => provider.CreateProtector(purpose).ToTimeLimitedDataProtector();

    private static string Read(IDataProtectionProvider provider, string purpose, string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        try
        {
            return Protector(provider, purpose).Unprotect(value);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
