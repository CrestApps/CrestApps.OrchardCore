namespace CrestApps.OrchardCore.Subscriptions.Migrations;

/// <summary>
/// Kept in the site settings, next to the onboarding settings: whether <see cref="OnboardingSettingsStep"/> already decided
/// about them, which it does once in a store's life.
/// </summary>
internal sealed class OnboardingSettingsUpgrade
{
    /// <summary>
    /// Gets or sets whether the upgrade decided about the onboarding settings.
    /// </summary>
    public bool Done { get; set; }
}
