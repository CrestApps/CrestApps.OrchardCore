using System.Globalization;
using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Api;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Projects.Api;

/// <summary>
/// The projects API, <c>api/projects/v1</c>: list, read, create and change projects; list, read, add and change their
/// tasks and move them through their statuses; and the time on a project's tasks. Every call is narrowed to the projects
/// the caller may see (<see cref="IProjectAccessService"/>), as the project pages are, and a project out of scope is not
/// found. Writes go through <see cref="IProjectService"/> and <see cref="IProjectTaskService"/>, so the locks, rules and
/// life cycles of the pages apply, and the observers (workflows, webhooks, audit trail) hear of them. A project's money
/// is in the answers only for callers with <see cref="ProjectsPermissions.ViewProjectFinancials"/>.
/// </summary>
internal static class ProjectsApiEndpoints
{
    public const string Prefix = "api/projects/v1";

    public const string Tag = "Projects";

    // The duration of a new task when none is given: a working day.
    private const int DefaultTaskMinutes = 480;

    public static IEndpointRouteBuilder MapProjectsApi(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapModuleApi(Prefix, Tag);

        group.MapGet("projects", ListAsync)
            .WithName("ListProjects")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesValidationProblem()
            .WithSummary("Lists the projects the caller may see, newest first: searched by number or name, and filtered by status, account or manager.");

        group.MapGet("projects/{projectId}", GetAsync)
            .WithName("GetProject")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Gets a project by its id or number, with its phases and schedule; with its budget for callers who may see its money.");

        group.MapPost("projects", CreateAsync)
            .WithName("CreateProject")
            .WithIdempotency()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesValidationProblem()
            .WithSummary("Creates a project in planning, from a template when one is named.");

        group.MapPatch("projects/{projectId}", UpdateAsync)
            .WithName("UpdateProject")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesValidationProblem()
            .WithSummary("Changes a project's values, health and team, and moves it to another status its life cycle allows; closing takes the close checks or a reason.");

        group.MapGet("projects/{projectId}/time", TimeAsync)
            .WithName("GetProjectTime")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Gets the time logged and approved on a project's tasks against their estimates; with the cost of the approved time for callers who may see the project's money.");

        group.MapGet("projects/{projectId}/tasks", ListTasksAsync)
            .WithName("ListProjectTasks")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Lists a project's tasks and milestones in their order.");

        group.MapGet("projects/{projectId}/tasks/{taskId}", GetTaskAsync)
            .WithName("GetProjectTask")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Gets a task of a project by its id or number.");

        group.MapPost("projects/{projectId}/tasks", CreateTaskAsync)
            .WithName("CreateProjectTask")
            .WithIdempotency()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesValidationProblem()
            .WithSummary("Adds a task or milestone to a project and works out its schedule again.");

        group.MapPatch("projects/{projectId}/tasks/{taskId}", UpdateTaskAsync)
            .WithName("UpdateProjectTask")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesValidationProblem()
            .WithSummary("Changes a task: its title, phase, people, effort, dependencies or pin; the schedule is worked out again.");

        group.MapPost("projects/{projectId}/tasks/{taskId}/status", SetTaskStatusAsync)
            .WithName("SetProjectTaskStatus")
            .WithIdempotency()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesValidationProblem()
            .WithSummary("Moves a task to a status; completing a milestone achieves it. The assignee moves their own task.");

        return routes;
    }

    internal static async Task<Results<Ok<ProjectApiPage<ProjectApiModel>>, ProblemHttpResult, ValidationProblem>> ListAsync(
        string q,
        string status,
        string accountId,
        string manager,
        int? skip,
        int? take,
        HttpContext httpContext,
        IProjectAccessService access,
        IProjectService projects)
    {
        var cancellationToken = httpContext.RequestAborted;
        ProjectStatus? statusFilter = null;

        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!TryParse<ProjectStatus>(status, out var parsed))
            {
                return ApiProblems.Validation(nameof(status), "Give a status from Planning, Active, OnHold, Completed, Closed and Cancelled.");
            }

