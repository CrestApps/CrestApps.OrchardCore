using CrestApps.OrchardCore.Subscriptions.Core.Services;

namespace CrestApps.OrchardCore.Subscriptions.Migrations;

/// <summary>
/// Kept in the site settings, next to the onboarding settings: which of them <see cref="OnboardingSettingsStep"/> leaves
/// alone, because it turned them on already or an operator changed them.
/// </summary>
internal sealed class OnboardingSettingsUpgrade
{
    /// <summary>
    /// Gets or sets the kinds of address whose setting is decided.
    /// </summary>
    public SoldSiteAddresses Decided { get; set; }
}
