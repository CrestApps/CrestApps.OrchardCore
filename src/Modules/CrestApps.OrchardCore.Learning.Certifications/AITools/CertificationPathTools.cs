using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Learning.Certifications.Core.Services;
using CrestApps.OrchardCore.Learning.Certifications.Models;
using CrestApps.OrchardCore.Learning.Certifications.Services;
using CrestApps.OrchardCore.Learning.Certifications.ViewModels;
using CrestApps.OrchardCore.Skills;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;
using YesSqlSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Learning.Certifications.AITools;

/// <summary>
/// Lists the certifications earned through learning: each path with its certification, its initial and renewal
/// requirements, the join, the reference date, the renewal window and the grace period. It needs View enrollments (the
/// path's people page) or Manage skills and certifications (the certification's editor).
/// </summary>
internal sealed class ListCertificationPathsTool : CertificationToolBase
{
    public const string TheName = "listCertificationPaths";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Lists the certifications earned through learning: each path with its certification, whether it issues, its initial and renewal requirements (courses, quizzes with a minimum grade, credits), whether all or any must be met, the reference date, the renewal window, the grace period and whether renewal enrolls people.";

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
        if (!await IsAllowedAsync(services, user, LearningPermissions.ViewEnrollments) && !await IsAllowedAsync(services, user, SkillsPermissions.ManageSkills))
        {
            return "Nothing was listed: the user needs 'ViewEnrollments' or 'ManageSkills'.";
        }

        var certifications = services.GetRequiredService<ICertificationManager>();
        var paths = new List<object>();

        foreach (var path in await services.GetRequiredService<ICertificationPathService>().ListAsync(cancellationToken))
        {
            var certification = await certifications.FindByIdAsync(path.CertificationId, cancellationToken);

            paths.Add(await DescribeAsync(services, path, certification, cancellationToken));
        }

        return paths.Count == 0
            ? "No certification is earned through learning yet. Use saveCertificationPath to set how one is earned."
            : Json(new { paths });
    }

    /// <summary>
    /// Describes a path for the tools' answers.
    /// </summary>
    internal static async Task<object> DescribeAsync(IServiceProvider services, CertificationPath path, Certification certification, CancellationToken cancellationToken)
    {
        var kinds = services.GetServices<ICertificationRequirement>().ToDictionary(kind => kind.Kind, StringComparer.Ordinal);

        async Task<List<object>> RequirementsAsync(IEnumerable<CertificationRequirement> requirements)
        {
            var rows = new List<object>();

            foreach (var requirement in requirements)
            {
                var kind = kinds.GetValueOrDefault(requirement.Kind ?? string.Empty);
                var credits = requirement.Kind == CertificationsConstants.RequirementKinds.CreditsEarned;

                rows.Add(new
                {
                    kind = requirement.Kind,
                    target = requirement.TargetId,
                    title = kind is null ? requirement.TargetId : await kind.GetTitleAsync(requirement, cancellationToken),
                    minimumGrade = credits ? null : requirement.MinimumGrade,
                    credits = credits ? requirement.MinimumGrade : null,
                });
            }

            return rows;
        }

        return new
        {
            pathId = path.ItemId,
            certification = certification?.Name,
            certificationId = path.CertificationId,
            validityMonths = certification?.ValidityMonths,
            enabled = path.Enabled,
            join = path.Join.ToString(),
            requirements = await RequirementsAsync(path.InitialRequirements),
            renewalRequirements = await RequirementsAsync(path.RenewalRequirements),
            referenceDate = path.ReferenceDate.ToString(),
            fixedMonth = path.ReferenceDate == CertificationReferenceDate.FixedDate ? path.FixedMonth : (int?)null,
            fixedDay = path.ReferenceDate == CertificationReferenceDate.FixedDate ? path.FixedDay : (int?)null,
            minimumIntervalMonths = path.MinimumIntervalMonths,
            renewalWindowDays = path.RenewalWindowDays,
            gracePeriodDays = path.GracePeriodDays,
            startsOnFirstRequirement = path.StartsOnFirstRequirement,
            enrollOnRenewal = path.EnrollOnRenewal,
        };
    }
}

