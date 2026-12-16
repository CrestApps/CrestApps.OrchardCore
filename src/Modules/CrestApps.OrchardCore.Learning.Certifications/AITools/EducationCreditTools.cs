using System.Globalization;
using System.Security.Claims;
using CrestApps.OrchardCore.Learning.Certifications.Core;
using CrestApps.OrchardCore.Learning.Certifications.Models;
using CrestApps.OrchardCore.Learning.Certifications.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Learning.Certifications.AITools;

/// <summary>
/// Lists the external learning people recorded for credits, as the External learning page does, with
/// <see cref="LearningCertificationsPermissions.ReviewExternalLearning"/>. It never returns an evidence file, only
/// whether there is one.
/// </summary>
internal sealed class ListExternalLearningTool : CertificationToolBase
{
    public const string TheName = "listExternalLearning";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Lists the external learning people recorded for education credits, newest first, filtered by state (Submitted waits for review, Accepted, Rejected), with the person, title, provider, completion day, credit type, amount, review and whether an evidence file is attached.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "state": { "type": "string", "enum": ["Submitted", "Accepted", "Rejected"], "description": "Optional. One state; Submitted is waiting for review." },
            "page": { "type": "integer", "description": "Optional. The page, from 1." }
          },
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => LearningCertificationsPermissions.ReviewExternalLearning;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        ExternalLearningState? state = null;

        if (Read(arguments, "state") is { } stateText)
        {
            if (!Enum.TryParse<ExternalLearningState>(stateText, ignoreCase: true, out var parsed))
            {
                return $"Nothing was listed: '{stateText}' is not a state. Use Submitted, Accepted or Rejected.";
            }

            state = parsed;
        }

        const int pageSize = 20;
        var page = Math.Max(1, ReadInt(arguments, "page") ?? 1);
        var credits = services.GetRequiredService<IEducationCreditService>();
        var (count, items) = await credits.PageExternalAsync(state, (page - 1) * pageSize, pageSize, cancellationToken);
        var types = (await credits.ListTypesAsync(cancellationToken)).ToDictionary(type => type.ItemId, StringComparer.Ordinal);
        var names = await NamesAsync(services, items.Select(item => item.UserId), cancellationToken);
        var rows = new List<object>();

        foreach (var item in items)
        {
            rows.Add(new
            {
                id = item.ItemId,
                person = names.TryGetValue(item.UserId ?? string.Empty, out var name) ? name : item.UserId,
                title = item.Title,
                provider = item.Provider,
                completedOn = item.CompletedOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                creditType = types.TryGetValue(item.CreditTypeId ?? string.Empty, out var type) ? type.Name : item.CreditTypeId,
                amount = item.Amount,
                state = item.State.ToString(),
                submitted = await LocalAsync(services, item.SubmittedUtc),
                reviewedBy = item.ReviewedBy,
                reviewed = await LocalAsync(services, item.ReviewedUtc),
                reviewNote = item.ReviewNote,
                hasEvidence = !string.IsNullOrEmpty(item.EvidenceFileId),
            });
        }

        return Json(new
        {
            total = count,
            page,
            truncated = page * pageSize < count,
            timeZone = await TimeZoneAsync(services),
            externalLearning = rows,
        });
    }
}

/// <summary>
/// Accepts (posting the credits) or rejects external learning with a note, as the review page does with
/// <see cref="LearningCertificationsPermissions.ReviewExternalLearning"/>. Nobody reviews their own.
/// </summary>
internal sealed class ReviewExternalLearningTool : CertificationToolBase
{
    public const string TheName = "reviewExternalLearning";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Accepts external learning, which posts its credits, or rejects it, with a note the person sees. Nobody may review their own external learning.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "id": { "type": "string", "description": "The external learning's id (listExternalLearning returns it)." },
            "decision": { "type": "string", "enum": ["accept", "reject"], "description": "accept posts the credits; reject posts nothing." },
            "note": { "type": "string", "description": "Optional. A note the person sees." }
          },
          "required": ["id", "decision"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => LearningCertificationsPermissions.ReviewExternalLearning;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var decision = Read(arguments, "decision")?.ToLowerInvariant();

        if (decision is not ("accept" or "reject"))
        {
            return "Nothing was reviewed: the decision is accept or reject.";
        }

        var credits = services.GetRequiredService<IEducationCreditService>();
        var id = Read(arguments, "id");
        var note = Read(arguments, "note");
        var result = decision == "accept"
            ? await credits.AcceptExternalAsync(id, UserIdOf(user), user.Identity?.Name, note, cancellationToken)
            : await credits.RejectExternalAsync(id, UserIdOf(user), user.Identity?.Name, note, cancellationToken);
        var message = services.GetRequiredService<CertificationsText>().ReviewOutcome(result).Value;

        if (!result.Succeeded)
        {
            return "Nothing was reviewed: " + message;
        }

        return Json(new
        {
            message,
            id,
            state = result.Submission?.State.ToString(),
        });
    }
}

/// <summary>
/// Shows the signed-in learner's education credits, as My credits does: balances by type as of today, the credit
/// entries, and the external learning they recorded with its review.
/// </summary>
internal sealed class GetMyEducationCreditsTool : CertificationToolBase
{
    public const string TheName = "getMyEducationCredits";

    private const int MaxEntries = 50;

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Shows the signed-in learner's own education credits: the balance of each credit type today, the latest credit entries, the external learning they recorded with its review state, and the credit types that take external learning.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {},
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => null;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var model = await services.GetRequiredService<LearnerCertificationPages>().BuildCreditsAsync(UserIdOf(user), cancellationToken: cancellationToken);

