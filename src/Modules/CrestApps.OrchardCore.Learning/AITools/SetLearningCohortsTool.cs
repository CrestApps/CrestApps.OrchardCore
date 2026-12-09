using System.Security.Claims;
using CrestApps.OrchardCore.Learning.Cohorts;
using CrestApps.OrchardCore.Learning.Core.AI;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Users;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Learning.AITools;

/// <summary>
/// Links a course or a learning path to cohorts, as the Cohorts card of its editor does: the members of a newly linked
/// cohort are enrolled now, the members of an unlinked one lose what it gave them, and people who join later are
/// enrolled as they join. It needs <see cref="LearningPermissions.ManageEnrollments"/> (the card's permission) and
/// <see cref="CommonPermissions.EditContent"/> on the item (the editor's).
/// </summary>
internal sealed class SetLearningCohortsTool : LearningToolBase
{
    public const string TheName = "setLearningCohorts";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Sets the cohorts linked to a course or learning path: the members of a newly linked cohort are enrolled now and as they join; the members of an unlinked cohort lose the access it gave them. The list replaces the linked cohorts; an empty list unlinks all.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "contentItemId": { "type": "string", "description": "The course's or learning path's content item id." },
            "cohorts": { "type": "array", "items": { "type": "string" }, "description": "The cohorts to link, by id or name. They replace the linked cohorts; an empty list unlinks all." }
          },
          "required": ["contentItemId", "cohorts"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => LearningPermissions.ManageEnrollments;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var id = Read(arguments, "contentItemId");
        var contentManager = services.GetRequiredService<IContentManager>();
        var sync = services.GetRequiredService<CohortLearningSync>();
        var published = id is null ? null : await contentManager.GetAsync(id, VersionOptions.Published);

        if (published is null || sync.FindTarget(published) is null)
        {
            return $"Nothing was changed: '{id}' is not a published course or learning path.";
        }

        if (!await IsAllowedAsync(services, user, CommonPermissions.EditContent, published))
        {
            return Denied(CommonPermissions.EditContent);
        }

        var cohortService = services.GetRequiredService<ICohortService>();
        var known = await cohortService.ListAsync(cancellationToken: cancellationToken);
        var chosen = new List<string>();
        var unknown = new List<string>();

        foreach (var wanted in ReadList(arguments, "cohorts") ?? [])
        {
            var cohort = known.FirstOrDefault(candidate => candidate.CohortId == wanted)
                ?? known.SingleOrDefault(candidate => string.Equals(candidate.Name, wanted, StringComparison.OrdinalIgnoreCase));

            if (cohort is null)
            {
                unknown.Add(wanted);
            }
            else if (!chosen.Contains(cohort.CohortId))
            {
                chosen.Add(cohort.CohortId);
            }
        }

        if (unknown.Count > 0)
        {
            return $"Nothing was changed: these are not cohorts: {string.Join(", ", unknown)}.";
        }

        var callerId = UserIdOf(user);

        // The published version is what the cohorts apply from; a draft gets the same cohorts, so publishing it later
        // keeps them.
        var latest = await contentManager.GetAsync(id, VersionOptions.Latest);

        foreach (var version in new[] { published, latest }.Where(version => version is not null).DistinctBy(version => version.ContentItemVersionId))
        {
            version.Alter<LearningCohortsPart>(part =>
            {
                part.CohortIds = [.. chosen];
                part.LinkedBy = callerId;
            });

            await contentManager.UpdateAsync(version);
        }

        await sync.ApplyAsync(id, callerId, cancellationToken);

        var link = await sync.FindLinkAsync(id, cancellationToken);

        // The sync applies a change only for someone who may manage enrollments, judged on the stored user and roles.
        if (!(link?.CohortIds ?? []).Order(StringComparer.Ordinal).SequenceEqual(chosen.Order(StringComparer.Ordinal), StringComparer.Ordinal))
        {
            return "Nothing was applied: the cohorts are saved on the item, but nobody was enrolled or removed, because the user's account may not manage enrollments. Someone who may manage enrollments must publish the item again.";
        }

        var linked = new List<object>();

        foreach (var cohortId in link?.CohortIds ?? [])
        {
            linked.Add(new
            {
                id = cohortId,
                name = known.FirstOrDefault(cohort => cohort.CohortId == cohortId)?.Name ?? cohortId,
                members = await cohortService.CountMembersAsync(cohortId, cancellationToken),
            });
        }

        return Json(new
        {
            message = chosen.Count == 0
                ? "No cohort is linked now; the people the cohorts enrolled lose the access they gave."
                : "The cohorts are linked: their members are enrolled, and people who join later are enrolled as they join.",
            title = published.DisplayText,
            linked,
        });
    }
}
