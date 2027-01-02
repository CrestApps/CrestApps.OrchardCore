using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Scheduling.Core.Services;
using CrestApps.OrchardCore.Scheduling.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Scheduling.AI;

/// <summary>
/// Says whose appointment a call confirms, completes or marks as missed, before a person allows it.
/// </summary>
internal sealed class AppointmentCallDescriber : IAIToolCallDescriber
{
    private readonly IAppointmentService _appointments;
    private readonly AppointmentTypeStore _types;
    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AppointmentCallDescriber"/> class.
    /// </summary>
    /// <param name="appointments">The appointments.</param>
    /// <param name="types">The appointment types.</param>
    /// <param name="localClock">The user's or the site's time zone.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AppointmentCallDescriber(
        IAppointmentService appointments,
        AppointmentTypeStore types,
        ILocalClock localClock,
        IStringLocalizer<AppointmentCallDescriber> stringLocalizer)
    {
        _appointments = appointments;
        _types = types;
        _localClock = localClock;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async ValueTask<string> DescribeAsync(string toolName, AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var id = AIModuleTools.ReadString(arguments, "appointmentId");
        var appointment = id is null ? null : await _appointments.FindByIdAsync(id, cancellationToken);

        if (appointment is null)
        {
            return S["This will be refused: no appointment has the id '{0}'.", id];
        }

        var type = string.IsNullOrEmpty(appointment.AppointmentTypeId) ? null : await _types.FindByIdAsync(appointment.AppointmentTypeId, cancellationToken);
        var start = await AIToolCallText.LocalTimeAsync(_localClock, appointment.StartUtc);
        var customer = appointment.CustomerName ?? appointment.CustomerEmail ?? appointment.CustomerPhone;
        var what = S["the appointment '{0}' of {1} on {2}", type?.Name, customer, start];

        return AIModuleTools.ReadString(arguments, "status")?.ToLowerInvariant() switch
        {
            "confirmed" => S["Confirm {0}. The customer is told.", what],
            "completed" => S["Mark {0} as having taken place.", what],
            "noshow" => S["Mark {0} as missed: the customer didn't come.", what],
            _ => null,
        };
    }
}
