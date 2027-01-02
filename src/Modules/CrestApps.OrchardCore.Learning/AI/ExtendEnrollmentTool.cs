using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Learning.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.AI;

/// <summary>
/// Changes when an enrollment is due and gives its learner more time, as the form on its page does.
/// </summary>
internal sealed class ExtendEnrollmentTool : LearningAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "extendEnrollment";

    private static readonly JsonElement _schema = Schema($$"""
        {
          "type": "object",
          "properties": {
            "enrollment": { "type": "string", "description": "The enrollment's number or id, from listEnrollments." },
            "due": { "type": "string", "description": "The new due date: {{DeadlineFormats}}." },
            "accessEnds": { "type": "string", "description": "The new end of the access, later than the one it has: {{DeadlineFormats}}." },
            "reason": { "type": "string", "description": "Why, in the user's words; kept in the enrollment's history." }
          },
          "required": ["enrollment", "reason"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Gives a learner more time: changes the due date of an enrollment, the end of its access, or both, with a reason. An enrollment whose access ended becomes active again when the new end is later than now. It can't shorten the access; suspend or withdraw the enrollment for that.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override string Refused => "Nothing was changed";

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var localClock = services.GetRequiredService<ILocalClock>();
        var (isValidDue, due) = await LocalTimeArguments.ReadDeadlineAsync(localClock, AIModuleTools.ReadString(arguments, "due"));
        var (isValidEnd, accessEnds) = await LocalTimeArguments.ReadDeadlineAsync(localClock, AIModuleTools.ReadString(arguments, "accessEnds"));

        if (!isValidDue || !isValidEnd)
        {
            return Refuse($"give due and accessEnds as {DeadlineFormats}.");
        }

        if (due is null && accessEnds is null)
        {
            return Refuse("give the new due date, the new accessEnds, or both.");
        }

        var now = services.GetRequiredService<IClock>().UtcNow;

        if (due < now || accessEnds < now)
        {
            return Refuse("the new date has passed already.");
        }

        if (AIModuleTools.ReadString(arguments, "reason") is not { } reason)
        {
            return Refuse("give the reason. Ask the user for it.");
        }

        var number = AIModuleTools.ReadString(arguments, "enrollment");

        if (await services.GetRequiredService<LearningAIRecords>().FindEnrollmentAsync(number, cancellationToken) is not { } enrollment)
        {
            return Refuse($"no enrollment has the number or id '{number}'.");
        }

        // The access lasts as long as the longest of what gives it, so an earlier end would change nothing.
        if (accessEnds is not null && enrollment.AccessEndsUtc is null)
        {
            return Refuse("the learner's access has no end, so there is nothing to extend.");
        }

        if (accessEnds <= enrollment.AccessEndsUtc)
        {
            return Refuse($"the access ends later than that already, on {await AIModuleTools.ToLocalAsync(localClock, enrollment.AccessEndsUtc)}.");
        }

        var result = await services.GetRequiredService<IEnrollmentService>().ExtendAsync(enrollment.ItemId, accessEnds, due, UserIdOf(caller), reason, cancellationToken);

        return result.Succeeded
            ? AIModuleTools.Json(new
            {
                message = "The dates were changed.",
                enrollment = (await DescribeAsync(services, [result.Enrollment]))[0],
            })
            : Refuse($"{ErrorText(services, result.ErrorCode)} It is {enrollment.Status}.");
    }
}
