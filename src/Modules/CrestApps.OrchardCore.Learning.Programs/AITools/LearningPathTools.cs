using System.Security.Claims;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Programs.Core;
using CrestApps.OrchardCore.Learning.Programs.Models;
using CrestApps.OrchardCore.Learning.Programs.Services;
using CrestApps.OrchardCore.Learning.Programs.ViewModels;
using CrestApps.OrchardCore.Learning.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;
using OrchardCore.Title.Models;

namespace CrestApps.OrchardCore.Learning.Programs.AITools;

/// <summary>
/// Lists the people on a learning path by state with their current stage, as the path's People page does: it needs
/// Edit content on the path and Manage enrollments on each of its courses.
/// </summary>
internal sealed class ListLearningPathPeopleTool : ProgramsToolBase
{
    public const string TheName = "listLearningPathPeople";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Lists the people on a learning path, in progress or completed, with the stage each is on, how many of its courses they completed, and when they started, are due and completed.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "pathId": { "type": "string", "description": "The learning path's content item id." },
            "state": { "type": "string", "enum": ["InProgress", "Completed"], "description": "Optional. Only the people in this state." },
            "page": { "type": "integer", "description": "Optional. The page, from 1." },
            "pageSize": { "type": "integer", "description": "Optional. 1 to 50; 20 by default." }
          },
          "required": ["pathId"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => null;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (path, refusal) = await services.GetRequiredService<LearningPathAdmin>().FindManagedAsync(user, Read(arguments, "pathId"), VersionOptions.Latest);

        if (refusal == LearningPathRefusal.NotFound)
        {
            return "Nothing was found: no learning path has this id.";
        }

        if (refusal != LearningPathRefusal.None)
        {
            return "Nothing was listed: the user may not manage this path's people. It needs to edit the path and to manage the enrollments of each of its courses.";
        }

        LearningPathState? state = null;

        if (Read(arguments, "state") is { } stateText)
        {
            if (!Enum.TryParse<LearningPathState>(stateText, ignoreCase: true, out var parsed))
            {
                return $"Nothing was listed: '{stateText}' is not a state. Use InProgress or Completed.";
            }

            state = parsed;
        }

        var pageSize = Math.Clamp(ReadInt(arguments, "pageSize") ?? 20, 1, 50);
        var page = Math.Max(1, ReadInt(arguments, "page") ?? 1);
        var (count, items) = await services.GetRequiredService<ILearningPathService>().PageAsync(path.ContentItemId, state, (page - 1) * pageSize, pageSize, cancellationToken);
        var names = await NamesAsync(services, items.Select(item => item.UserId), cancellationToken);
        var stageCount = path.TryGet<LearningPathPart>(out var part) ? LearningPathRules.Stages(part).Count : 0;
        var people = new List<object>();

        foreach (var progress in items)
        {
            people.Add(new
            {
                person = names.TryGetValue(progress.UserId ?? string.Empty, out var name) ? name : progress.UserId,
                state = progress.State.ToString(),
                stage = progress.State == LearningPathState.Completed ? stageCount : Math.Min(progress.OpenedStage + 1, stageCount),
                stageCount,
                completedCourses = progress.CompletedCourseIds.Count,
                started = await LocalAsync(services, progress.StartedUtc),
                due = await LocalAsync(services, progress.DueUtc),
                completed = await LocalAsync(services, progress.CompletedUtc),
            });
        }

        return Json(new
        {
            path = path.DisplayText,
            timeZone = await TimeZoneAsync(services),
            total = count,
            page,
            truncated = page * pageSize < count,
            people,
        });
    }
}