/// <summary>
/// Lists the people on a certification path by state, as the path's People page does, with
/// <see cref="LearningPermissions.ViewEnrollments"/>.
/// </summary>
internal sealed class ListCertificationPathPeopleTool : CertificationToolBase
{
    public const string TheName = "listCertificationPathPeople";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Lists the people on a certification path, filtered by state (in progress, certified, renewal open, lapsed, revoked), with their cycle, certificate number, expiry and when renewal opens.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "path": { "type": "string", "description": "The path id, or the certification's id or name." },
            "state": { "type": "string", "enum": ["InProgress", "Certified", "RenewalOpen", "Lapsed", "Revoked"], "description": "Optional. One state." },
            "page": { "type": "integer", "description": "Optional. The page, from 1." }
          },
          "required": ["path"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => LearningPermissions.ViewEnrollments;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (path, certification) = await FindPathAsync(services, Read(arguments, "path"), cancellationToken);

        if (path is null)
        {
            return "Nothing was listed: no certification path matches. listCertificationPaths lists them.";
        }

        CertificationPathState? state = null;

        if (Read(arguments, "state") is { } stateText)
        {
            if (!Enum.TryParse<CertificationPathState>(stateText, ignoreCase: true, out var parsed))
            {
                return $"Nothing was listed: '{stateText}' is not a state. Use InProgress, Certified, RenewalOpen, Lapsed or Revoked.";
            }

            state = parsed;
        }

        const int pageSize = 20;
        var page = Math.Max(1, ReadInt(arguments, "page") ?? 1);
        var (count, items) = await services.GetRequiredService<CertificationPathProgressStore>().PageAsync(path.ItemId, state, (page - 1) * pageSize, pageSize, cancellationToken);
        var names = await NamesAsync(services, items.Select(progress => progress.UserId), cancellationToken);
        var records = services.GetRequiredService<ICertificationRecordService>();
        var people = new List<object>();

        foreach (var progress in items)
        {
            var record = string.IsNullOrEmpty(progress.CurrentRecordId) ? null : await records.FindByIdAsync(progress.CurrentRecordId, cancellationToken);

            people.Add(new
            {
                person = names.TryGetValue(progress.UserId ?? string.Empty, out var name) ? name : progress.UserId,
                userId = progress.UserId,
                state = progress.State.ToString(),
                cycle = progress.Cycle,
                certificateNumber = record?.Number,
                expiresOn = Day(progress.ExpiresOn),
                renewalOpensOn = Day(progress.RenewalOpensOn),
                started = await LocalAsync(services, progress.CreatedUtc),
            });
        }

        return Json(new
        {
            certification = certification?.Name,
            total = count,
            page,
            truncated = page * pageSize < count,
            people,
        });
    }
}

