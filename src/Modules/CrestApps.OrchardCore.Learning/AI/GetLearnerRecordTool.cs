using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Staff.Core.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.AI;

/// <summary>
/// Shows every course a person took or is taking.
/// </summary>
internal sealed class GetLearnerRecordTool : LearningAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "getLearnerRecord";

    private const int MaxEnrollments = 50;

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "person": { "type": "string", "description": "The learner: the user name, email address or name. Left out or 'me', the signed-in user." }
          },
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Shows what one person learned and is learning: every course they are or were enrolled in, newest first, with status, progress, due date, completion and grade, and how many are open, overdue and completed. Certificates are listed by getSubjectSkills, and what is required of someone by listRequiredLearningPeople.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override string Refused => "Nothing was shown";

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var (person, problem) = await services.GetRequiredService<PersonLookup>().FindPersonAsync(AIModuleTools.ReadString(arguments, "person"), caller, cancellationToken);

        if (person is null)
        {
            return Refuse(problem);
        }

        var now = services.GetRequiredService<IClock>().UtcNow;
        var enrollments = (await services.GetRequiredService<IEnrollmentStore>().ListByUserAsync(person.UserId, cancellationToken))
            .OrderByDescending(enrollment => enrollment.CreatedUtc)
            .ToArray();

        return AIModuleTools.Json(new
        {
            person = string.IsNullOrWhiteSpace(person.DisplayName) ? person.UserName : person.DisplayName,
            userName = person.UserName,
            total = enrollments.Length,
            open = enrollments.Count(enrollment => enrollment.IsOpen),
            overdue = enrollments.Count(enrollment => enrollment.Status == EnrollmentStatus.Active && enrollment.DueUtc < now),
            completed = enrollments.Count(enrollment => enrollment.Status == EnrollmentStatus.Completed),
            enrollments = await DescribeAsync(services, enrollments.Take(MaxEnrollments).ToArray()),
            note = enrollments.Length > MaxEnrollments ? $"Only the newest {MaxEnrollments} are shown. Use listEnrollments with person for the others." : null,
        });
    }
}
