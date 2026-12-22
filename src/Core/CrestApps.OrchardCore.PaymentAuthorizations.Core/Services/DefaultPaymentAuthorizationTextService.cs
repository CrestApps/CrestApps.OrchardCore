using System.Globalization;
using CrestApps.Core;
using CrestApps.OrchardCore.Core.Liquid;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Services;
using CrestApps.OrchardCore.Signatures;
using Fluid;
using Fluid.Values;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Entities;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;

/// <summary>
/// Writes authorization texts from the site's Liquid templates, as plain text.
/// </summary>
public sealed class DefaultPaymentAuthorizationTextService : IPaymentAuthorizationTextService
{
    private readonly PaymentAuthorizationRailOptions _rails;
    private readonly ISiteService _siteService;
    private readonly ILocalClock _localClock;
    private readonly PaymentAuthorizationDescriptions _descriptions;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultPaymentAuthorizationTextService"/> class.
    /// </summary>
    public DefaultPaymentAuthorizationTextService(
        IOptions<PaymentAuthorizationRailOptions> rails,
        ISiteService siteService,
        ILocalClock localClock,
        PaymentAuthorizationDescriptions descriptions,
        IStringLocalizer<DefaultPaymentAuthorizationTextService> stringLocalizer)
    {
        _rails = rails.Value;
        _siteService = siteService;
        _localClock = localClock;
        _descriptions = descriptions;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<PaymentAuthorizationText> RenderAsync(PaymentAuthorization authorization)
    {
        ArgumentNullException.ThrowIfNull(authorization);

        if (string.IsNullOrEmpty(authorization.Rail) || !_rails.Rails.TryGetValue(authorization.Rail, out var rail))
        {
            return null;
        }

        var site = await _siteService.GetSiteSettingsAsync();
        var settings = site.GetOrCreate<PaymentAuthorizationSettings>();
        var own = settings.Templates?.TryGetValue(rail.Key, out var template) == true && !string.IsNullOrWhiteSpace(template?.Text)
            ? template
            : null;

        // Written as text, never as HTML, and shown as text too, so nothing in a name can become markup.
        var text = await RestrictedLiquid.RenderAsync(
            own?.Text ?? rail.DefaultText,
            Values(authorization, settings, site.SiteName),
            NullEncoder.Default,
            await RestrictedLiquidContexts.CreateAsync(_localClock));

        text = Normalize(text);

        if (string.IsNullOrEmpty(text) || text.Length > SignaturesConstants.MaxDocumentLength)
        {
            return null;
        }

        return new PaymentAuthorizationText(
            S["Payment authorization: {0}", _descriptions.GetRail(rail.Key)].Value,
            text,
            own is null
                ? "default-" + rail.DefaultTextVersion.ToString(CultureInfo.InvariantCulture)
                : own.Version.ToString(CultureInfo.InvariantCulture));
    }

    /// <inheritdoc/>
    public bool TryValidate(string text, out string error)
    {
        error = null;

        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        if (text.Length > PaymentAuthorizationTemplates.MaxLength)
        {
            error = S["The text can't be longer than {0} characters.", PaymentAuthorizationTemplates.MaxLength].Value;

            return false;
        }

        return RestrictedLiquid.TryValidate(text, out error);
    }

    /// <inheritdoc/>
    public bool SetTemplate(PaymentAuthorizationSettings settings, string rail, string text)
        => PaymentAuthorizationTemplates.Set(settings, rail, Normalize(text));

    private Dictionary<string, FluidValue> Values(PaymentAuthorization authorization, PaymentAuthorizationSettings settings, string siteName)
    {
        var details = authorization.TryGet<BankDebitAuthorizationDetails>(out var found) ? found : null;
        var scope = authorization.Scope;

        return new Dictionary<string, FluidValue>(StringComparer.Ordinal)
        {
            ["Payer"] = LiquidModelValues.Create(new { Name = authorization.PayerName ?? string.Empty }),
            ["Signer"] = LiquidModelValues.Create(new { Name = authorization.SignerName ?? string.Empty }),
            ["Company"] = LiquidModelValues.Create(new { Name = string.IsNullOrWhiteSpace(settings.CompanyName) ? siteName ?? string.Empty : settings.CompanyName }),
            ["Method"] = LiquidModelValues.Create(new { Label = authorization.MethodLabel ?? string.Empty, Last4 = authorization.Last4 ?? string.Empty }),
            ["MaxAmount"] = StringValue.Create(CurrencyFormat.WithCode(scope.MaxAmount, scope.Currency)),
            ["Currency"] = StringValue.Create(scope.Currency ?? string.Empty),
            ["Frequency"] = StringValue.Create(_descriptions.GetFrequency(scope)),
            ["Covers"] = StringValue.Create(_descriptions.GetCoverage(scope)),

            // Dates without a time, written here: the date filters would move them to another time zone.
            ["StartDate"] = StringValue.Create(scope.StartDate.ToString("D", CultureInfo.CurrentUICulture)),
            ["EndDate"] = StringValue.Create(scope.EndDate?.ToString("D", CultureInfo.CurrentUICulture) ?? string.Empty),
            ["IsBusiness"] = BooleanValue.Create(details?.HolderType == BankAccountHolderType.Business),
            ["StandardEntryClass"] = StringValue.Create(details?.StandardEntryClass ?? string.Empty),
            ["RevocationInstructions"] = StringValue.Create(string.IsNullOrWhiteSpace(settings.RevocationInstructions)
                ? S["To revoke it, sign in and open your payment authorizations, or contact us before the next payment."]
                : settings.RevocationInstructions),
        };
    }

    private static string Normalize(string text)
        => string.IsNullOrWhiteSpace(text) ? null : text.ReplaceLineEndings("\n").Trim();
}