/// <summary>
/// Sets a learning path's stages as the path editor does: course sets joined by then, and or or, each completed by all,
/// any one or a number of its courses, and whether people may start the path themselves. The change is published unless
/// the caller asks for a draft or may not publish, when it is saved as a draft of the path.
/// </summary>
internal sealed class SaveLearningPathTool : ProgramsToolBase
{
    public const string TheName = "saveLearningPath";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Creates a learning path (no pathId, a title) or changes one (pathId), and sets its stages: an ordered list of course sets, each joined to the one before by Then (a new stage), And or Or, and completed by All, Any one or AtLeast a number of its courses; and whether people may start the path themselves. The sets replace the path's sets. Returns the path's id. Published unless publish is false, the user may not publish, or the path has unpublished changes or was never published, when it is saved as a draft.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "pathId": { "type": "string", "description": "The learning path's content item id. Leave it out, and give a title, to create a new path." },
            "title": { "type": "string", "description": "With no pathId: the new learning path's title." },
            "sets": {
              "type": "array",
              "description": "Optional. The course sets in order; they replace the path's sets.",
              "items": {
                "type": "object",
                "properties": {
                  "title": { "type": "string", "description": "The set's title." },
                  "connector": { "type": "string", "enum": ["Then", "And", "Or"], "description": "How the set joins the one before; the first set is always Then." },
                  "join": { "type": "string", "enum": ["All", "Any", "AtLeast"], "description": "How many of its courses complete the set." },
                  "minimumCount": { "type": "integer", "description": "With AtLeast: how many courses complete the set." },
                  "courseIds": { "type": "array", "items": { "type": "string" }, "description": "The ids of the set's courses." }
                },
                "additionalProperties": false
              }
            },
            "allowSelfStart": { "type": "boolean", "description": "Optional. Whether people may start the path themselves." },
            "publish": { "type": "boolean", "description": "Optional. Left out, the change is published when the user may publish and the path has no unpublished changes, else saved as a draft. True publishes it (needs Publish content), also a path that was never published; false saves it as a draft." }
          },
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => null;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var contentManager = services.GetRequiredService<IContentManager>();
        var pathId = Read(arguments, "pathId");
        var isNew = pathId is null;
        ContentItem path;
        LearningPathPart part;

        if (isNew)
        {
            var title = Read(arguments, "title");

            if (title is null)
            {
                return "Nothing was saved: give the pathId of the learning path to change, or a title to create a new one.";
            }

            var probe = new ContentItem { ContentType = ProgramsConstants.LearningPathContentType, Owner = user.FindFirstValue(ClaimTypes.NameIdentifier) };

            if (!await IsAllowedAsync(services, user, CommonPermissions.EditContent, probe))
            {
                return Denied(CommonPermissions.EditContent);
            }

            path = await contentManager.NewAsync(ProgramsConstants.LearningPathContentType);
            path.Owner = probe.Owner;
            path.Author = user.Identity?.Name;
            path.DisplayText = title;
            path.Alter<TitlePart>(titlePart => titlePart.Title = title);
            part = path.GetOrCreate<LearningPathPart>();
        }
        else
        {
            path = await contentManager.GetAsync(pathId, VersionOptions.Latest);

            if (path is null || !path.TryGet(out part))
            {
                return "Nothing was saved: no learning path has this id.";
            }

            if (!await IsAllowedAsync(services, user, CommonPermissions.EditContent, path))
            {
                return Denied(CommonPermissions.EditContent);
            }
        }

        // Published unless publish is false; asked to publish outright, a user who may not publish is refused, and left
        // out, their change is saved as a draft for someone who may publish it. A draft with other unpublished changes is
        // never published along with this one.
        var askedToPublish = ReadBool(arguments, "publish");
        var mayPublish = askedToPublish != false && await IsAllowedAsync(services, user, CommonPermissions.PublishContent, path);

        if (askedToPublish == true && !mayPublish)
        {
            return Denied(CommonPermissions.PublishContent);
        }

        var liveVersion = isNew || path.Published ? path : await contentManager.GetAsync(pathId, VersionOptions.Published);

        if (askedToPublish == true && liveVersion is not null && liveVersion.ContentItemVersionId != path.ContentItemVersionId)
        {
            return "Nothing was saved: the learning path has unpublished changes, and publishing this change would publish them too. Publish or discard the draft first, or leave publish out to save the change in the draft.";
        }

        var published = mayPublish;
        var draftBecauseNotAllowed = askedToPublish is null && !mayPublish;

        var sets = part.Sets.Select(set => new LearningPathSetEditViewModel
        {
            Id = set.Id,
            Title = set.Title,
            Connector = set.Connector,
            Join = set.Join,
            MinimumCount = set.MinimumCount,
            CourseIds = [.. set.CourseIds],
        }).ToList();

        if (ReadObjects(arguments, "sets") is { } posted)
        {
            sets = [];

            foreach (var set in posted)
            {
                var connector = LearningPathConnector.Then;
                var join = LearningPathSetJoin.All;

                if ((Text(set, "connector") is { } connectorText && !Enum.TryParse(connectorText, ignoreCase: true, out connector))
                    || (Text(set, "join") is { } joinText && !Enum.TryParse(joinText, ignoreCase: true, out join)))
                {
                    return "Nothing was saved: a set's connector is Then, And or Or, and its join is All, Any or AtLeast.";
                }

                sets.Add(new LearningPathSetEditViewModel
                {
                    Title = Text(set, "title"),
                    Connector = connector,
                    Join = join,
                    MinimumCount = int.TryParse(Text(set, "minimumCount"), out var minimum) ? minimum : 0,
                    CourseIds = set.TryGetProperty("courseIds", out var courseIds) && courseIds.ValueKind == System.Text.Json.JsonValueKind.Array
                        ? [.. courseIds.EnumerateArray().Select(id => id.ToString().Trim())]
                        : [],
                });
            }
        }

        var courseStructure = services.GetRequiredService<ICourseStructureService>();
        var unknown = new List<string>();

        foreach (var courseId in sets.SelectMany(set => set.CourseIds).Distinct(StringComparer.Ordinal).Where(id => !string.IsNullOrWhiteSpace(id)))
        {
            if (await courseStructure.GetCourseAsync(courseId) is null)
            {
                unknown.Add(courseId);
            }
        }

        if (unknown.Count > 0)
        {
            return $"Nothing was saved: these are not published courses: {string.Join(", ", unknown)}.";
        }

        var admin = services.GetRequiredService<LearningPathAdmin>();
        var allowSelfStart = ReadBool(arguments, "allowSelfStart") ?? part.AllowSelfStart;

        // The editor's rules are checked on a copy first, so a refused change leaves no draft behind.
        var errors = admin.ApplySets(new LearningPathPart(), sets, allowSelfStart);

        if (errors.Count > 0)
        {
            return "Nothing was saved: " + string.Join(" ", errors);
        }

        if (isNew)
        {
            admin.ApplySets(part, sets, allowSelfStart);
            path.Apply(part);

            var validation = await contentManager.ValidateAsync(path);

            if (!validation.Succeeded)
            {
                return "Nothing was saved: " + string.Join(" ", validation.Errors.Select(error => error.ErrorMessage));
            }

            if (!await contentManager.CreateAsync(path, published ? VersionOptions.Published : VersionOptions.Draft))
            {
                return "Nothing was saved: the site refused to create the learning path.";
            }
        }
        else
        {
            var result = await services.GetRequiredService<CourseContentSaver>().SaveAsync(user, path, saveAsDraft: askedToPublish == false, item =>
            {
                var edited = item.GetOrCreate<LearningPathPart>();
                var refused = admin.ApplySets(edited, sets, allowSelfStart);

                item.Apply(edited);

                return Task.FromResult(refused);
            });

            if (!result.Succeeded)
            {
                return "Nothing was saved: " + string.Join(" ", result.Errors);
            }

            path = result.Item;
            part = path.GetOrCreate<LearningPathPart>();

            // Asked to publish a path that was never published: the draft is the path, so it goes live as asked.
            published = result.Published || (askedToPublish == true && liveVersion is null && await contentManager.PublishAsync(path));
        }

        return Json(new
        {
            message = (isNew ? "The learning path is created" : "The learning path is saved")
                + (published
                    ? " and published."
                    : draftBecauseNotAllowed
                        ? " as a draft, because the user may not publish learning paths; someone who may publish must publish it."
                        : askedToPublish == false
                            ? " as a draft; publish it to apply the change."
                            : " in its draft, because it has other unpublished changes or was never published; publish it when the draft is ready."),
            published,
            pathId = path.ContentItemId,
            path = path.DisplayText,
            allowSelfStart = part.AllowSelfStart,
            stages = LearningPathRules.Stages(part).Select((stage, index) => new
            {
                stage = index + 1,
                sets = stage.Select(set => new
                {
                    title = set.Title,
                    connector = set.Connector.ToString(),
                    join = set.Join.ToString(),
                    minimumCount = set.MinimumCount,
                    courseIds = set.CourseIds,
                }),
            }),
        });
    }
}