/// <summary>
/// Sets how a certification is earned and renewed through learning, through the rules of the "Earned Through Learning"
/// cards of the certification's editor, with <see cref="SkillsPermissions.ManageSkills"/> as that editor needs. Values
/// left out keep what the path has.
/// </summary>
internal sealed class SaveCertificationPathTool : CertificationToolBase
{
    public const string TheName = "saveCertificationPath";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Sets how a certification is earned and renewed through learning: the required courses, quizzes (with a minimum grade) and credits, whether all or any must be met, the reference date its expiry counts from, the renewal window, the grace period and whether renewal enrolls people. Values left out keep what the path has; a list given replaces that list. earned false stops the path issuing but keeps its people.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "certification": { "type": "string", "description": "The certification's id or name (a Skills certification)." },
            "earned": { "type": "boolean", "description": "Optional. false stops the certification being earned through learning (the path and its people stay). Default true." },
            "enabled": { "type": "boolean", "description": "Optional. Whether the path issues certificates." },
            "join": { "type": "string", "enum": ["All", "Any"], "description": "Optional. Whether all requirements or any one must be met." },
            "requirements": { "type": "array", "description": "Optional. The initial requirements; replaces them.", "items": { "$ref": "#/$defs/requirement" } },
            "renewalRequirements": { "type": "array", "description": "Optional. The renewal requirements (empty: the initial ones renew); replaces them.", "items": { "$ref": "#/$defs/requirement" } },
            "referenceDate": { "type": "string", "enum": ["CompletionDate", "ExpiryDate", "FixedDate"], "description": "Optional. What the validity counts from." },
            "fixedMonth": { "type": "integer", "description": "Optional. With FixedDate: the month every certificate expires in (1-12)." },
            "fixedDay": { "type": "integer", "description": "Optional. With FixedDate: the day (1-31)." },
            "minimumIntervalMonths": { "type": "integer", "description": "Optional. The fewest months between two certificates." },
            "renewalWindowDays": { "type": "integer", "description": "Optional. How many days before expiry renewal opens." },
            "gracePeriodDays": { "type": "integer", "description": "Optional. How many days after expiry the certificate still counts." },
            "startsOnFirstRequirement": { "type": "boolean", "description": "Optional. Whether meeting a first requirement puts a person on the path." },
            "enrollOnRenewal": { "type": "boolean", "description": "Optional. Whether opening renewal enrolls the person in the renewal courses." }
          },
          "required": ["certification"],
          "additionalProperties": false,
          "$defs": {
            "requirement": {
              "type": "object",
              "properties": {
                "kind": { "type": "string", "enum": ["CourseCompleted", "AssessmentPassed", "CreditsEarned"], "description": "A course completed, a quiz passed, or credits earned." },
                "target": { "type": "string", "description": "The course's or quiz's id or exact title, or the credit type's id or name." },
                "minimumGrade": { "type": "number", "description": "Optional. For a course or quiz: the lowest grade, 0 to 100." },
                "credits": { "type": "number", "description": "For CreditsEarned: how many credits are needed." }
              },
              "required": ["kind", "target"],
              "additionalProperties": false
            }
          }
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => SkillsPermissions.ManageSkills;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var text = Read(arguments, "certification");
        var certifications = services.GetRequiredService<ICertificationManager>();
        var certification = text is null ? null : await certifications.FindByIdAsync(text, cancellationToken) ?? await certifications.FindByNameAsync(text, cancellationToken);

        if (certification is null)
        {
            return $"Nothing was saved: no certification is named '{text}'. A certification is made with saveCertificationType first.";
        }

        var paths = services.GetRequiredService<ICertificationPathService>();
        var editor = services.GetRequiredService<CertificationPathEditor>();
        var existing = await paths.FindByCertificationAsync(certification.ItemId, cancellationToken);
        var model = CertificationPathEditor.ToModel(existing);

        model.Earned = ReadBool(arguments, "earned") ?? true;
        model.Enabled = ReadBool(arguments, "enabled") ?? (existing?.Enabled ?? true);
        model.StartsOnFirstRequirement = ReadBool(arguments, "startsOnFirstRequirement") ?? model.StartsOnFirstRequirement;
        model.EnrollOnRenewal = ReadBool(arguments, "enrollOnRenewal") ?? model.EnrollOnRenewal;
        model.FixedMonth = ReadInt(arguments, "fixedMonth") ?? model.FixedMonth;
        model.FixedDay = ReadInt(arguments, "fixedDay") ?? model.FixedDay;
        model.MinimumIntervalMonths = ReadInt(arguments, "minimumIntervalMonths") ?? model.MinimumIntervalMonths;
        model.RenewalWindowDays = ReadInt(arguments, "renewalWindowDays") ?? model.RenewalWindowDays;
        model.GracePeriodDays = ReadInt(arguments, "gracePeriodDays") ?? model.GracePeriodDays;

        if (Read(arguments, "join") is { } join)
        {
            if (!Enum.TryParse<RequirementJoin>(join, ignoreCase: true, out var parsed))
            {
                return $"Nothing was saved: '{join}' is not a join. Use All or Any.";
            }

            model.Join = parsed;
        }

        if (Read(arguments, "referenceDate") is { } reference)
        {
            if (!Enum.TryParse<CertificationReferenceDate>(reference, ignoreCase: true, out var parsed))
            {
                return $"Nothing was saved: '{reference}' is not a reference date. Use CompletionDate, ExpiryDate or FixedDate.";
            }

            model.ReferenceDate = parsed;
        }

        var problems = new List<string>();
        var targets = await editor.ListTargetsAsync(cancellationToken);

        if (ReadObjects(arguments, "requirements") is { } initial)
        {
            model.InitialRequirements = ToRows(initial, targets, model.InitialRequirements, problems);
        }

        if (ReadObjects(arguments, "renewalRequirements") is { } renewal)
        {
            model.RenewalRequirements = ToRows(renewal, targets, model.RenewalRequirements, problems);
        }

        if (problems.Count > 0)
        {
            return "Nothing was saved: " + string.Join(" ", problems);
        }

        var edit = await editor.ApplyAsync(certification, isNew: false, model, cancellationToken);

        if (edit.Errors.Count > 0)
        {
            Forget(services, existing);

            return "Nothing was saved: " + string.Join(" ", edit.Errors.Select(error => error.Message.Value));
        }

        if (edit.Path is null)
        {
            return $"Nothing was changed: '{certification.Name}' is not earned through learning.";
        }

        edit.Path.CertificationId = certification.ItemId;

        var result = await paths.SaveAsync(edit.Path, cancellationToken);

        if (!result.Succeeded)
        {
            Forget(services, existing);

            return "Nothing was saved: " + string.Join(" ", result.Errors);
        }

        return Json(new
        {
            message = edit.Path.Enabled
                ? "The path is saved. People who meet its requirements get the certification."
                : "The path is saved, but it does not issue certificates while it is off.",
            path = await ListCertificationPathsTool.DescribeAsync(services, edit.Path, certification, cancellationToken),
        });
    }

    // A refused change is forgotten, so a later change in the same chat message reads the path as stored.
    private static void Forget(IServiceProvider services, CertificationPath path)
    {
        if (path is not null)
        {
            services.GetService<YesSqlSession>()?.Detach(path, CertificationsConstants.CollectionName);
        }
    }

    // The rows of a requirement list; a target is found by id first, then by its exact title among the kind's targets.
    private static List<CertificationRequirementRow> ToRows(IReadOnlyList<JsonElement> items, IReadOnlyList<CertificationPathTarget> targets, IReadOnlyList<CertificationRequirementRow> current, List<string> problems)
    {
        var rows = new List<CertificationRequirementRow>();

        foreach (var item in items)
        {
            var kind = Text(item, "kind");
            var target = Text(item, "target");
            var targetKind = kind switch
            {
                CertificationsConstants.RequirementKinds.CourseCompleted => CertificationPathTargetKind.Course,
                CertificationsConstants.RequirementKinds.AssessmentPassed => CertificationPathTargetKind.Quiz,
                CertificationsConstants.RequirementKinds.CreditsEarned => CertificationPathTargetKind.CreditType,
                _ => (CertificationPathTargetKind?)null,
            };

            if (targetKind is null)
            {
                problems.Add($"'{kind}' is not a requirement kind: use CourseCompleted, AssessmentPassed or CreditsEarned.");

                continue;
            }

            var candidates = targets.Where(candidate => candidate.Kind == targetKind).ToArray();
            var found = candidates.FirstOrDefault(candidate => candidate.Id == target)
                ?? (candidates.Count(candidate => string.Equals(candidate.Title, target, StringComparison.OrdinalIgnoreCase)) == 1
                    ? candidates.Single(candidate => string.Equals(candidate.Title, target, StringComparison.OrdinalIgnoreCase))
                    : null);

            if (found is null)
            {
                problems.Add($"No single {targetKind.Value.ToString().ToLowerInvariant()} is '{target}'.");

                continue;
            }

            var amount = targetKind == CertificationPathTargetKind.CreditType ? ReadNumber(item, "credits") : ReadNumber(item, "minimumGrade");

            if (targetKind == CertificationPathTargetKind.CreditType && amount is not > 0)
            {
                problems.Add($"Say how many credits of '{found.Title}' are needed.");

                continue;
            }

            rows.Add(new CertificationRequirementRow
            {
                Id = current.FirstOrDefault(row => row.Kind == kind && row.TargetId == found.Id)?.Id,
                Kind = kind,
                TargetId = found.Id,
                MinimumGrade = amount,
            });
        }

        return rows;
    }

    private static decimal? ReadNumber(JsonElement item, string name)
        => decimal.TryParse(Text(item, name), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var value) ? value : null;
}

