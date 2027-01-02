using System.Text.RegularExpressions;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Services;
using CrestApps.OrchardCore.PhoneNumbers;
using Microsoft.Extensions.Localization;
using OrchardCore.Settings;
using OrchardCore.Sms;

namespace CrestApps.OrchardCore.OutboundRules.Core.Texts;

/// <summary>
/// What every path that texts people does with the outbound rules: it asks for the text, adds what the rules want the
/// text to say, and keeps what came of it.
/// </summary>
public sealed partial class OutboundTexts
{
    private readonly IOutboundRulesGate _gate;
    private readonly IOutboundAttemptReporter _attempts;
    private readonly IOutboundObligationReporter _obligations;
    private readonly IOutboundDecisionDescriber _describer;
    private readonly IPhoneNumberService _phoneNumbers;
    private readonly ISiteService _siteService;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundTexts"/> class.
    /// </summary>
    /// <param name="gate">Decides about the text.</param>
    /// <param name="attempts">Keeps what the provider said.</param>
    /// <param name="obligations">Keeps which duties the text met.</param>
    /// <param name="describer">Puts a refusal into words.</param>
    /// <param name="phoneNumbers">Reads the numbers.</param>
    /// <param name="siteService">Gives the sender's name.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public OutboundTexts(
        IOutboundRulesGate gate,
        IOutboundAttemptReporter attempts,
        IOutboundObligationReporter obligations,
        IOutboundDecisionDescriber describer,
        IPhoneNumberService phoneNumbers,
        ISiteService siteService,
        IStringLocalizer<OutboundTexts> stringLocalizer)
    {
        _gate = gate;
        _attempts = attempts;
        _obligations = obligations;
        _describer = describer;
        _phoneNumbers = phoneNumbers;
        _siteService = siteService;
        S = stringLocalizer;
    }

    /// <summary>
    /// Asks whether the text may be sent now. Ask right before it is sent, because the permit lasts a moment.
    /// </summary>
    /// <param name="request">Why and for whom the text is sent. The numbers are taken from the text.</param>
    /// <param name="message">The text. It isn't changed.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    public async Task<OutboundTextPermission> AuthorizeAsync(
        OutboundContactRequest request,
        SmsMessage message,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(message);

        var confirmation = await _gate.AuthorizeAsync(
            request with
            {
                Destination = ReadNumber(message.To),
                CallerId = ReadNumber(message.From),
            },
            cancellationToken: cancellationToken);

        if (!confirmation.IsAllowed)
        {
            return new OutboundTextPermission
            {
                Decision = confirmation.Decision,
                Reason = await _describer.DescribeAsync(confirmation.Decision, cancellationToken),
            };
        }

        return new OutboundTextPermission
        {
            Decision = confirmation.Decision,
            Permit = confirmation.Permit,
            Message = new SmsMessage
            {
                To = message.To,
                From = message.From,
                Body = await ComposeAsync(confirmation.Permit, message.Body),
            },
        };
    }

    /// <summary>
    /// Keeps what the provider said about a text that had a permit, and which duties it met.
    /// </summary>
    /// <param name="permission">The permission the text was sent with.</param>
    /// <param name="isAccepted">Whether the provider accepted the text.</param>
    /// <param name="providerReference">The provider's id of the text.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    public async Task ReportAsync(
        OutboundTextPermission permission,
        bool isAccepted,
        string providerReference = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(permission);

        if (permission.Permit is not OutboundPermit permit)
        {
            return;
        }

        await _attempts.ReportAsync(
            permit,
            isAccepted ? OutboundAttemptState.Accepted : OutboundAttemptState.NotAccepted,
            providerReference,
            cancellationToken);

        if (!isAccepted)
        {
            return;
        }

        if (permit.Requires(OutboundObligationKinds.NameSender) && await NamesSenderAsync(permission.Message?.Body))
        {
            await _obligations.ReportDoneAsync(permit.AttemptKey, OutboundObligationKinds.NameSender, cancellationToken);
        }

        if (permit.Requires(OutboundObligationKinds.OptOutLine) && SaysHowToStop(permission.Message?.Body))
        {
            await _obligations.ReportDoneAsync(permit.AttemptKey, OutboundObligationKinds.OptOutLine, cancellationToken);
        }
    }

    /// <summary>
    /// Reads a number as a person or a provider wrote it.
    /// </summary>
    /// <param name="value">The number.</param>
    /// <returns>The number, or the default value when it isn't an international one.</returns>
    public PhoneNumber ReadNumber(string value)
    {
        var trimmed = value?.Trim();

        if (PhoneNumber.TryFromE164(trimmed, out var number))
        {
            return number;
        }

        return !string.IsNullOrEmpty(trimmed) &&
            _phoneNumbers.TryFormatToE164(trimmed, null, out var e164) &&
            PhoneNumber.TryFromE164(e164, out number)
                ? number
                : default;
    }

    private async Task<string> ComposeAsync(OutboundPermit permit, string body)
    {
        body ??= string.Empty;

        if (permit.Requires(OutboundObligationKinds.NameSender) && !await NamesSenderAsync(body))
        {
            var siteName = await GetSiteNameAsync();

            if (!string.IsNullOrEmpty(siteName))
            {
                body = $"{siteName}: {body}";
            }
        }

        // Kept on a line of its own, so it isn't read as part of a link the text ends with.
        return permit.Requires(OutboundObligationKinds.OptOutLine) && !SaysHowToStop(body)
            ? $"{body.TrimEnd()}\n{S["Reply STOP to opt out."].Value}"
            : body;
    }

    private async Task<bool> NamesSenderAsync(string body)
    {
        var siteName = await GetSiteNameAsync();

        return !string.IsNullOrEmpty(siteName) && body?.Contains(siteName, StringComparison.OrdinalIgnoreCase) == true;
    }

    private async Task<string> GetSiteNameAsync()
        => (await _siteService.GetSiteSettingsAsync())?.SiteName?.Trim();

    private bool SaysHowToStop(string body)
        => !string.IsNullOrEmpty(body) &&
            (HowToStop().IsMatch(body) || body.Contains(S["Reply STOP to opt out."].Value, StringComparison.OrdinalIgnoreCase));

    // "Reply STOP", "Text STOP to end" and their Spanish and French forms. "Stop by our store" says nothing of the kind.
    [GeneratedRegex(
        @"\b(reply|respond|text|txt|send|responda|responde|env[ií]e|env[ií]a|r[eé]pondez|envoyez|textez)\b[^.!?\r\n]{0,15}\b(stop|stopall|unsubscribe|alto|parar|arr[eê]t)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HowToStop();
}
