namespace CrestApps.OrchardCore.TaxBandits.Models;

/// <summary>
/// The keys a call is made with, unprotected. Never log them.
/// </summary>
/// <param name="IsTest">Whether they are the sandbox's.</param>
/// <param name="ClientId">The client id.</param>
/// <param name="ClientSecret">The client secret.</param>
/// <param name="UserToken">The user token.</param>
public sealed record TaxBanditsKeys(bool IsTest, string ClientId, string ClientSecret, string UserToken)
{
    internal Uri SignInAddress
        => new(IsTest ? "https://testoauth.expressauth.net/v2/tbsauth" : "https://oauth.expressauth.net/v2/tbsauth");

    internal Uri BaseAddress
        => new(IsTest ? "https://testapi.taxbandits.com/v1.7.3/" : "https://api.taxbandits.com/v1.7.3/");

    /// <inheritdoc />
    public override string ToString()
        => nameof(TaxBanditsKeys);
}
