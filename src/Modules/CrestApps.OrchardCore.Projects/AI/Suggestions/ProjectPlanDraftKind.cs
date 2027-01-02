using System.Security.Claims;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Projects.Core.AI;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Projects.AI.Suggestions;

/// <summary>
/// Project plan draft: phases and tasks drafted from one quote's scope and lines, for a user who may manage both
/// estimates and projects. Tasks ask for work roles, never people. Accepting it creates the project in planning, linked
/// to the quote, and opens it.
/// </summary>
public sealed class ProjectPlanDraftKind : AISuggestionKindBase
{
    /// <summary>The kind's name.</summary>
    public const string KindName = "ProjectPlan";

    private const int StaffNamesRead = 500;

    private static readonly LocalizationSource _displayName = LocalizationSource.Create<ProjectPlanDraftKind>("Project plan from this estimate");

    private readonly ICatalog<Estimate> _estimates;
    private readonly ICatalog<WorkRole> _workRoles;
    private readonly IAuthorizationService _authorizationService;
    private readonly IAISuggestionService _suggestions;
    private readonly ILocalClock _localClock;
    private readonly ICatalogManager<Project> _projectManager;
    private readonly IStaffMemberManager _staffMembers;
    private readonly ProjectDrafts _drafts;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectPlanDraftKind"/> class.
    /// </summary>
    public ProjectPlanDraftKind(
        ICatalog<Estimate> estimates,
        ICatalog<WorkRole> workRoles,
        IAuthorizationService authorizationService,
        IAISuggestionService suggestions,
        ILocalClock localClock,
        IStringLocalizer<ProjectPlanDraftKind> stringLocalizer,
        ICatalogManager<Project> projectManager = null,
        IStaffMemberManager staffMembers = null,
        ProjectDrafts drafts = null)
    {
        _estimates = estimates;
        _workRoles = workRoles;
        _authorizationService = authorizationService;
        _suggestions = suggestions;
        _localClock = localClock;
        _projectManager = projectManager;
        _staffMembers = staffMembers;
        _drafts = drafts;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override string Name => KindName;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource DisplayName => _displayName;

    /// <inheritdoc/>
    public override string SubjectKind => InvoicingConstants.BusinessDocumentKinds.Estimate;

    /// <inheritdoc/>
    public override string ToolDescription => "Drafts a project plan (phases and tasks with work roles, never people) from an estimate's (id) scope and lines. Nothing is created until the user accepts the plan.";

    /// <inheritdoc/>
    public override Permission ToolPermission => ProjectsPermissions.ManageProjects;

    /// <inheritdoc/>
    public override async Task<bool> CanSuggestAsync(AISuggestionContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        return await FindAsync(context.SubjectId, context.User, cancellationToken) is not null;
    }

    /// <inheritdoc/>
    public override async Task<AISuggestionResult> SuggestAsync(AISuggestionContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (await FindAsync(context.SubjectId, context.User, cancellationToken) is not { } estimate)
        {
            return AISuggestionResult.Fail(S["The estimate doesn't exist, or you may not manage estimates and projects."]);
        }

        var roles = (await _workRoles.GetAllAsync(cancellationToken))
            .Where(role => role.Active)
            .OrderBy(role => role.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(role => new ProjectPlanRole(role.ItemId, role.Name))
            .ToList();
        var removed = await StaffNamesAsync(cancellationToken);
        var roleIds = roles.Select(role => role.Id).ToHashSet(StringComparer.Ordinal);
        var request = new AISuggestionRequest
        {
            Kind = KindName,
            Subject = new RecordRef(InvoicingConstants.BusinessDocumentKinds.Estimate, estimate.ItemId),
            UserId = context.User.FindFirstValue(ClaimTypes.NameIdentifier),
            TemplateId = ProjectPlanComposer.Template,
            Input = ProjectPlanComposer.Input(Scope(estimate), Lines(estimate), roles, removed),
            RemovedTermReplacement = ProjectPlanComposer.Replacement,
            Read = answer => ProjectPlanComposer.Read(answer, roleIds, S["The answer had no plan in it."]),
        };

        foreach (var name in removed)
        {
            request.RemovedTerms.Add(name);
        }

        return await _suggestions.SuggestAsync(request, cancellationToken);
    }

    /// <inheritdoc/>
    public override async Task<AISuggestionApplyResult> AcceptAsync(AISuggestion suggestion, ClaimsPrincipal user, string text, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(suggestion);

        if (await FindAsync(suggestion.Subject.Id, user, cancellationToken) is not { } estimate)
        {
            return AISuggestionApplyResult.Fail(S["The estimate doesn't exist, or you may not manage estimates and projects."]);
        }

        if (_drafts is null || _projectManager is null)
        {
            return AISuggestionApplyResult.Fail(S["Turn on 'Projects' to create a project from a plan."]);
        }

        var result = suggestion.Result;
        var phaseIds = new Dictionary<string, string>(StringComparer.Ordinal);
        var phases = new List<ProjectPhase>();

        foreach (var phase in (result["phases"] as JsonArray ?? []).OfType<JsonObject>())
        {
            var id = IdGenerator.GenerateId();
            phaseIds[AISuggestionGuards.String(phase, "id") ?? id] = id;
            phases.Add(new ProjectPhase
            {
                Id = id,
                Name = AISuggestionGuards.String(phase, "name"),
                Order = phases.Count + 1,
                ParentPhaseId = AISuggestionGuards.String(phase, "parentId") is { } parent && phaseIds.TryGetValue(parent, out var parentId) ? parentId : null,
            });
        }

        var project = await _projectManager.NewAsync(cancellationToken: cancellationToken);
        project.Name = S["Plan for estimate {0}", estimate.Number ?? estimate.ItemId];
        project.AccountId = estimate.BillTo?.Party is { Kind: PartyKinds.Account, IsEmpty: false } party ? party.Id : null;
        project.EstimateId = estimate.ItemId;

        // The estimate prices this work, and its invoice bills it: the time isn't billed again.
        project.BillingMethod = ProjectBillingMethod.FixedPrice;
        project.Currency = estimate.Currency;
        project.StartDate = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);
        project.Phases = phases;

        var tasks = (result["tasks"] as JsonArray ?? []).OfType<JsonObject>()
            .Select(task =>
            {
                var minutes = task["hours"] is JsonValue hours && hours.TryGetValue<decimal>(out var value) ? (int)Math.Round(value * 60m, MidpointRounding.AwayFromZero) : 0;

                return new ProjectTask
                {
                    Title = AISuggestionGuards.String(task, "title"),
                    PhaseId = AISuggestionGuards.String(task, "phaseId") is { } phaseId && phaseIds.TryGetValue(phaseId, out var mapped) ? mapped : null,
                    WorkRoleId = AISuggestionGuards.String(task, "workRole"),
                    DurationMinutes = Math.Max(60, minutes),
                    EstimateMinutes = minutes,
                    RemainingMinutes = minutes,
                };
            })
            .ToList();

        var created = await _drafts.CreateAsync(project, tasks, cancellationToken);

        if (!created.Succeeded)
        {
            return AISuggestionApplyResult.Fail(string.Join(" ", created.Errors));
        }

        var projectId = project.ItemId;

        // The schedule is worked out once the project is saved.
        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IProjectScheduleService>().RecalculateAsync(projectId));

        return new AISuggestionApplyResult
        {
            Result = new JsonObject { ["projectId"] = projectId },
            Route = new Dictionary<string, object>
            {
                ["area"] = ProjectsConstants.Features.Projects,
                ["controller"] = "Projects",
                ["action"] = "Display",
                ["id"] = projectId,
            },
        };
    }

