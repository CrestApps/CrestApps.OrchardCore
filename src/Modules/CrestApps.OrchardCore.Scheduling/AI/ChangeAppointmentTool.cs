using System.Globalization;
using System.Text.Json;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Scheduling.Core.Services;
using CrestApps.OrchardCore.Scheduling.Models;
using CrestApps.OrchardCore.Scheduling.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Scheduling.AI;

/// <summary>
/// Cancels or moves a customer's appointment.
/// </summary>
public sealed class ChangeAppointmentTool : SchedulingAIToolBase
{
    /// <summary>
    /// The tool's name.
    /// </summary>
    public const string ToolName = "changeAppointment";

    private static readonly JsonElement _schema = Schema("""
    {
      "type": "object",
      "properties": {
        "appointmentId": { "type": "string" },
        "proof": { "type": "string", "description": "The manage code the customer got when they booked. Staff who manage appointments may give the customer's email or phone number on the appointment instead." },
        "action": { "type": "string", "enum": ["cancel", "move"] },
        "newStartUtc": { "type": "string", "description": "For a move: the startUtc of an open time." }
      },
      "required": ["appointmentId", "proof", "action"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc />
    public override string Name => ToolName;

    /// <inheritdoc />
    public override string Description => "Cancels or moves a customer's appointment. Confirm with the customer first.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        var service = arguments.Services.GetRequiredService<IAppointmentService>();
        var appointment = await service.FindByIdAsync(Read(arguments, "appointmentId"), cancellationToken);
        var proof = Read(arguments, "proof");
        var managesAppointments = await ManagesAppointmentsAsync(arguments.Services);

        // The proof ties the change to the appointment's own customer. A customer needs the manage code, as on the public
        // manage page; an email or a phone number is not a secret.
        if (appointment is null || !(managesAppointments ? Matches(appointment, proof) : AppointmentManageToken.Matches(appointment, proof)))
        {
            return "No appointment matches that id and proof.";
        }

        // A customer's change keeps to the type's cancel and reschedule notice, as on the public manage page.
        var selfService = !managesAppointments;
        var result = Read(arguments, "action") == "move" && DateTimeOffset.TryParse(Read(arguments, "newStartUtc"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var start)
            ? await service.RescheduleAsync(appointment, start.UtcDateTime, actor: "AI", selfService: selfService, cancellationToken: cancellationToken)
            : Read(arguments, "action") == "cancel" ? await service.CancelAsync(appointment, "Cancelled through the AI assistant.", "AI", selfService: selfService, cancellationToken: cancellationToken) : null;

        return result is null ? "Say cancel, or move with a newStartUtc." : result.Succeeded ? "Done." : "Not changed: " + string.Join(" ", result.Errors);
    }

    internal static bool Matches(Appointment appointment, string proof)
    {
        if (string.IsNullOrEmpty(proof))
        {
            return false;
        }

        if (AppointmentManageToken.Matches(appointment, proof) ||
            (!string.IsNullOrEmpty(appointment.CustomerEmail) && string.Equals(proof, appointment.CustomerEmail, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        // A phone number proves it only when it has digits to compare: proof without digits must not match a number
        // saved without any.
        var phoneDigits = new string((appointment.CustomerPhone ?? string.Empty).Where(char.IsDigit).ToArray());

        return phoneDigits.Length > 0 && string.Equals(new string(proof.Where(char.IsDigit).ToArray()), phoneDigits, StringComparison.Ordinal);
    }
}