/// <summary>
/// Puts a person on a certification path, as the path's People page does with
/// <see cref="LearningPermissions.ManageEnrollments"/>: the person is enrolled in the path's first courses.
/// </summary>
internal sealed class StartCertificationPathForUserTool : CertificationToolBase
{
    public const string TheName = "startCertificationPathForUser";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Puts a person on a certification path, which enrolls them in its first courses.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "path": { "type": "string", "description": "The path id, or the certification's id or name." },
            "person": { "type": "string", "description": "The person's user name, e-mail or user id." }
          },
          "required": ["path", "person"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => LearningPermissions.ManageEnrollments;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (path, certification) = await FindPathAsync(services, Read(arguments, "path"), cancellationToken);

        if (path is null)
        {
            return "Nothing was started: no certification path matches. listCertificationPaths lists them.";
        }

        var person = await FindPersonAsync(services, Read(arguments, "person"), cancellationToken);

        if (person is null)
        {
            return "Nothing was started: no single person has this user name, e-mail or id.";
        }

        var result = await services.GetRequiredService<ICertificationPathService>().StartAsync(path.ItemId, person.UserId, user.Identity?.Name, cancellationToken);

        if (!result.Succeeded)
        {
            return "Nothing was started: " + string.Join(" ", result.Errors);
        }

        return Json(new
        {
            message = $"'{person.UserName}' is on the path.",
            certification = certification?.Name,
            state = result.Progress?.State.ToString(),
            certificateIssued = result.IssuedRecordId is not null,
        });
    }
}

