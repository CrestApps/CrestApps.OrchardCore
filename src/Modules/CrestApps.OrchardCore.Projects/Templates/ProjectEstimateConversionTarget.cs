using CrestApps.Core.Services;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Projects.Templates;

/// <summary>
/// Turns the labor section of an accepted estimate into a project (plan M10, M11): from the template named like the
/// section when there is one, else one task per labor line with its work role and hours, and the labor at cost as the
/// budget. Invoicing runs it once per estimate and section.
/// </summary>
internal sealed class ProjectEstimateConversionTarget : IEstimateConversionTarget
{
    private readonly ICatalogManager<Project> _projects;
    private readonly ProjectTemplateStore _templates;
    private readonly ProjectTemplateService _templateService;
    private readonly ProjectDrafts _drafts;
    private readonly ProjectStore _store;
    private readonly ILocalClock _localClock;

    public ProjectEstimateConversionTarget(
        ICatalogManager<Project> projects,
        ProjectTemplateStore templates,
        ProjectTemplateService templateService,
        ProjectDrafts drafts,
        ProjectStore store,
        ILocalClock localClock)
    {
        _projects = projects;
        _templates = templates;
        _templateService = templateService;
        _drafts = drafts;
        _store = store;
        _localClock = localClock;
    }

    public string Name => ProjectsConstants.RecordKinds.Project;

    public bool CanConvert(Estimate estimate, EstimateSection section)
        => section is not null && LaborLines(section).Count > 0;

    public async Task<string> ConvertAsync(Estimate estimate, EstimateSection section, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(estimate);

        if (!CanConvert(estimate, section))
        {
            return null;
        }

        // Invoicing converts a section once; a project already made from this estimate's section is never made again. The
        // section is known by its id: two sections can have the same title, such as one installation per site.
        var existing = (await _store.ListByEstimateAsync(estimate.ItemId, cancellationToken))
            .FirstOrDefault(project => string.Equals(project.EstimateSectionId, section.Id, StringComparison.Ordinal));

        if (existing is not null)
        {
            return ProjectsConstants.RecordKinds.Project + ":" + existing.ItemId;
        }

        var lines = LaborLines(section);
        var project = await _projects.NewAsync(cancellationToken: cancellationToken);

        project.Name = string.IsNullOrWhiteSpace(section.Title) ? $"Project from estimate {estimate.Number}" : $"{section.Title} ({estimate.Number})";
        project.Description = $"From estimate {estimate.Number}, section {section.Title ?? section.Id}.";
        project.AccountId = estimate.BillTo?.Party is { Kind: PartyKinds.Account, IsEmpty: false } party ? party.Id : null;
        project.EstimateId = estimate.ItemId;
        project.EstimateSectionId = section.Id;

        // The customer accepted a price for this labor, which the estimate's invoice bills: its time isn't billed again.
        project.BillingMethod = ProjectBillingMethod.FixedPrice;
        project.Currency = estimate.Currency;
        project.StartDate = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);
        project.BudgetLines = [.. lines.Select(line => new ProjectBudgetLine
        {
            Id = IdGenerator.GenerateId(),
            Category = ProjectCostCategory.Labor,
            Description = line.Name,
            Hours = line.Quantity,
            Amount = CurrencyScale.Round(line.Quantity * (line.EstimateOptions?.UnitCost ?? 0m), estimate.Currency),
        })];

        // The conversion runs in Invoicing's unit of work: nothing here commits (a commit would detach the estimate it
        // saves after), and the schedule is worked out once the conversion is saved.
        var template = (await _templates.ListActiveAsync(cancellationToken))
            .FirstOrDefault(candidate => string.Equals(candidate.Name, section.Title, StringComparison.OrdinalIgnoreCase));
        var created = template is not null
            ? await _templateService.CreateUncommittedAsync(template.ItemId, project, cancellationToken)
            : await _drafts.CreateAsync(project, [.. lines.Select(line => new ProjectTask
            {
                Title = line.Name,
                WorkRoleId = line.EstimateOptions?.WorkRoleId,
                DurationMinutes = Math.Max(1, (int)Math.Round(line.Quantity * 60m, MidpointRounding.AwayFromZero)),
                EstimateMinutes = (int)Math.Round(line.Quantity * 60m, MidpointRounding.AwayFromZero),
                RemainingMinutes = (int)Math.Round(line.Quantity * 60m, MidpointRounding.AwayFromZero),
            })], cancellationToken);

        if (!created.Succeeded)
        {
            return null;
        }

        var projectId = project.ItemId;

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IProjectScheduleService>().RecalculateAsync(projectId));

        return ProjectsConstants.RecordKinds.Project + ":" + project.ItemId;
    }

    internal static List<DocumentLine> LaborLines(EstimateSection section)
        => [.. section.IncludedLines.Where(line => line.Kind == DocumentLineKind.Labor && line.Quantity > 0)];
}
