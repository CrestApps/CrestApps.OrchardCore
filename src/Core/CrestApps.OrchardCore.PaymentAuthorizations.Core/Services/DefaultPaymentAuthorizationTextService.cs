using System.Globalization;
using CrestApps.Core;
using CrestApps.OrchardCore.Core.Liquid;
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

        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        // Written here and not by the template, so no text can leave out or misstate what the payer allows.
        text = string.Concat(text, "\n\n", WriteTerms(authorization, rail.Key));

        if (text.Length > SignaturesConstants.MaxDocumentLength)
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

        // What someone typed is put on one line, so it can't start a line of its own.
        return new Dictionary<string, FluidValue>(StringComparer.Ordinal)
        {
            ["Payer"] = LiquidModelValues.Create(new { Name = PlainText.OneLine(authorization.PayerName) ?? string.Empty }),
            ["Signer"] = LiquidModelValues.Create(new { Name = PlainText.OneLine(authorization.SignerName) ?? string.Empty }),
            ["Company"] = LiquidModelValues.Create(new { Name = string.IsNullOrWhiteSpace(settings.CompanyName) ? siteName ?? string.Empty : settings.CompanyName }),
            ["Method"] = LiquidModelValues.Create(new { Label = PlainText.OneLine(authorization.MethodLabel) ?? string.Empty, Last4 = authorization.Last4 ?? string.Empty }),
            ["MaxAmount"] = StringValue.Create(_descriptions.GetMaxAmount(scope)),
            ["Currency"] = StringValue.Create(scope.Currency ?? string.Empty),
            ["Frequency"] = StringValue.Create(_descriptions.GetFrequency(scope)),
            ["Covers"] = StringValue.Create(PlainText.OneLine(_descriptions.GetCoverage(scope))),
            ["Description"] = StringValue.Create(PlainText.OneLine(scope.SourceDescription) ?? string.Empty),

            // Dates without a time, written here: the date filters would move them to another time zone.
            ["StartDate"] = StringValue.Create(PaymentAuthorizationDescriptions.GetDay(scope.StartDate)),
            ["EndDate"] = StringValue.Create(scope.EndDate is { } end ? PaymentAuthorizationDescriptions.GetDay(end) : string.Empty),
            ["IsBusiness"] = BooleanValue.Create(details?.HolderType == BankAccountHolderType.Business),
            ["StandardEntryClass"] = StringValue.Create(details?.StandardEntryClass ?? string.Empty),
            ["RevocationInstructions"] = StringValue.Create(string.IsNullOrWhiteSpace(settings.RevocationInstructions)
                ? S["To revoke it, sign in and open your payment authorizations, or contact us before the next payment."]
                : settings.RevocationInstructions),
        };
    }

    // One line each, so nothing typed can look like another term.
    private string WriteTerms(PaymentAuthorization authorization, string rail)
    {
        var scope = authorization.Scope;
        var method = PlainText.OneLine(authorization.MethodLabel);
        var lines = new List<string>
        {
            S["What this authorization allows"],
            string.Empty,
            S["Payer: {0}", PlainText.OneLine(authorization.PayerName)],
            string.IsNullOrEmpty(authorization.Last4)
                ? S["Payment method: {0}, {1}", _descriptions.GetRail(rail), method]
                : S["Payment method: {0}, {1}, ending in {2}", _descriptions.GetRail(rail), method, authorization.Last4],
            S["Covers: {0}", PaymentAuthorizationDescriptions.Capitalize(PlainText.OneLine(_descriptions.GetCoverage(scope)))],
        };

        if (scope.SourceScope == PaymentAuthorizationSourceScope.Record)
        {
            lines.Add(S["Reference of the record: {0}", PlainText.OneLine(scope.Source.ToString())]);
        }

        lines.Add(S["Most one payment may take: {0}", _descriptions.GetMaxAmount(scope)]);
        lines.Add(S["How often: {0}", PaymentAuthorizationDescriptions.Capitalize(_descriptions.GetFrequency(scope))]);
        lines.Add(S["First day: {0}", PaymentAuthorizationDescriptions.GetDay(scope.StartDate)]);
        lines.Add(scope.EndDate is { } end
            ? S["Last day: {0}", PaymentAuthorizationDescriptions.GetDay(end)]
            : S["Last day: none, it lasts until it is revoked"]);

        if (PlainText.OneLine(scope.SourceDescription) is { } description)
        {
            lines.Add(S["Description of the payments: {0}", description]);
        }

        lines.Add(string.Empty);
        lines.Add(S["These terms decide which payments are allowed, whatever the rest of this text or the description of the payments says."]);

        return string.Join('\n', lines);
    }

    private static string Normalize(string text)
        => string.IsNullOrWhiteSpace(text) ? null : text.ReplaceLineEndings("\n").Trim();
}