/// <summary>
/// Checks a person's certification path again now, as the path's People page Check button does with
/// <see cref="LearningPermissions.ManageEnrollments"/>, and issues the certificate when it is earned.
/// </summary>
internal sealed class RecheckCertificationPathTool : CertificationToolBase
{
    public const string TheName = "recheckCertificationPath";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Checks a person's certification path again now and issues the certificate when its requirements are met.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "path": { "type": "string", "description": "The path id, or the certification's id or name." },
            "person": { "type": "string", "description": "The person's user name, e-mail or user id." }
          },
          "required": ["path", "person"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => LearningPermissions.ManageEnrollments;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (path, certification) = await FindPathAsync(services, Read(arguments, "path"), cancellationToken);

        if (path is null)
        {
            return "Nothing was checked: no certification path matches. listCertificationPaths lists them.";
        }

        var person = await FindPersonAsync(services, Read(arguments, "person"), cancellationToken);

        if (person is null)
        {
            return "Nothing was checked: no single person has this user name, e-mail or id.";
        }

        var result = await services.GetRequiredService<ICertificationPathService>().EvaluateAsync(path.ItemId, person.UserId, cancellationToken);

        if (!result.Succeeded)
        {
            return "Nothing was checked: " + string.Join(" ", result.Errors);
        }

        return Json(new
        {
            message = result.IssuedRecordId is null ? "Checked again: nothing new to issue." : "The certificate has been issued.",
            certification = certification?.Name,
            state = result.Progress?.State.ToString(),
            certificateIssued = result.IssuedRecordId is not null,
        });
    }
}