    /// <inheritdoc/>
    public override IDictionary<string, object> GetSubjectRoute(RecordRef subject)
        => new Dictionary<string, object>
        {
            ["area"] = InvoicingConstants.Features.Area,
            ["controller"] = "EstimatesAdmin",
            ["action"] = "Detail",
            ["itemId"] = subject.Id,
        };

    // The scope: the estimate's notes and its text lines.
    internal static string Scope(Estimate estimate)
        => string.Join(
            "\n",
            new[] { estimate.Notes }
                .Concat(estimate.Lines.Where(line => line.Kind == DocumentLineKind.Text).Select(line => line.Description ?? line.Name))
                .Where(text => !string.IsNullOrWhiteSpace(text))
                .Select(text => text.Trim()));

    // The work lines, without headings, deposits and optional lines nobody chose.
    internal static IEnumerable<ProjectPlanLine> Lines(Estimate estimate)
        => estimate.Lines
            .Where(line => line.Kind is not (DocumentLineKind.Text or DocumentLineKind.Section or DocumentLineKind.Deposit))
            .Where(line => line.EstimateOptions is not { Optional: true, Selected: false })
            .Select(line => new ProjectPlanLine(
                line.Name,
                line.Description,
                line.Kind is DocumentLineKind.Labor or DocumentLineKind.Time ? line.Quantity : null,
                line.EstimateOptions?.WorkRoleId));

    private async Task<Estimate> FindAsync(string estimateId, ClaimsPrincipal user, CancellationToken cancellationToken)
        => !string.IsNullOrEmpty(estimateId)
            && user?.Identity?.IsAuthenticated == true
            && await _authorizationService.AuthorizeAsync(user, InvoicingPermissions.ManageEstimates)
            && await _authorizationService.AuthorizeAsync(user, ProjectsPermissions.ManageProjects)
            && await _estimates.FindByIdAsync(estimateId, cancellationToken) is { } estimate
                ? estimate
                : null;

    // A plan never names people: the staff's names are taken out of what the model reads and of what it writes.
    private async Task<IReadOnlyList<string>> StaffNamesAsync(CancellationToken cancellationToken)
    {
        if (_staffMembers is null)
        {
            return [];
        }

        var (_, members) = await _staffMembers.SearchAsync(new StaffQuery { Status = StaffStatus.Active }, 0, StaffNamesRead, cancellationToken);

        return [.. members
            .Select(member => member.DisplayName)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(name => name.Length)];
    }
}
