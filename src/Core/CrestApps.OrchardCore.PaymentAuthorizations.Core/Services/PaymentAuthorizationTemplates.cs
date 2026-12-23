using CrestApps.OrchardCore.PaymentAuthorizations.Models;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;

/// <summary>
/// Keeps the versions of the site's authorization texts.
/// </summary>
internal static class PaymentAuthorizationTemplates
{
    /// <summary>
    /// The longest template.
    /// </summary>
    public const int MaxLength = 50_000;

    /// <summary>
    /// Sets the text of a rail and raises its version when it differs. The version stays when a text is removed, so a
    /// text written later never gets a version that was used before.
    /// </summary>
    /// <param name="settings">The settings.</param>
    /// <param name="rail">The rail.</param>
    /// <param name="text">The text, or <see langword="null"/> for the built-in draft.</param>
    /// <returns>Whether the text changed.</returns>
    public static bool Set(PaymentAuthorizationSettings settings, string rail, string text)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentException.ThrowIfNullOrWhiteSpace(rail);

        settings.Templates ??= new Dictionary<string, PaymentAuthorizationTemplate>(StringComparer.Ordinal);

        var current = settings.Templates.TryGetValue(rail, out var found) ? found : null;

        if (string.Equals(current?.Text, text, StringComparison.Ordinal))
        {
            return false;
        }

        settings.Templates[rail] = new PaymentAuthorizationTemplate
        {
            Text = text,
            Version = text is null ? current?.Version ?? 0 : (current?.Version ?? 0) + 1,
        };

        return true;
    }
}
