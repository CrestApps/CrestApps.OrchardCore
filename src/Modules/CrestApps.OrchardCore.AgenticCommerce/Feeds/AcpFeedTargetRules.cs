using CrestApps.OrchardCore.Core.Http;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Products.Core;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.AgenticCommerce.Feeds;

/// <summary>
/// The rules of an ACP feed API target, for the Agent feeds settings page and the AI tools alike: an https address the
/// site may reach, a two-letter country, a known currency, and a key before the target can be on. A key is only ever
/// entered on the page: a row with no key keeps the one stored.
/// </summary>
public sealed class AcpFeedTargetRules
{
    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly IHostEnvironment _hostEnvironment;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AcpFeedTargetRules"/> class.
    /// </summary>
    /// <param name="dataProtectionProvider">The tenant's data protection, for the key.</param>
    /// <param name="hostEnvironment">The host environment: development allows local addresses.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AcpFeedTargetRules(
        IDataProtectionProvider dataProtectionProvider,
        IHostEnvironment hostEnvironment,
        IStringLocalizer<AcpFeedTargetRules> stringLocalizer)
    {
        _dataProtectionProvider = dataProtectionProvider;
        _hostEnvironment = hostEnvironment;
        S = stringLocalizer;
    }

    /// <summary>
    /// Copies a target's row onto the target and checks it.
    /// </summary>
    /// <param name="target">The stored target, or a new one.</param>
    /// <param name="row">The row's values; a blank key keeps the stored one.</param>
    /// <returns>The problems, as the row's field names and messages.</returns>
    public IReadOnlyList<(string Field, string Message)> Apply(AcpFeedTarget target, AcpFeedTargetViewModel row)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(row);

        var errors = new List<(string, string)>();
        var baseUrl = Clean(row.BaseUrl);

        if (!EgressNetwork.IsAllowedUrl(baseUrl, _hostEnvironment.IsDevelopment()))
        {
            errors.Add((nameof(AcpFeedTargetViewModel.BaseUrl), S["Enter the feed API's https address, such as https://api.example.com/acp."]));
        }

        target.Name = Clean(row.Name) ?? baseUrl;
        target.BaseUrl = baseUrl;
        target.BearerToken = _dataProtectionProvider.ApplySecret(AgentFeedSettings.ProtectionPurpose, target.BearerToken, row.BearerToken);
        target.FeedId = Clean(row.FeedId);
        target.TargetCountry = Clean(row.TargetCountry)?.ToUpperInvariant();
        target.Currency = CurrencyCodeUtility.IsValid(row.Currency) ? CurrencyCodeUtility.Normalize(row.Currency) : null;
        target.Enabled = row.Enabled;

        if (target.TargetCountry is { } country && (country.Length != 2 || !country.All(char.IsAsciiLetter)))
        {
            errors.Add((nameof(AcpFeedTargetViewModel.TargetCountry), S["Enter a two-letter country code, such as US."]));
        }

        if (target.Enabled && !ProtectedSettingExtensions.HasSecret(target.BearerToken))
        {
            errors.Add((nameof(AcpFeedTargetViewModel.BearerToken), S["Enter the feed API's key."]));
        }

        return errors;
    }

    private static string Clean(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