        return Json(new
        {
            balances = model.Balances.Select(balance => new { creditType = balance.Name, unit = balance.Unit, amount = balance.Amount }),
            entries = model.Entries
                .OrderByDescending(entry => entry.Entry.EffectiveDate)
                .Take(MaxEntries)
                .Select(entry => new
                {
                    creditType = entry.TypeName,
                    amount = entry.Entry.Amount,
                    earnedOn = entry.Entry.EffectiveDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    expiresOn = entry.Entry.ExpiresOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    note = entry.Entry.Note,
                }),
            totalEntries = model.Entries.Count,
            truncated = model.Entries.Count > MaxEntries,
            externalLearning = model.Submissions.Select(item => new
            {
                id = item.Submission.ItemId,
                title = item.Submission.Title,
                provider = item.Submission.Provider,
                completedOn = item.Submission.CompletedOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                creditType = item.TypeName,
                amount = item.Submission.Amount,
                state = item.Submission.State.ToString(),
                reviewNote = item.Submission.ReviewNote,
            }),
            creditTypesForExternalLearning = model.ExternalTypes.Select(type => type.Text),
        });
    }
}

/// <summary>
/// Records external learning for the signed-in learner, as My credits does, for review: title, provider, completion
/// day, credit type and amount. An evidence file is added on the page.
/// </summary>
internal sealed class SubmitMyExternalLearningTool : CertificationToolBase
{
    public const string TheName = "submitMyExternalLearning";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Records external learning for the signed-in learner, for review: title, provider, the day completed, the credit type and the amount claimed. Credits are added once a reviewer accepts it. An evidence file is attached on the My credits page, not here.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "title": { "type": "string", "description": "What was learned, such as the course or conference name." },
            "provider": { "type": "string", "description": "Optional. Who provided it." },
            "completedOn": { "type": "string", "description": "The day it was completed, yyyy-MM-dd." },
            "creditType": { "type": "string", "description": "The credit type's name or id (getMyEducationCredits lists those that take external learning)." },
            "amount": { "type": "number", "description": "The credits claimed." }
          },
          "required": ["title", "completedOn", "creditType", "amount"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => null;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (!DateOnly.TryParseExact(Read(arguments, "completedOn"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var completedOn))
        {
            return "Nothing was recorded: say when it was completed, as yyyy-MM-dd.";
        }

        var credits = services.GetRequiredService<IEducationCreditService>();
        var typeText = Read(arguments, "creditType");
        var type = (await credits.ListTypesAsync(cancellationToken)).FirstOrDefault(candidate => candidate.ItemId == typeText || string.Equals(candidate.Name, typeText, StringComparison.OrdinalIgnoreCase));
        var submission = new ExternalLearningSubmission
        {
            UserId = UserIdOf(user),
            Title = Read(arguments, "title"),
            Provider = Read(arguments, "provider"),
            CompletedOn = completedOn,
            CreditTypeId = type?.ItemId ?? typeText,
            Amount = ReadDecimal(arguments, "amount") ?? 0,
        };

        var errors = await credits.SubmitExternalAsync(submission, cancellationToken);

        if (errors.Count > 0)
        {
            return "Nothing was recorded: " + string.Join(" ", errors);
        }

        return Json(new
        {
            message = "Recorded. Your credits are added once the learning is accepted.",
            id = submission.ItemId,
            state = submission.State.ToString(),
        });
    }
}

/// <summary>
/// Lists the signed-in learner's certifications earned through learning, as My certifications does.
/// </summary>
internal sealed class ListMyCertificationsTool : CertificationToolBase
{
    public const string TheName = "listMyCertifications";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Lists the signed-in learner's own certifications earned through learning: where they stand on each (in progress, certified, renewal open, lapsed, revoked), the certificate number, verification code, issue day and expiry, and the courses that renew it when renewal is open.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {},
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => null;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var model = await services.GetRequiredService<LearnerCertificationPages>().BuildCertificationsAsync(UserIdOf(user), cancellationToken);

        if (model.Entries.Count == 0)
        {
            return "The learner is on no certification path.";
        }

        return Json(new
        {
            certifications = model.Entries.Select(entry => new
            {
                certification = entry.CertificationName,
                state = entry.Progress.State.ToString(),
                number = entry.Number,
                verificationCode = entry.VerificationCode,
                issuedOn = Day(entry.IssuedOn),
                expiresOn = Day(entry.Progress.ExpiresOn),
                renewalOpensOn = Day(entry.Progress.RenewalOpensOn),
                renewalCourses = entry.RenewalCourses.Select(course => new
                {
                    courseId = course.CourseId,
                    title = course.Title,
                    link = $"{PathBase(services)}/learning/courses/{Uri.EscapeDataString(course.CourseId)}/play",
                }),
            }),
        });
    }
}

/// <summary>
/// Lists the signed-in learner's competencies, as My competencies does: the skills they hold today with their level.
/// </summary>
internal sealed class ListMyCompetenciesTool : CertificationToolBase
{
    public const string TheName = "listMyCompetencies";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Lists the signed-in learner's own competencies: the skills they hold today, by framework, with the level and the days they count. Skills their courses and learning paths gave them show with the others.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {},
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => null;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var model = await services.GetRequiredService<LearnerCompetenciesPage>().BuildAsync(UserIdOf(user), cancellationToken);

        if (model.Frameworks.Count == 0)
        {
            return "The learner holds no competency yet.";
        }

        return Json(new
        {
            frameworks = model.Frameworks.Select(framework => new
            {
                name = framework.Name,
                competencies = framework.Competencies.Select(competency => new
                {
                    name = competency.Name,
                    description = competency.Description,
                    level = competency.Proficiency,
                    since = Day(competency.Since),
                    until = Day(competency.Until),
                }),
            }),
        });
    }
}
