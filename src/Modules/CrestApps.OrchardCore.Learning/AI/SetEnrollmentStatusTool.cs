using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Learning.AI;

/// <summary>
/// Approves, declines, suspends, resumes, withdraws or completes an enrollment, as the buttons of its page do.
/// </summary>
internal sealed class SetEnrollmentStatusTool : LearningAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "setEnrollmentStatus";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "enrollment": { "type": "string", "description": "The enrollment's number or id, from listEnrollments." },
            "status": { "type": "string", "enum": ["Active", "Suspended", "Withdrawn", "Completed"], "description": "Active approves a pending request, or gives a suspended learner access again. Suspended stops the access for now. Withdrawn declines a pending request or ends the enrollment for good. Completed marks the course as completed without the learner finishing it." },
            "reason": { "type": "string", "description": "Why, in the user's words; kept in the enrollment's history. Required except for Active." }
          },
          "required": ["enrollment", "status"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Changes the status of one enrollment: approves or declines a pending request, suspends a learner, gives them access again, withdraws them, or marks the course as completed. Withdrawn and Completed can't be undone, and completing gives the certificate and credits the course gives. Someone whose request is approved or declined is told. To give more time, use extendEnrollment.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override string Refused => "Nothing was changed";

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var text = AIModuleTools.ReadString(arguments, "status");

        if (!Enum.TryParse<EnrollmentStatus>(text, ignoreCase: true, out var status) || status is not (EnrollmentStatus.Active or EnrollmentStatus.Suspended or EnrollmentStatus.Withdrawn or EnrollmentStatus.Completed))
        {
            return Refuse("status must be Active, Suspended, Withdrawn or Completed.");
        }

        var number = AIModuleTools.ReadString(arguments, "enrollment");

        if (await services.GetRequiredService<LearningAIRecords>().FindEnrollmentAsync(number, cancellationToken) is not { } enrollment)
        {
            return Refuse($"no enrollment has the number or id '{number}'.");
        }

        if (enrollment.Status == status)
        {
            return Refuse($"the enrollment is {status} already.");
        }

        var reason = AIModuleTools.ReadString(arguments, "reason");

        if (reason is null && status != EnrollmentStatus.Active)
        {
            return Refuse("give the reason. Ask the user for it.");
        }

        if (enrollment.Status == EnrollmentStatus.Expired && status == EnrollmentStatus.Active)
        {
            return Refuse("the learner's access ended. Use extendEnrollment with a later access end to open it again.");
        }

        var service = services.GetRequiredService<IEnrollmentService>();
        var actor = UserIdOf(caller);
        var previous = enrollment.Status;
        var result = (previous, status) switch
        {
            (EnrollmentStatus.Pending, EnrollmentStatus.Active) => await service.ApproveAsync(enrollment.ItemId, actor, cancellationToken),
            (EnrollmentStatus.Pending, EnrollmentStatus.Withdrawn) => await service.RejectAsync(enrollment.ItemId, actor, reason, cancellationToken),
            _ => await service.ChangeStatusAsync(enrollment.ItemId, status, actor, reason, cancellationToken),
        };

        if (!result.Succeeded)
        {
            return Refuse($"{ErrorText(services, result.ErrorCode)} It is {previous}.");
        }

        return AIModuleTools.Json(new
        {
            message = (previous, status) switch
            {
                (EnrollmentStatus.Pending, EnrollmentStatus.Active) => "The request was approved, and the learner is told.",
                (EnrollmentStatus.Pending, EnrollmentStatus.Withdrawn) => "The request was declined, and the learner is told.",
                _ => $"The enrollment was {previous} and is {status} now.",
            },
            enrollment = (await DescribeAsync(services, [result.Enrollment]))[0],
        });
    }
}
