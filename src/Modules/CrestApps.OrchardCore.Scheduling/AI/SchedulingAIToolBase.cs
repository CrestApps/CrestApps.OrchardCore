using System.Globalization;
using System.Text.Json;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Scheduling.Core.Services;
using CrestApps.OrchardCore.Scheduling.Models;
using CrestApps.OrchardCore.Scheduling.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Scheduling.AI;

/// <summary>
/// A scheduling AI tool for customers. Anyone may call it, a visitor included, and it does what the public booking pages
/// allow: only the appointment types customers may book themselves, the self-service limits, and a change only with the
/// appointment's manage code, inside the type's cancel and reschedule notice. A caller with the <b>Manage appointments</b>
/// permission works as the admin pages do: every enabled type, no self-service limits, and a change without any code.
/// </summary>
public abstract class SchedulingAIToolBase : AIFunction
{
    /// <summary>
    /// The options the tools write their results with.
    /// </summary>
    protected static readonly JsonSerializerOptions JsonOptions = JsonSerializerOptions.Web;

    /// <inheritdoc />
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object> { ["Strict"] = false };

    /// <summary>
    /// Reads a string argument.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The argument's name.</param>
    /// <returns>The value, or <see langword="null"/>.</returns>
    protected static string Read(AIFunctionArguments arguments, string name)
    {
        if (arguments is null || !arguments.TryGetValue(name, out var value) || value is null)
        {
            return null;
        }

        var text = value is JsonElement element ? (element.ValueKind == JsonValueKind.String ? element.GetString() : element.ToString()) : value.ToString();

        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    /// <summary>
    /// Finds an appointment type the caller may book.
    /// </summary>
    /// <param name="services">The request's services.</param>
    /// <param name="id">The type's id.</param>
    /// <param name="managesAppointments">Whether the caller manages appointments; otherwise only a type customers may book themselves is found.</param>
    /// <returns>The type, or <see langword="null"/>.</returns>
    protected static async Task<AppointmentType> FindTypeAsync(IServiceProvider services, string id, bool managesAppointments)
    {
        var type = string.IsNullOrEmpty(id) ? null : await services.GetRequiredService<AppointmentTypeStore>().FindByIdAsync(id);

        return IsBookable(type, managesAppointments) ? type : null;
    }

    /// <summary>
    /// Determines whether the caller may book an appointment type.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="managesAppointments">Whether the caller manages appointments.</param>
    /// <returns><see langword="true"/> for an enabled type that, for a customer, may be booked online.</returns>
    protected static bool IsBookable(AppointmentType type, bool managesAppointments)
        => type is { Enabled: true } && (managesAppointments || type.AllowSelfService);

    /// <summary>
    /// Determines whether the caller holds <see cref="SchedulingPermissions.ManageAppointments"/>, which lets the tools work
    /// as the admin pages do. Everyone else, a visitor included, gets what the public booking pages allow. The tools stay
    /// open to anyone, because a customer who calls, texts or chats books with them.
    /// </summary>
    /// <param name="services">The services of the tool call.</param>
    /// <returns><see langword="true"/> when the caller manages appointments.</returns>
    protected static async Task<bool> ManagesAppointmentsAsync(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // A visitor the phone or SMS channel published stays a visitor, even when a staff member's request started the turn.
        var user = AIToolCallerPrincipal.GetSignedIn(services);

        return user is not null &&
            await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, SchedulingPermissions.ManageAppointments);
    }

    /// <summary>
    /// Reads a day or a time. One without an offset is in the site's time zone, as the times the tools return.
    /// </summary>
    /// <param name="services">The request's services.</param>
    /// <param name="text">The day or the time.</param>
    /// <param name="endOfDay">Whether a day without a time means its end.</param>
    /// <returns>The time in UTC, or <see langword="null"/> when it can't be read.</returns>
    protected static async Task<DateTime?> ReadTimeAsync(IServiceProvider services, string text, bool endOfDay)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        // DateTime keeps the kind: a text with an offset or a Z becomes UTC, and one without stays unspecified.
        if (!DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var time))
        {
            return null;
        }

        if (time.Kind != DateTimeKind.Unspecified)
        {
            return time.ToUniversalTime();
        }

        if (endOfDay && text.Length == "yyyy-MM-dd".Length && time.Date < DateTime.MaxValue.Date)
        {
            time = time.AddDays(1);
        }

        return CalendarTime.ToUtc(time, await GetZoneIdAsync(services));
    }

    /// <summary>
    /// Formats a time in the site's time zone, for the AI to read back.
    /// </summary>
    /// <param name="services">The request's services.</param>
    /// <param name="utc">The time.</param>
    /// <returns>The time, ISO 8601 with its offset.</returns>
    protected static async Task<string> LocalAsync(IServiceProvider services, DateTime utc)
    {
        var zone = await GetZoneIdAsync(services);
        var local = CalendarTime.ToLocal(utc, zone);
        var offset = local - DateTime.SpecifyKind(utc, DateTimeKind.Unspecified);

        return new DateTimeOffset(local, offset).ToString("yyyy-MM-dd'T'HH:mmzzz", CultureInfo.InvariantCulture);
    }

    private static async Task<string> GetZoneIdAsync(IServiceProvider services)
        => CalendarTime.NormalizeZoneId((await services.GetRequiredService<ISiteService>().GetSiteSettingsAsync()).TimeZoneId) ?? "UTC";

    /// <summary>
    /// Parses a JSON schema.
    /// </summary>
    /// <param name="schema">The schema text.</param>
    /// <returns>The schema.</returns>
    protected static JsonElement Schema(string schema)
    {
        return JsonSerializer.Deserialize<JsonElement>(schema);
    }
}