/// <summary>
/// Starts a person on a learning path as the path's Start button does, which enrolls them in its first stage. It needs
/// Edit content on the path and Manage enrollments on each of its courses.
/// </summary>
internal sealed class StartLearningPathForUserTool : ProgramsToolBase
{
    public const string TheName = "startLearningPathForUser";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Starts a person on a published learning path, which enrolls them in the courses of its first stage. A person already on the path stays on it.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "pathId": { "type": "string", "description": "The learning path's content item id." },
            "person": { "type": "string", "description": "The person's user name, e-mail or user id." }
          },
          "required": ["pathId", "person"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => null;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var admin = services.GetRequiredService<LearningPathAdmin>();
        var pathId = Read(arguments, "pathId");
        var (path, refusal) = await admin.FindManagedAsync(user, pathId, VersionOptions.Published);

        if (refusal == LearningPathRefusal.NotFound)
        {
            return "Nothing was done: no published learning path has this id.";
        }

        if (refusal != LearningPathRefusal.None)
        {
            return "Nothing was done: the user may not start people on this path. It needs to edit the path and to manage the enrollments of each of its courses.";
        }

        var person = Read(arguments, "person");
        var found = await FindPersonAsync(services, person, cancellationToken);

        if (found is null)
        {
            return $"Nothing was done: no single person has the user name, e-mail or id '{person}'.";
        }

        var (result, _) = await admin.StartForUserAsync(user, path.ContentItemId, found.UserId, cancellationToken);

        if (result?.Progress is null)
        {
            return "Nothing was done: " + (result?.Error ?? "the path could not be started.");
        }

        return Json(new
        {
            message = result.Created ? "The person is on the path; they are enrolled in its first courses." : "The person was already on the path.",
            path = path.DisplayText,
            person = string.IsNullOrWhiteSpace(found.DisplayName) ? found.UserName : found.DisplayName,
            state = result.Progress.State.ToString(),
        });
    }
}

