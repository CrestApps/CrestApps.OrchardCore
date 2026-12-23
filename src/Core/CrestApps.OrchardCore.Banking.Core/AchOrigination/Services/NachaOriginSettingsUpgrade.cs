using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.DirectDeposit;
using CrestApps.OrchardCore.Banking.Models;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;

/// <summary>
/// Turns the bank file settings kept on a bank account into an originator profile. The profile is added and the settings
/// removed in one unit of work, so stopping part way changes nothing and running again finds only what is left.
/// </summary>
public sealed class NachaOriginSettingsUpgrade
{
    private readonly INamedCatalogManager<AchOriginatorProfile> _profiles;

    // Profiles added in this unit of work: the catalog does not list them until it is saved.
    private readonly Dictionary<string, AchOriginatorProfile> _added = new(StringComparer.Ordinal);

    /// <summary>
    /// Initializes a new instance of the <see cref="NachaOriginSettingsUpgrade"/> class.
    /// </summary>
    /// <param name="profiles">The profiles.</param>
    public NachaOriginSettingsUpgrade(INamedCatalogManager<AchOriginatorProfile> profiles)
    {
        _profiles = profiles;
    }

    /// <summary>
    /// Returns whether an account still carries bank file settings.
    /// </summary>
    /// <param name="account">The account.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public static bool IsNeeded(BankAccount account)
    {
        ArgumentNullException.ThrowIfNull(account);

        return account.TryGet<NachaOriginSettings>(out _);
    }

    /// <summary>
    /// Lists the profiles, those added in this unit of work included.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The profiles.</returns>
    public async Task<IReadOnlyList<AchOriginatorProfile>> ListProfilesAsync(CancellationToken cancellationToken = default)
    {
        var profiles = (await _profiles.GetAllAsync(cancellationToken)).ToList();

        profiles.AddRange(_added.Values.Where(added => profiles.All(profile => profile.ItemId != added.ItemId)));

        return profiles;
    }

    /// <summary>
    /// Moves the settings of an account to a profile. An account that already has a profile keeps it as it is, and the
    /// caller saves the account.
    /// </summary>
    /// <param name="account">The account.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> when the account changed.</returns>
    public async Task<bool> ConvertAsync(BankAccount account, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(account);

        if (!account.TryGet<NachaOriginSettings>(out var settings))
        {
            return false;
        }

        if (string.IsNullOrEmpty(account.ItemId))
        {
            account.ItemId = UniqueId.GenerateId();
        }

        var existing = await ListProfilesAsync(cancellationToken);

        if (HasValues(settings) && account.Owner.IsEmpty && existing.All(profile => profile.BankAccountId != account.ItemId))
        {
            var profile = await _profiles.NewAsync(cancellationToken: cancellationToken);

            profile.Name = NameFor(account, existing);
            profile.BankAccountId = account.ItemId;
            profile.IsEnabled = settings.Enabled;
            profile.ImmediateDestination = settings.ImmediateDestination;
            profile.ImmediateDestinationName = settings.ImmediateDestinationName;
            profile.ImmediateOrigin = settings.ImmediateOrigin;
            profile.ImmediateOriginName = settings.ImmediateOriginName;
            profile.CompanyName = settings.CompanyName;
            profile.CompanyIdentification = settings.CompanyIdentification;
            profile.CompanyEntryDescription = settings.CompanyEntryDescription;
            profile.IncludeOffset = settings.IncludeOffset;

            await _profiles.CreateAsync(profile, cancellationToken);

            _added[account.ItemId] = profile;
        }

        account.Remove<NachaOriginSettings>();

        return true;
    }

    private static bool HasValues(NachaOriginSettings settings)
        => settings.Enabled
            || !string.IsNullOrWhiteSpace(settings.ImmediateOrigin)
            || !string.IsNullOrWhiteSpace(settings.CompanyIdentification)
            || !string.IsNullOrWhiteSpace(settings.CompanyName);

    private static string NameFor(BankAccount account, IReadOnlyList<AchOriginatorProfile> existing)
    {
        var name = string.IsNullOrWhiteSpace(account.Name) ? account.ItemId : account.Name.Trim();
        var candidate = name;

        for (var copy = 2; existing.Any(profile => string.Equals(profile.Name, candidate, StringComparison.OrdinalIgnoreCase)); copy++)
        {
            candidate = $"{name} ({copy})";
        }

        return candidate;
    }
}