            statusFilter = parsed;
        }

        if (await access.GetScopeAsync(httpContext.User, cancellationToken) is not { } scope)
        {
            return ApiProblems.Forbidden();
        }

        var pageSkip = ProjectApiPaging.ClampSkip(skip);
        var pageTake = ProjectApiPaging.ClampTake(take);
        var (items, total) = await projects.ListAsync(scope, new ProjectListQuery
        {
            Search = string.IsNullOrWhiteSpace(q) ? null : q.Trim(),
            Status = statusFilter,
            AccountId = Empty(accountId),
            ManagerUserId = Empty(manager) is "me" ? UserIdOf(httpContext.User) : Empty(manager),
            Skip = pageSkip,
            Take = pageTake,
        }, cancellationToken);

        var models = new List<ProjectApiModel>(items.Count);

        foreach (var project in items)
        {
            models.Add(ProjectApiModel.From(project, await access.CanViewFinancialsAsync(httpContext.User, project, cancellationToken)));
        }

        return TypedResults.Ok(new ProjectApiPage<ProjectApiModel>(models, total, pageSkip, pageTake));
    }

    internal static async Task<Results<Ok<ProjectApiModel>, ProblemHttpResult>> GetAsync(
        string projectId,
        HttpContext httpContext,
        IProjectAccessService access,
        ProjectStore store)
    {
        if (await VisibleAsync(projectId, httpContext, access, store) is not { } project)
        {
            return ApiProblems.NotFound();
        }

        return TypedResults.Ok(ProjectApiModel.From(project, await access.CanViewFinancialsAsync(httpContext.User, project, httpContext.RequestAborted)));
    }

    internal static async Task<Results<Created<ProjectApiModel>, ProblemHttpResult, ValidationProblem>> CreateAsync(
        ProjectApiCreateRequest request,
        HttpContext httpContext,
        IAuthorizationService authorizationService,
        IProjectAccessService access,
        ICatalogManager<Project> manager,
        IProjectService projects,
        ILocalClock localClock,
        IServiceProvider services)
    {
        var cancellationToken = httpContext.RequestAborted;

        if (request is null)
        {
            return ApiProblems.Validation("body", "Send the project as JSON.");
        }

        if (!await authorizationService.AuthorizeAsync(httpContext.User, ProjectsPermissions.ManageProjects))
        {
            return ApiProblems.Forbidden();
        }

        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var project = await manager.NewAsync(cancellationToken: cancellationToken);

        project.Name = request.Name?.Trim();
        project.Description = Empty(request.Description);
        project.TypeId = Empty(request.TypeId);
        project.AccountId = Empty(request.AccountId);
        project.HoursScheduleId = Empty(request.HoursScheduleId);
        project.ManagerUserId = Empty(request.ManagerUserId) ?? UserIdOf(httpContext.User);
        project.AgreementId = Empty(request.AgreementId);
        project.Currency = Empty(request.Currency);
        project.Team = Team(request.Team) ?? [];

        await CheckReferencesAsync(services.GetRequiredService<ProjectReferenceCheck>(), httpContext, null, null, request.AccountId, request.AgreementId, errors);

        if (Empty(request.StartDate) is { } start)
        {
            if (ProjectApiDates.TryParse(start, out var day))
            {
                project.StartDate = day;
            }
            else
            {
                errors[nameof(request.StartDate)] = ["Give the start as yyyy-MM-dd."];
            }
        }
        else if (project.StartDate == default)
        {
            project.StartDate = DateOnly.FromDateTime((await localClock.GetLocalNowAsync()).DateTime);
        }

        if (Empty(request.TargetEndDate) is { } end)
        {
            if (ProjectApiDates.TryParse(end, out var day))
            {
                project.TargetEndDate = day;
            }
            else
            {
                errors[nameof(request.TargetEndDate)] = ["Give the target end as yyyy-MM-dd."];
            }
        }

        if (Empty(request.BillingMethod) is { } billing)
        {
            if (TryParse<ProjectBillingMethod>(billing, out var method))
            {
                project.BillingMethod = method;
            }
            else
            {
                errors[nameof(request.BillingMethod)] = ["Give the billing method as TimeAndMaterials, FixedPrice, Retainer or NonBillable."];
            }
        }

        var templates = Empty(request.TemplateId) is null ? null : services.GetService<IProjectTemplateService>();

        if (Empty(request.TemplateId) is not null && templates is null)
        {
            errors[nameof(request.TemplateId)] = ["Projects can't be made from templates on this site."];
        }

        if (errors.Count > 0)
        {
            return ApiProblems.Validation(errors);
        }

        var result = templates is null
            ? await projects.CreateAsync(project, cancellationToken)
            : await templates.CreateProjectAsync(request.TemplateId.Trim(), project, cancellationToken);

        if (!result.Succeeded)
        {
            return Refused(result.Errors);
        }

        var created = result.Value;

        return TypedResults.Created(
            $"{httpContext.Request.PathBase}/{Prefix}/projects/{created.ItemId}",
            ProjectApiModel.From(created, await access.CanViewFinancialsAsync(httpContext.User, created, cancellationToken)));
    }

    internal static async Task<Results<Ok<ProjectApiModel>, ProblemHttpResult, ValidationProblem>> UpdateAsync(
        string projectId,
        ProjectApiUpdateRequest request,
        HttpContext httpContext,
        IProjectAccessService access,
        ProjectStore store,
        IProjectService projects,
        IProjectScheduleService schedule,
        ProjectReferenceCheck references)
    {
        var cancellationToken = httpContext.RequestAborted;

        if (request is null)
        {
            return ApiProblems.Validation("body", "Send the changes as JSON.");
        }

        if (await VisibleAsync(projectId, httpContext, access, store) is not { } project)
        {
            return ApiProblems.NotFound();
        }

        if (!await access.CanEditAsync(httpContext.User, project, cancellationToken))
        {
            return ApiProblems.Forbidden();
        }

        // Everything is read before anything is saved, so a bad value changes nothing.
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var startDate = default(DateOnly?);
        var targetEnd = default(DateOnly?);
        var billing = default(ProjectBillingMethod?);
        var health = default(ProjectHealth?);
        var status = default(ProjectStatus?);

        if (request.StartDate is not null)
        {
            if (ProjectApiDates.TryParse(request.StartDate, out var day))
            {
                startDate = day;
            }
            else
            {
                errors[nameof(request.StartDate)] = ["Give the start as yyyy-MM-dd."];
            }
        }

        if (!string.IsNullOrWhiteSpace(request.TargetEndDate))
        {
            if (ProjectApiDates.TryParse(request.TargetEndDate, out var day))
            {
                targetEnd = day;
            }
            else
            {
                errors[nameof(request.TargetEndDate)] = ["Give the target end as yyyy-MM-dd, or an empty text to clear it."];
            }
        }

        if (request.BillingMethod is not null)
        {
            if (TryParse<ProjectBillingMethod>(request.BillingMethod, out var method))
            {
                billing = method;
            }
            else
            {
                errors[nameof(request.BillingMethod)] = ["Give the billing method as TimeAndMaterials, FixedPrice, Retainer or NonBillable."];
            }
        }

        if (request.Health is not null)
        {
            if (TryParse<ProjectHealth>(request.Health, out var parsed))
            {
                health = parsed;
            }
            else
            {
                errors[nameof(request.Health)] = ["Give the health as Green, Amber or Red."];
            }
        }

        if (request.Status is not null)
        {
            if (TryParse<ProjectStatus>(request.Status, out var parsed))
            {
                status = parsed;
            }
            else
            {
                errors[nameof(request.Status)] = ["Give a status from Planning, Active, OnHold, Completed, Closed and Cancelled."];
            }
        }

        await CheckReferencesAsync(references, httpContext, project.AccountId, project.AgreementId, request.AccountId, request.AgreementId, errors);

        if (errors.Count > 0)
        {
            return ApiProblems.Validation(errors);
        }

        var changesValues = request.Name is not null || request.Description is not null || request.TypeId is not null || request.AccountId is not null
            || request.StartDate is not null || request.TargetEndDate is not null || request.HoursScheduleId is not null || request.ManagerUserId is not null
            || request.Team is not null || request.AgreementId is not null || request.Currency is not null || billing is not null
            || health is not null || request.HealthComment is not null;

        if (changesValues)
        {
            // The values and the status are saved together, so a refused move saves nothing either.
            var result = await projects.UpdateAsync(project.ItemId, fresh =>
            {
                fresh.Name = request.Name is null ? fresh.Name : request.Name.Trim();
                fresh.Description = request.Description is null ? fresh.Description : Empty(request.Description);
                fresh.TypeId = request.TypeId is null ? fresh.TypeId : Empty(request.TypeId);
                fresh.AccountId = request.AccountId is null ? fresh.AccountId : Empty(request.AccountId);
                fresh.StartDate = startDate ?? fresh.StartDate;
                fresh.TargetEndDate = request.TargetEndDate is null ? fresh.TargetEndDate : targetEnd;
                fresh.HoursScheduleId = request.HoursScheduleId is null ? fresh.HoursScheduleId : Empty(request.HoursScheduleId);
                fresh.ManagerUserId = request.ManagerUserId is null ? fresh.ManagerUserId : Empty(request.ManagerUserId);
                fresh.Team = Team(request.Team) ?? fresh.Team;
                fresh.AgreementId = request.AgreementId is null ? fresh.AgreementId : Empty(request.AgreementId);
                fresh.Currency = request.Currency is null ? fresh.Currency : Empty(request.Currency);
                fresh.BillingMethod = billing ?? fresh.BillingMethod;
                fresh.Health = health ?? fresh.Health;
                fresh.HealthComment = request.HealthComment is null ? fresh.HealthComment : Empty(request.HealthComment);

                return Task.CompletedTask;
            }, status, request.CloseOverrideReason, cancellationToken);

            if (!result.Succeeded)
            {
                return Refused(result.Errors, result.Field ?? "");
            }

            // A new start or calendar moves every date, as the project editor does.
            if (startDate is not null || request.HoursScheduleId is not null)
            {
                await schedule.RecalculateAsync(project.ItemId, cancellationToken);
            }
        }
        else if (status is { } next)
        {
            var actor = httpContext.User.Identity?.Name;
            var result = next == ProjectStatus.Closed
                ? await projects.CloseAsync(project.ItemId, request.CloseOverrideReason, actor, cancellationToken)
                : await projects.ChangeStatusAsync(project.ItemId, next, actor, cancellationToken);

            if (!result.Succeeded)
            {
                return Refused(result.Errors, nameof(request.Status));
            }
        }

        var saved = await projects.FindAsync(project.ItemId, cancellationToken) ?? project;

        return TypedResults.Ok(ProjectApiModel.From(saved, await access.CanViewFinancialsAsync(httpContext.User, saved, cancellationToken)));
    }

    internal static async Task<Results<Ok<ProjectTimeApiSummary>, ProblemHttpResult>> TimeAsync(
        string projectId,
        HttpContext httpContext,
        IProjectAccessService access,
        ProjectStore store,
        IProjectTaskService tasks,
        IServiceProvider services)
    {
        var cancellationToken = httpContext.RequestAborted;

        if (await VisibleAsync(projectId, httpContext, access, store) is not { } project)
        {
            return ApiProblems.NotFound();
        }

        var list = await tasks.ListAsync(project.ItemId, cancellationToken);
        var entries = services.GetService<ITimeTrackerService>() is not { } time
            ? []
            : await time.ListAsync(new TimeEntryQuery
            {
                Source = ProjectsConstants.TimeSource,
                SourceRefs = [ProjectTime.SourceRefOfProject(project.ItemId), .. list.Select(task => ProjectTime.SourceRefOf(task.ItemId))],
            }, cancellationToken);

        var byTask = entries.ToLookup(entry => ProjectTime.TaskIdOf(entry.SourceRef), StringComparer.Ordinal);
        var rows = list.Select(task => new ProjectTaskTimeApiRow
        {
            TaskId = task.ItemId,
            Number = task.Number,
            Title = task.Title,
            Status = task.Status.ToString(),
            EstimateMinutes = task.EstimateMinutes,
            RemainingMinutes = task.RemainingMinutes,
            PercentComplete = task.PercentComplete,
            LoggedMinutes = byTask[task.ItemId].Sum(Minutes),
            ApprovedMinutes = byTask[task.ItemId].Where(IsApproved).Sum(Minutes),
        }).ToList();

        decimal? approvedCost = null;

        // The cost of the approved time is the project's money: only for callers who may see it.
        if (await access.CanViewFinancialsAsync(httpContext.User, project, cancellationToken)
            && services.GetService<IProjectBudgetService>() is { } budget)
        {
            var summary = await budget.GetSummaryAsync(project, cancellationToken);

            approvedCost = summary.ActualByCategory.TryGetValue(ProjectCostCategory.Labor, out var labor) ? labor : 0m;
        }

        return TypedResults.Ok(new ProjectTimeApiSummary
        {
            ProjectId = project.ItemId,
            Number = project.Number,
            EstimateMinutes = list.Sum(task => task.EstimateMinutes),
            RemainingMinutes = list.Where(task => task.Status is not (ProjectTaskStatus.Completed or ProjectTaskStatus.Cancelled)).Sum(task => task.RemainingMinutes),
            LoggedMinutes = entries.Sum(Minutes),
            ApprovedMinutes = entries.Where(IsApproved).Sum(Minutes),
            RunningEntries = entries.Count(entry => entry.IsOpen),
            BudgetHours = (project.BudgetLines ?? []).Sum(line => line.Hours),
            Tasks = rows,
            ApprovedLaborCost = approvedCost,
            Currency = approvedCost is null ? null : project.Currency,
        });
    }

    internal static async Task<Results<Ok<IReadOnlyList<ProjectTaskApiModel>>, ProblemHttpResult>> ListTasksAsync(
        string projectId,
        HttpContext httpContext,
        IProjectAccessService access,
        ProjectStore store,
        IProjectTaskService tasks)
    {
        if (await VisibleAsync(projectId, httpContext, access, store) is not { } project)
        {
            return ApiProblems.NotFound();
        }

        IReadOnlyList<ProjectTaskApiModel> models = [.. (await tasks.ListAsync(project.ItemId, httpContext.RequestAborted)).Select(ProjectTaskApiModel.From)];

        return TypedResults.Ok(models);
    }

    internal static async Task<Results<Ok<ProjectTaskApiModel>, ProblemHttpResult>> GetTaskAsync(
        string projectId,
        string taskId,
        HttpContext httpContext,
        IProjectAccessService access,
        ProjectStore store,
        ProjectTaskStore taskStore)
    {
        if (await VisibleAsync(projectId, httpContext, access, store) is not { } project
            || await TaskOfAsync(project, taskId, taskStore, httpContext.RequestAborted) is not { } task)
        {
            return ApiProblems.NotFound();
        }

        return TypedResults.Ok(ProjectTaskApiModel.From(task));
    }

    internal static async Task<Results<Created<ProjectTaskApiModel>, ProblemHttpResult, ValidationProblem>> CreateTaskAsync(
        string projectId,
        ProjectTaskApiCreateRequest request,
        HttpContext httpContext,
        IProjectAccessService access,
        ProjectStore store,
        ICatalogManager<ProjectTask> manager,
        IProjectTaskService tasks)
    {
        var cancellationToken = httpContext.RequestAborted;

        if (request is null)
        {
            return ApiProblems.Validation("body", "Send the task as JSON.");
        }

        if (await VisibleAsync(projectId, httpContext, access, store) is not { } project)
        {
            return ApiProblems.NotFound();
        }

        if (!await access.CanEditAsync(httpContext.User, project, cancellationToken))
        {
            return ApiProblems.Forbidden();
        }

        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var dependencies = Dependencies(request.Dependencies, errors);
        var pinned = PinnedStart(request.PinnedStart, errors);

        if (errors.Count > 0)
        {
            return ApiProblems.Validation(errors);
        }

        var task = await manager.NewAsync(cancellationToken: cancellationToken);
        var duration = request.Milestone ? 0 : request.DurationMinutes ?? DefaultTaskMinutes;

        task.ProjectId = project.ItemId;
        task.Title = request.Title?.Trim();
        task.Description = Empty(request.Description);
        task.PhaseId = Empty(request.PhaseId);
        task.AssigneeUserId = Empty(request.AssigneeUserId);
        task.WorkRoleId = Empty(request.WorkRoleId);
        task.SkillRequirements = Skills(request.SkillRequirements) ?? [];
        task.DurationMinutes = duration;
        task.EstimateMinutes = request.EstimateMinutes ?? duration;
        task.BillingTrigger = request.BillingTrigger;
        task.PinnedStartUtc = pinned;
        task.Dependencies = dependencies ?? [];
        task.Order = request.Order ?? 0;

        var result = await tasks.CreateAsync(task, cancellationToken);

        if (!result.Succeeded)
        {
            return Refused(result.Errors);
        }

        return TypedResults.Created(
            $"{httpContext.Request.PathBase}/{Prefix}/projects/{project.ItemId}/tasks/{result.Value.ItemId}",
            ProjectTaskApiModel.From(result.Value));
    }

    internal static async Task<Results<Ok<ProjectTaskApiModel>, ProblemHttpResult, ValidationProblem>> UpdateTaskAsync(
        string projectId,
        string taskId,
        ProjectTaskApiUpdateRequest request,
        HttpContext httpContext,
        IProjectAccessService access,
        ProjectStore store,
        ProjectTaskStore taskStore,
        IProjectTaskService tasks)
    {
        var cancellationToken = httpContext.RequestAborted;

        if (request is null)
        {
            return ApiProblems.Validation("body", "Send the changes as JSON.");
        }

        if (await VisibleAsync(projectId, httpContext, access, store) is not { } project
            || await TaskOfAsync(project, taskId, taskStore, cancellationToken) is not { } task)
        {
            return ApiProblems.NotFound();
        }

        if (!await access.CanEditAsync(httpContext.User, project, cancellationToken))
        {
            return ApiProblems.Forbidden();
        }

        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var dependencies = Dependencies(request.Dependencies, errors);
        var pinned = string.IsNullOrWhiteSpace(request.PinnedStart) ? null : PinnedStart(request.PinnedStart, errors);

        if (errors.Count > 0)
        {
            return ApiProblems.Validation(errors);
        }

        task.Title = request.Title is null ? task.Title : request.Title.Trim();
        task.Description = request.Description is null ? task.Description : Empty(request.Description);
        task.PhaseId = request.PhaseId is null ? task.PhaseId : Empty(request.PhaseId);
        task.AssigneeUserId = request.AssigneeUserId is null ? task.AssigneeUserId : Empty(request.AssigneeUserId);
        task.WorkRoleId = request.WorkRoleId is null ? task.WorkRoleId : Empty(request.WorkRoleId);
        task.SkillRequirements = Skills(request.SkillRequirements) ?? task.SkillRequirements;
        task.DurationMinutes = request.DurationMinutes ?? task.DurationMinutes;
        task.EstimateMinutes = request.EstimateMinutes ?? task.EstimateMinutes;
        task.RemainingMinutes = request.RemainingMinutes ?? task.RemainingMinutes;
        task.BillingTrigger = request.BillingTrigger ?? task.BillingTrigger;
        task.PinnedStartUtc = request.PinnedStart is null ? task.PinnedStartUtc : pinned;
        task.Dependencies = dependencies ?? task.Dependencies;
        task.Order = request.Order ?? task.Order;

        if (task.RemainingMinutes < 0)
        {
            return ApiProblems.Validation(nameof(request.RemainingMinutes), "The effort still to do can't be negative.");
        }

        var result = await tasks.UpdateAsync(task, cancellationToken);

        if (!result.Succeeded)
        {
            return Refused(result.Errors);
        }

        return TypedResults.Ok(ProjectTaskApiModel.From(result.Value));
    }

    internal static async Task<Results<Ok<ProjectTaskApiModel>, ProblemHttpResult, ValidationProblem>> SetTaskStatusAsync(
        string projectId,
        string taskId,
        ProjectTaskApiStatusRequest request,
        HttpContext httpContext,
        IProjectAccessService access,
        ProjectStore store,
        ProjectTaskStore taskStore,
        IProjectTaskService tasks)
    {
        var cancellationToken = httpContext.RequestAborted;

        if (request is null || !TryParse<ProjectTaskStatus>(request.Status, out var status))
        {
            return ApiProblems.Validation(nameof(ProjectTaskApiStatusRequest.Status), "Give a status from NotStarted, InProgress, Blocked, Completed and Cancelled.");
        }

        if (await VisibleAsync(projectId, httpContext, access, store) is not { } project
            || await TaskOfAsync(project, taskId, taskStore, cancellationToken) is not { } task)
        {
            return ApiProblems.NotFound();
        }

        // The assignee moves their own task; changing anyone else's takes the right to change the project.
        var isAssignee = !string.IsNullOrEmpty(task.AssigneeUserId) && string.Equals(task.AssigneeUserId, UserIdOf(httpContext.User), StringComparison.Ordinal);

        if (!isAssignee && !await access.CanEditAsync(httpContext.User, project, cancellationToken))
        {
            return ApiProblems.Forbidden();
        }

        var result = await tasks.SetStatusAsync(task.ItemId, status, httpContext.User.Identity?.Name, cancellationToken);

        if (!result.Succeeded)
        {
            return Refused(result.Errors, nameof(ProjectTaskApiStatusRequest.Status));
        }

        return TypedResults.Ok(ProjectTaskApiModel.From(result.Value));
    }

    // A project the caller may see, by its id or number; null when there is none or it is out of their scope, so a
    // project they may not see is not found rather than forbidden.
    private static async Task<Project> VisibleAsync(string projectId, HttpContext httpContext, IProjectAccessService access, ProjectStore store)
        => await store.FindByKeyAsync(projectId, httpContext.RequestAborted) is { } project
            && await access.CanViewAsync(httpContext.User, project, httpContext.RequestAborted)
                ? project
                : null;

    // A task of the project, by its id or number.
    private static async Task<ProjectTask> TaskOfAsync(Project project, string taskId, ProjectTaskStore taskStore, CancellationToken cancellationToken)
        => await taskStore.FindByKeyAsync(taskId, cancellationToken) is { } task && string.Equals(task.ProjectId, project.ItemId, StringComparison.Ordinal)
            ? task
            : null;

    // The caller names only an account and an agreement they may view, as in the project's editor.
    private static async Task CheckReferencesAsync(
        ProjectReferenceCheck references,
        HttpContext httpContext,
        string currentAccountId,
        string currentAgreementId,
        string accountId,
        string agreementId,
        Dictionary<string, string[]> errors)
    {
        if (await references.CheckAccountAsync(httpContext.User, currentAccountId, Empty(accountId), httpContext.RequestAborted) is { } accountError)
        {
            errors[nameof(ProjectApiCreateRequest.AccountId)] = [accountError];
        }

        if (await references.CheckAgreementAsync(httpContext.User, currentAgreementId, Empty(agreementId), httpContext.RequestAborted) is { } agreementError)
        {
            errors[nameof(ProjectApiCreateRequest.AgreementId)] = [agreementError];
        }
    }

    private static ValidationProblem Refused(IReadOnlyList<string> errors, string field = "")
        => ApiProblems.Validation(new Dictionary<string, string[]>(StringComparer.Ordinal) { [field] = [.. errors] });

    private static List<ProjectMember> Team(List<ProjectApiMember> team)
        => team?
            .Where(member => !string.IsNullOrWhiteSpace(member?.UserId))
            .DistinctBy(member => member.UserId.Trim(), StringComparer.Ordinal)
            .Select(member => new ProjectMember { UserId = member.UserId.Trim(), WorkRoleId = Empty(member.WorkRoleId) })
            .ToList();

    private static List<string> Skills(List<string> skills)
        => skills?.Where(skill => !string.IsNullOrWhiteSpace(skill)).Select(skill => skill.Trim()).Distinct(StringComparer.Ordinal).ToList();

    private static List<ProjectTaskDependency> Dependencies(List<ProjectTaskApiDependency> dependencies, Dictionary<string, string[]> errors)
    {
        if (dependencies is null)
        {
            return null;
        }

        var list = new List<ProjectTaskDependency>();

        foreach (var dependency in dependencies.Where(dependency => dependency is not null))
        {
            var type = ProjectDependencyType.FinishToStart;

            if (!string.IsNullOrWhiteSpace(dependency.Type) && !TryParse(dependency.Type, out type))
            {
                errors[nameof(ProjectTaskApiCreateRequest.Dependencies)] = ["Give a dependency's type as FinishToStart, StartToStart, FinishToFinish or StartToFinish."];

                return null;
            }

            if (string.IsNullOrWhiteSpace(dependency.PredecessorTaskId))
            {
                errors[nameof(ProjectTaskApiCreateRequest.Dependencies)] = ["Name the task each dependency is on."];

                return null;
            }

            list.Add(new ProjectTaskDependency { PredecessorTaskId = dependency.PredecessorTaskId.Trim(), Type = type, LagMinutes = dependency.LagMinutes });
        }

        return list;
    }

    private static DateTime? PinnedStart(string value, Dictionary<string, string[]> errors)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (DateTimeOffset.TryParse(value.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed))
        {
            return parsed.UtcDateTime;
        }

        errors[nameof(ProjectTaskApiCreateRequest.PinnedStart)] = ["Give the pinned start as an ISO 8601 time."];

        return null;
    }

    // Finished time, in whole minutes; a running timer counts once it stops.
    private static int Minutes(TimeEntry entry)
        => entry.EndUtc is { } end && end > entry.StartUtc ? (int)Math.Round((end - entry.StartUtc).TotalMinutes, MidpointRounding.AwayFromZero) : 0;

    private static bool IsApproved(TimeEntry entry)
        => entry.ApprovalState is TimeEntryApprovalState.Approved or TimeEntryApprovalState.Posted;

    private static bool TryParse<TEnum>(string value, out TEnum result)
        where TEnum : struct, Enum
        => Enum.TryParse(value?.Trim(), ignoreCase: true, out result) && Enum.IsDefined(result) && !int.TryParse(value, out _);

    private static string UserIdOf(ClaimsPrincipal user)
        => user?.FindFirstValue(ClaimTypes.NameIdentifier) is { Length: > 0 } userId ? userId : null;

    private static string Empty(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
