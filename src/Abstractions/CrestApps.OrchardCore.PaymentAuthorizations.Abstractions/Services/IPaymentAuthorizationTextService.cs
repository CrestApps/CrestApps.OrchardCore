using CrestApps.OrchardCore.PaymentAuthorizations.Models;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Services;

/// <summary>
/// Writes the text a payer signs from the site's template of the rail, and keeps the versions of the templates.
/// </summary>
public interface IPaymentAuthorizationTextService
{
    /// <summary>
    /// Writes the text of an authorization.
    /// </summary>
    /// <param name="authorization">The authorization, with its payer, method and scope.</param>
    /// <returns>The text, or <see langword="null"/> when the rail is unknown or its template can't be written.</returns>
    Task<PaymentAuthorizationText> RenderAsync(PaymentAuthorization authorization);

    /// <summary>
    /// Checks a template before it is saved.
    /// </summary>
    /// <param name="text">The template, in Liquid.</param>
    /// <param name="error">What is wrong with it, for the person who wrote it.</param>
    /// <returns><see langword="true"/> when it can be saved.</returns>
    bool TryValidate(string text, out string error);

    /// <summary>
    /// Sets the site's text of a rail in settings, and raises its version when the text differs. Authorizations already
    /// requested or granted keep the text they have.
    /// </summary>
    /// <param name="settings">The settings to change. The caller saves them.</param>
    /// <param name="rail">The key of the rail.</param>
    /// <param name="text">The template, or empty for the built-in draft.</param>
    /// <returns>Whether the text changed.</returns>
    bool SetTemplate(PaymentAuthorizationSettings settings, string rail, string text);
}
