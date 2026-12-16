using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Skills.AI;

/// <summary>
/// Returns a person's skills and certificates through the assignment and certificate services: the skills given to
/// them, whether each counts today (an enabled skill, in its dates, with a valid certificate when it requires one), the
/// skills that count through a linked record (a staff member and their user are one skill holder) and their
/// certificates. With <see cref="SkillsPermissions.ViewSkills"/> it answers for anyone. Without it, as on the staff
/// profile, it answers only for the signed-in person (their user or a record linked to it, such as their staff member)
/// and for the people they manage (the subject's provider decides, such as a manager's staff scope); for anybody else it
/// says the same whether the person exists or not.
/// </summary>
internal sealed class GetSubjectSkillsTool : SkillsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "getSubjectSkills";

    /// <summary>
    /// The answer to a caller without <see cref="SkillsPermissions.ViewSkills"/> who names somebody they may not see.
    /// </summary>
    public const string OnlyOwnMessage = "Nothing was found: without the View skills permission, you can see only your own skills and those of the people you manage.";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
    """ + SubjectProperties + """
      },
      "required": [],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Returns the skills a person holds (proficiency and effective dates, and whether each counts today) and their certificates, for a user or a staff member. Leave subjectKind and subjectId out for the signed-in user's own skills. Without View skills, it answers only for the user and the people they manage.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission RequiredPermission => SkillsPermissions.ViewSkills;

    /// <inheritdoc/>
    /// <remarks>Anyone signed in may ask about themselves; each other subject is checked when the tool runs.</remarks>
    protected override Task<bool> IsAllowedAsync(IServiceProvider services, IAuthorizationService authorizationService, ClaimsPrincipal caller, CancellationToken cancellationToken)
        => Task.FromResult(true);

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var canSeeEveryone = await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(caller, SkillsPermissions.ViewSkills);
        var callerId = caller.FindFirstValue(ClaimTypes.NameIdentifier);
        var forSelf = ReadString(arguments, "subjectKind") is null && ReadString(arguments, "subjectId") is null;

        if (forSelf && string.IsNullOrEmpty(callerId))
        {
            return "Nothing was found: give subjectKind and subjectId.";
        }

        var lookup = await FindSubjectAsync(
            forSelf ? new AIFunctionArguments { ["subjectKind"] = SkillSubjectKind.User, ["subjectId"] = callerId } : arguments,
            services,
            caller,
            forChange: false,
            cancellationToken);

        if (lookup.Error is not null)
        {
            return canSeeEveryone || forSelf ? lookup.Error : OnlyOwnMessage;
        }

        if (!canSeeEveryone && !await IsOwnOrManagedAsync(services, caller, callerId, lookup.Subject, cancellationToken))
        {
            return OnlyOwnMessage;
        }

        var assignmentService = services.GetRequiredService<ISkillAssignmentService>();
        var today = await GetTodayAsync(services);
        var skills = await SkillsToolResults.GetSkillsAsync(services, cancellationToken);
        var certifications = await SkillsToolResults.GetCertificationsAsync(services, cancellationToken);
        var own = await assignmentService.GetAssignmentsAsync(lookup.Subject, cancellationToken);
        var effective = await assignmentService.GetEffectiveAsync(lookup.Subject, today, cancellationToken);
        var certificates = await services.GetRequiredService<ICertificationRecordService>().GetForSubjectAsync(lookup.Subject, cancellationToken);
        var names = new Dictionary<string, string>(StringComparer.Ordinal) { [lookup.Subject.Key] = lookup.Name };
        var certificateResults = new List<object>();

        foreach (var record in certificates)
        {
            certificateResults.Add(await SkillsToolResults.CertificateAsync(services, record, certifications, names, today, includeNotes: canSeeEveryone));
        }

        return Json(new
        {
            subject = new { kind = lookup.Subject.Kind, id = lookup.Subject.Id, name = lookup.Name },
            today = SkillsToolResults.Date(today),
            skills = own.OrderBy(assignment => skills.TryGetValue(assignment.SkillId, out var skill) ? skill.Name : assignment.SkillId, StringComparer.CurrentCultureIgnoreCase).Select(assignment => new
            {
                skillId = assignment.SkillId,
                skillName = skills.TryGetValue(assignment.SkillId, out var skill) ? skill.Name : null,
                proficiency = assignment.Proficiency,
                effectiveFrom = SkillsToolResults.Date(assignment.EffectiveFrom),
                effectiveTo = SkillsToolResults.Date(assignment.EffectiveTo),
                countsToday = effective.Any(held => held.SkillId == assignment.SkillId && held.Subject == lookup.Subject),
            }),
            throughLinkedRecord = effective.Where(held => held.Subject != lookup.Subject).Select(held => new
            {
                skillId = held.SkillId,
                skillName = skills.TryGetValue(held.SkillId, out var skill) ? skill.Name : null,
                proficiency = held.Proficiency,
                heldAs = held.SubjectKind,
                heldById = held.SubjectId,
            }),
            certificates = certificateResults,
        });
    }

    // The caller's own user, a record linked to it (such as their staff member), or someone the subject's provider says
    // they manage.
    private static async Task<bool> IsOwnOrManagedAsync(IServiceProvider services, ClaimsPrincipal caller, string callerId, SkillSubject subject, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrEmpty(callerId))
        {
            var self = SkillSubject.User(callerId);

            if (subject == self)
            {
                return true;
            }

            foreach (var links in services.GetServices<ISkillSubjectLinkProvider>())
            {
                if ((await links.GetLinkedSubjectsAsync(self, cancellationToken)).Contains(subject))
                {
                    return true;
                }
            }
        }

        // A user account has no manager of its own (the user subject's provider lets anyone who may assign skills change
        // it), so only the records that have one, such as a staff member in the caller's staff scope, count as managed.
        if (subject.Kind == SkillSubjectKind.User)
        {
            return false;
        }

        var provider = services.GetServices<ISkillSubjectProvider>().FirstOrDefault(item => item.Kind == subject.Kind);

        return provider is not null && await provider.CanManageAsync(caller, subject.Id, cancellationToken);
    }
}