/// <summary>
/// For the signed-in learner: what is required of them with due dates and states, and the learning paths they are on
/// with their progress, as their Required learning page shows them.
/// </summary>
internal sealed class GetMyRequiredLearningTool : ProgramsToolBase
{
    public const string TheName = "getMyRequiredLearning";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "For the signed-in learner: what is required of them (courses, learning paths, certification paths) with the state and due date, open items first, and the learning paths they are on with the stage they reached.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {},
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => LearningPermissions.AccessLearning;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var reader = services.GetRequiredService<MyRequiredLearningReader>();
        var userId = UserIdOf(user);
        var required = new List<object>();
        var paths = new List<object>();

        foreach (var item in await reader.ListRequiredAsync(userId, cancellationToken))
        {
            required.Add(new
            {
                name = item.Name,
                kind = item.TargetKind,
                id = item.TargetId,
                state = item.Assignment.State.ToString(),
                due = await LocalAsync(services, item.Assignment.DueUtc),
                completed = await LocalAsync(services, item.Assignment.CompletedUtc),
                exemptBecause = item.Assignment.Exemption?.Reason,
            });
        }

        foreach (var item in await reader.ListPathsAsync(userId, cancellationToken))
        {
            paths.Add(new
            {
                title = item.Path.DisplayText,
                id = item.Path.ContentItemId,
                state = item.Progress.State.ToString(),
                stage = item.Progress.State == LearningPathState.Completed ? item.StageCount : Math.Min(item.Progress.OpenedStage + 1, item.StageCount),
                stageCount = item.StageCount,
                due = await LocalAsync(services, item.Progress.DueUtc),
                completed = await LocalAsync(services, item.Progress.CompletedUtc),
                link = await DisplayUrlAsync(services, item.Path),
            });
        }

        if (required.Count == 0 && paths.Count == 0)
        {
            return "Nothing is required of the learner, and they are on no learning path.";
        }

        return Json(new
        {
            timeZone = await TimeZoneAsync(services),
            required,
            paths,
        });
    }
}

/// <summary>
/// Starts the signed-in learner on a learning path that allows self-start, as the path page's Start button does. A path
/// with a course that needs a key or an approval is refused.
/// </summary>
internal sealed class StartMyLearningPathTool : ProgramsToolBase
{
    public const string TheName = "startMyLearningPath";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Starts the signed-in learner on a published learning path that allows people to start it themselves, which enrolls them in its first courses. A path with a course that needs an enrollment key or an approval can't be started this way.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "pathId": { "type": "string", "description": "The learning path's content item id." }
          },
          "required": ["pathId"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => LearningPermissions.AccessLearning;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (result, refusal) = await services.GetRequiredService<LearningPathAdmin>().StartSelfAsync(user, Read(arguments, "pathId"), cancellationToken);

        if (refusal == LearningPathRefusal.NotFound)
        {
            return "Nothing was done: the path was not found, or it does not let people start it themselves.";
        }

        if (refusal == LearningPathRefusal.CourseNotOpen)
        {
            return "Nothing was done: this path holds a course you can't enroll in yourself. Ask a learning administrator to start you on it.";
        }

        if (result.Progress is null)
        {
            return "Nothing was done: " + result.Error;
        }

        return Json(new
        {
            message = result.Created ? "You are on the path. Its first courses are in My courses." : "You were already on the path.",
            state = result.Progress.State.ToString(),
        });
    }
}
