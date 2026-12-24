using System.Globalization;
using System.Text.Json;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Dispatch.Core;
using CrestApps.OrchardCore.Dispatch.Models;
using CrestApps.OrchardCore.Dispatch.Services;
using CrestApps.OrchardCore.PhoneNumbers;
using CrestApps.OrchardCore.WorkOrders.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Localization;
using IClock = OrchardCore.Modules.IClock;

namespace CrestApps.OrchardCore.Dispatch.AI;

/// <summary>
/// Tells a customer when their technician comes, for an AI agent or voice line that talks to customers. It needs no
/// sign-in, so it answers only for a visit's tracking link, or, on a phone call or a text conversation, for the work
/// orders whose contact phone is the number of the customer the conversation is with, read from the conversation and
/// never from the arguments. It gives only the visit's status, arrival window, ETA and the technician's first name. A
/// caller with <see cref="DispatchPermissions.ViewDispatch"/>, who sees every visit on the dispatch board, may name a
/// phone number.
/// </summary>
public sealed class WhereIsMyTechnicianTool : AIFunction
{
    /// <summary>
    /// The tool's name.
    /// </summary>
    public const string ToolName = "dispatchWhereIsMyTechnician";

    private static readonly JsonSerializerOptions _jsonOptions = JsonSerializerOptions.Web;

