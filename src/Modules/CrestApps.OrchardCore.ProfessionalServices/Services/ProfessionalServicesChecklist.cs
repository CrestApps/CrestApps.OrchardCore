using Microsoft.AspNetCore.Mvc;

namespace CrestApps.OrchardCore.ProfessionalServices.Services;

/// <summary>
/// The Get Started checklist: the steps of the enabled features, in order, each with whether it is done.
/// </summary>
public sealed class ProfessionalServicesChecklist
{
    private readonly IEnumerable<IProfessionalServicesChecklistStep> _steps;

    public ProfessionalServicesChecklist(IEnumerable<IProfessionalServicesChecklistStep> steps)
    {
        _steps = steps;
    }

    /// <summary>
    /// Builds the checklist.
    /// </summary>
    /// <param name="url">The URL helper the links are made with.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    public async Task<IReadOnlyList<ProfessionalServicesChecklistItem>> BuildAsync(IUrlHelper url, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(url);

        var items = new List<ProfessionalServicesChecklistItem>();

        foreach (var step in _steps.OrderBy(step => step.Position).ThenBy(step => step.Key, StringComparer.Ordinal))
        {
            items.Add(new ProfessionalServicesChecklistItem(step.Key, step.Title, step.Hint, step.GetUrl(url), await step.IsDoneAsync(cancellationToken)));
        }

        return items;
    }
}
