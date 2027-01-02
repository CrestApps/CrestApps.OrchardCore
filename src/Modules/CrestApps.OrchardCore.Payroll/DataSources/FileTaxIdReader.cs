using System.Globalization;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.AspNetCore.DataProtection;

namespace CrestApps.OrchardCore.Payroll.DataSources;

/// <summary>
/// Reads people's full tax ids while an agency's file is written, so a number is read, and recorded as read, only for a
/// file that needs it.
/// </summary>
public sealed class FileTaxIdReader
{
    private readonly IDataProtectionProvider _dataProtection;
    private readonly IPayProfileManager _profiles;
    private readonly IPayProfileService _profileService;

    /// <summary>
    /// Initializes a new instance of the <see cref="FileTaxIdReader"/> class.
    /// </summary>
    /// <param name="dataProtection">The data protection provider.</param>
    /// <param name="profiles">The pay profiles.</param>
    /// <param name="profileService">Reads a tax id and records that it was read.</param>
    public FileTaxIdReader(IDataProtectionProvider dataProtection, IPayProfileManager profiles, IPayProfileService profileService)
    {
        _dataProtection = dataProtection;
        _profiles = profiles;
        _profileService = profileService;
    }

    /// <summary>
    /// Puts each row's tax id, encrypted, in place of the note of whose it is. A row without such a note is left as it is.
    /// </summary>
    /// <param name="rows">The rows.</param>
    /// <param name="field">The field that holds the note.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    public async Task ReadAsync(IEnumerable<Dictionary<string, object>> rows, string field, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rows);

        // A person with several rows, such as a slip for each province, is read once.
        var read = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var row in rows)
        {
            if (!row.TryGetValue(field, out var value)
                || FileTaxIds.ReadReference(_dataProtection, Convert.ToString(value, CultureInfo.InvariantCulture)) is not { ProfileId: { Length: > 0 } profileId } reference)
            {
                continue;
            }

            if (!read.TryGetValue(profileId, out var taxId))
            {
                taxId = await _profiles.FindByIdAsync(profileId, cancellationToken) is { } profile
                    ? FileTaxIds.Protect(_dataProtection, await _profileService.RevealTaxIdAsync(profile, reference.Reason, cancellationToken))
                    : null;
                read[profileId] = taxId;
            }

            row[field] = taxId;
        }
    }
}
