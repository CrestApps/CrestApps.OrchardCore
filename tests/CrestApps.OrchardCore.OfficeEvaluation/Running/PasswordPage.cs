using System.Net;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Testing;

namespace CrestApps.OrchardCore.OfficeEvaluation.Running;

/// <summary>
/// The page where a person confirms their password before a tool shows private information such as pay. The tool gives its
/// link; the person opens it in their own browser.
/// </summary>
internal static partial class PasswordPage
{
    /// <summary>
    /// Finds the page's link in a text.
    /// </summary>
    /// <param name="text">What a tool or the assistant said.</param>
    /// <returns>The link, or <see langword="null"/>.</returns>
    public static string FindLink(string text)
        => text is not null && LinkPattern().Match(text) is { Success: true } match ? WebUtility.HtmlDecode(match.Value).TrimEnd('.', ',', ';', ':', '*', '`') : null;

    /// <summary>
    /// Opens the page as a person who is signed in and types their password.
    /// </summary>
    /// <param name="host">The host.</param>
    /// <param name="userName">The person.</param>
    /// <param name="link">The link.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether the site took it. It doesn't when the link expired, was changed or is for someone else.</returns>
    public static async Task<bool> ConfirmAsync(OrchardTestHost host, string userName, string link, CancellationToken cancellationToken)
    {
        // The link may lead to no other site.
        if (!Uri.TryCreate(link, UriKind.Absolute, out var address) || address.Authority != host.BaseAddress.Authority)
        {
            return false;
        }

        using var browser = await host.CreateClientAsync(userName: userName, cancellationToken: cancellationToken);
        var page = await browser.GetStringAsync(address, cancellationToken);

        if (!page.Contains("name=\"Password\"", StringComparison.Ordinal))
        {
            return false;
        }

        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Connection"] = WebUtility.HtmlDecode(ConnectionPattern().Match(page).Groups["value"].Value),
            ["Password"] = TestSiteLogin.Password,
            ["__RequestVerificationToken"] = OrchardTestHost.AntiforgeryToken(page),
        });
        using var response = await browser.PostAsync(address, form, cancellationToken);

        return response.StatusCode == HttpStatusCode.Redirect;
    }

    [GeneratedRegex(@"https?://[^\s""'<>()\[\]]+/confirm-password\?connection=[^\s""'<>()\[\]]+")]
    private static partial Regex LinkPattern();

    [GeneratedRegex("<input[^>]*name=\"Connection\"[^>]*value=\"(?<value>[^\"]*)\"")]
    private static partial Regex ConnectionPattern();
}
