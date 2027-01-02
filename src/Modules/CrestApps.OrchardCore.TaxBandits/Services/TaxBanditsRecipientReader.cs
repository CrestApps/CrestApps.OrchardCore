using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// Reads the people a form is for. Each full tax id is read once for a submission, and the read is recorded like every
/// other one.
/// </summary>
public sealed class TaxBanditsRecipientReader
{
    private readonly IPayProfileManager _profiles;
    private readonly IPayProfileService _profileService;
    private readonly Dictionary<string, TaxBanditsRecipient> _read = new(StringComparer.Ordinal);

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TaxBanditsRecipientReader"/> class.
    /// </summary>
    /// <param name="profiles">The pay profiles.</param>
    /// <param name="profileService">Reads a tax id and records that it was read.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TaxBanditsRecipientReader(IPayProfileManager profiles, IPayProfileService profileService, IStringLocalizer<TaxBanditsRecipientReader> stringLocalizer)
    {
        _profiles = profiles;
        _profileService = profileService;
        S = stringLocalizer;
    }

    /// <summary>
    /// Reads a person.
    /// </summary>
    /// <param name="profileId">The pay profile's id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The person.</returns>
    public async Task<TaxBanditsRecipient> GetAsync(string profileId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(profileId))
        {
            return new TaxBanditsRecipient(null, null);
        }

        if (!_read.TryGetValue(profileId, out var recipient))
        {
            var profile = await _profiles.FindByIdAsync(profileId, cancellationToken);

            recipient = new TaxBanditsRecipient(profile, profile is null ? null : await _profileService.RevealTaxIdAsync(profile, S["Filed through TaxBandits"], cancellationToken));
            _read[profileId] = recipient;
        }

        return recipient;
    }
}