/// <summary>
/// Revokes, from the review of a completed enrollment whose result changed, a certificate that rests on the
/// enrollment, as the review card's action does: <see cref="LearningPermissions.ManageEnrollments"/> on the enrollment,
/// while its review is open.
/// </summary>
internal sealed class RevokeCertificateFromReviewTool : CertificationToolBase
{
    public const string TheName = "revokeCertificateFromReview";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Revokes a certificate that rests on a completed enrollment under review (its result changed after completion). The certificate shows as revoked on its verification page at once; clear the review afterwards. Without a recordId it lists the certificates when there is more than one.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "enrollmentId": { "type": "string", "description": "The enrollment's id or number." },
            "recordId": { "type": "string", "description": "Optional. The certificate record, when more than one rests on the enrollment." }
          },
          "required": ["enrollmentId"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => null;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var enrollment = await FindEnrollmentAsync(services, Read(arguments, "enrollmentId"), cancellationToken);

        if (enrollment is null || !await IsAllowedAsync(services, user, LearningPermissions.ManageEnrollments, enrollment))
        {
            return "Nothing was revoked: no enrollment the user may manage has this id or number.";
        }

        if (!enrollment.NeedsReview)
        {
            return "Nothing was revoked: the enrollment is not under review.";
        }

        var review = services.GetRequiredService<EnrollmentReviewCertifications>();
        var certificates = await review.ListCertificatesAsync(enrollment, cancellationToken);
        var recordId = Read(arguments, "recordId");

        if (recordId is null)
        {
            if (certificates.Count == 0)
            {
                return "Nothing was revoked: no certificate rests on this enrollment.";
            }

            if (certificates.Count > 1)
            {
                return Json(new
                {
                    message = "Nothing was revoked: more than one certificate rests on this enrollment. Call again with the recordId of one.",
                    certificates = certificates.Select(certificate => new { recordId = certificate.RecordId, name = certificate.Name }),
                });
            }

            recordId = certificates[0].RecordId;
        }

        if (!await review.CanRevokeAsync(enrollment, recordId, cancellationToken))
        {
            return "Nothing was revoked: this certificate does not rest on this enrollment.";
        }

        var result = await review.RevokeAsync(enrollment, recordId, user.Identity?.Name, cancellationToken);

        if (!result.Succeeded)
        {
            return "Nothing was revoked: " + string.Join(" ", result.Errors);
        }

        return Json(new
        {
            message = "The certificate is revoked. Clear the review with clearEnrollmentReview when you have recorded your decision.",
            certificate = certificates.FirstOrDefault(certificate => certificate.RecordId == recordId).Name,
        });
    }
}

/// <summary>
/// Takes back the education credits a completed enrollment under review earned, as the review card's action does:
/// <see cref="LearningPermissions.ManageEnrollments"/> on the enrollment, while its review is open.
/// </summary>
internal sealed class ReverseEnrollmentCreditsTool : CertificationToolBase
{
    public const string TheName = "reverseEnrollmentCredits";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Takes back the education credits a completed enrollment under review earned: a reversing entry for each, on the same days, so balances and credit requirements no longer count them. Clear the review afterwards.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "enrollmentId": { "type": "string", "description": "The enrollment's id or number." }
          },
          "required": ["enrollmentId"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => null;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var enrollment = await FindEnrollmentAsync(services, Read(arguments, "enrollmentId"), cancellationToken);

        if (enrollment is null || !await IsAllowedAsync(services, user, LearningPermissions.ManageEnrollments, enrollment))
        {
            return "Nothing was taken back: no enrollment the user may manage has this id or number.";
        }

        if (!enrollment.NeedsReview)
        {
            return "Nothing was taken back: the enrollment is not under review.";
        }

        var review = services.GetRequiredService<EnrollmentReviewCertifications>();
        var credits = await review.ListCreditsAsync(enrollment, cancellationToken);

        if (credits.Count == 0)
        {
            return "Nothing was taken back: this enrollment has no credits left to take back.";
        }

        var count = await review.ReverseCreditsAsync(enrollment, user.Identity?.Name, cancellationToken);

        return Json(new
        {
            message = count > 0
                ? "The credits of this enrollment are taken back. Clear the review with clearEnrollmentReview when you have recorded your decision."
                : "These credits were already taken back.",
            entries = count,
            credits = credits.Sum(entry => entry.Amount),
        });
    }
}