    private static readonly JsonElement _schema = JsonSerializer.Deserialize<JsonElement>("""
        {
          "type": "object",
          "properties": {
            "phone": { "type": "string", "description": "Leave it out: on a phone call or a text conversation the customer's own number is used. Only staff who view the dispatch board may name a number; a number without its country code is read in the country of the site." },
            "trackingToken": { "type": "string", "description": "The token from the tracking link the customer was sent, instead of a phone number." },
            "workOrderNumber": { "type": "string", "description": "Optional. The work order's number, when the customer has more than one visit." }
          },
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => ToolName;

    /// <inheritdoc />
    public override string Description => "Tells a customer the status of their visit: when the technician is expected (ETA or arrival window) and the technician's first name. On a phone call or a text conversation the customer's own number is used; in a chat, pass the token of the tracking link they were sent.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>
    {
        ["Strict"] = false,
    };

    /// <inheritdoc />
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        var services = arguments.Services;
        var token = Read(arguments, "trackingToken");
        List<ServiceVisit> visits;

        if (token is not null)
        {
            visits = [await services.GetRequiredService<IVisitTrackingLinks>().ReadAsync(token, cancellationToken)];
        }
        else if (await GetCallerPhoneAsync(services, Read(arguments, "phone")) is { } phone)
        {
            visits = await ForPhoneAsync(services, phone, Read(arguments, "workOrderNumber"), cancellationToken);
        }
        else
        {
            return "Ask the customer for the link they were sent to track their visit, and pass the token in it as trackingToken.";
        }

        visits = [.. visits.Where(visit => visit is not null)];

        if (visits.Count == 0)
        {
            return "No upcoming visit was found for this caller. Offer to take a message or pass them to a person.";
        }

        var zone = await FieldServiceLookups.TimeZoneAsync(services);
        var answer = new List<object>();

        foreach (var visit in visits.OrderBy(item => item.StartUtc).Take(3))
        {
            var lead = await services.GetRequiredService<Core.Services.DispatchResources>().FindWorkerAsync(visit.LeadWorkerId, cancellationToken);

            answer.Add(new
            {
                workOrder = visit.WorkOrderNumber,
                job = visit.Summary,
                status = visit.Status.Text(),
                day = visit.StartUtc is { } start ? CalendarTime.ToLocal(start, zone).ToString("dddd d MMMM", System.Globalization.CultureInfo.InvariantCulture) : null,
                arrivalFrom = FieldServiceLookups.Local(visit.ArrivalStartUtc, zone),
                arrivalTo = FieldServiceLookups.Local(visit.ArrivalEndUtc, zone),
                eta = visit.Status == VisitStatus.EnRoute ? FieldServiceLookups.Local(visit.EtaUtc, zone) : null,
                technician = lead?.DisplayName?.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(),
            });
        }

        return JsonSerializer.Serialize(new { visits = answer, timeZone = zone }, _jsonOptions);
    }

    // The phone number to look for, as it was written: the customer's own on a phone call or a text conversation, or the one
    // a dispatcher names. A number the arguments give is never trusted otherwise, so a visitor can't look up someone else's
    // visits.
    private static async Task<string> GetCallerPhoneAsync(IServiceProvider services, string named)
    {
        if (named is not null && await IsDispatcherAsync(services))
        {
            return named;
        }

        return AIConversationScope.Current is { Channel: AIConversationChannels.Phone or AIConversationChannels.Sms } conversation &&
            !string.IsNullOrWhiteSpace(conversation.CustomerAddress)
                ? conversation.CustomerAddress
                : null;
    }

    // The country of the site's default culture, or null when the culture names none, such as "en".
    private static async Task<string> GetSiteRegionCodeAsync(IServiceProvider services)
    {
        var localization = services.GetService<ILocalizationService>();
        var culture = localization is null ? null : await localization.GetDefaultCultureAsync();

        if (string.IsNullOrEmpty(culture))
        {
            return null;
        }

        try
        {
            return new RegionInfo(culture).TwoLetterISORegionName;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static async Task<bool> IsDispatcherAsync(IServiceProvider services)
    {
        // A visitor the phone or SMS channel published stays a visitor, even when a staff member's request started the turn.
        var user = AIToolCallerPrincipal.GetSignedIn(services);

        return user is not null &&
            await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, DispatchPermissions.ViewDispatch);
    }

    // A number in E.164 form, read by the phone number service when there is one. A number written with its country code
    // and spaces, dashes or brackets, such as +1 (555) 010-0123, is the same number without them.
    private static PhoneNumber Parse(IPhoneNumberService phoneNumberService, string value, string regionCode)
    {
        var trimmed = value?.Trim();

        if (string.IsNullOrEmpty(trimmed))
        {
            return default;
        }

        if (PhoneNumber.TryFromE164(trimmed, out var e164) ||
            (phoneNumberService is not null && phoneNumberService.TryParse(trimmed, regionCode, out e164)))
        {
            return e164;
        }

        return trimmed[0] == '+' &&
            trimmed.Skip(1).All(character => char.IsAsciiDigit(character) || character is ' ' or '-' or '(' or ')' or '.') &&
            PhoneNumber.TryFromE164("+" + string.Concat(trimmed.Where(char.IsAsciiDigit)), out var written)
                ? written
                : default;
    }

    // The visits from today on of work orders whose contact phone is the number. A number written without its country code
    // is read in the site's country, or in the work order's own country when the site's is not known or the number is not
    // one there. A contact phone saved without it is read in the country of the number that is looked for.
    private static async Task<List<ServiceVisit>> ForPhoneAsync(IServiceProvider services, string written, string workOrderNumber, CancellationToken cancellationToken)
    {
        var phoneNumberService = services.GetService<IPhoneNumberService>();
        var phone = Parse(phoneNumberService, written, regionCode: null);

        if (!phone.HasValue)
        {
            phone = Parse(phoneNumberService, written, await GetSiteRegionCodeAsync(services));
        }

        var now = services.GetRequiredService<IClock>().UtcNow;
        var dispatch = services.GetRequiredService<IDispatchService>();
        var workOrders = services.GetRequiredService<WorkOrderService>();
        var visits = await dispatch.ListScheduledAsync(now.AddHours(-12), now.AddDays(14), null, cancellationToken);
        var found = new List<ServiceVisit>();

        foreach (var visit in visits.Where(visit => VisitStatusRules.IsOpen(visit.Status) && (workOrderNumber is null || string.Equals(visit.WorkOrderNumber, workOrderNumber.Trim(), StringComparison.OrdinalIgnoreCase))))
        {
            var workOrder = await workOrders.FindAsync(visit.WorkOrderId, cancellationToken);

            if (string.IsNullOrWhiteSpace(workOrder?.Contact?.Phone))
            {
                continue;
            }

            var wanted = phone.HasValue
                ? phone
                : Parse(phoneNumberService, written, workOrder.ServiceAddress?.Country);

            // A number that can't be read is nobody's, also when the contact phone can't be read either.
            if (wanted.HasValue && Parse(phoneNumberService, workOrder.Contact.Phone, phoneNumberService?.GetRegionCode(wanted)) == wanted)
            {
                found.Add(visit);
            }
        }

        return found;
    }

    private static string Read(AIFunctionArguments arguments, string name)
    {
        if (!arguments.TryGetValue(name, out var value) || value is null)
        {
            return null;
        }

        var text = value is JsonElement element ? element.ValueKind == JsonValueKind.String ? element.GetString() : element.ToString() : value.ToString();

        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }
}
