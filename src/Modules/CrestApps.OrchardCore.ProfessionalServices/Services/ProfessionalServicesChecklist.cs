using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.ProfessionalServices.Services;

/// <summary>
/// One thing to set up on a new professional services site, on the Get Started checklist.
/// </summary>
public interface IProfessionalServicesChecklistStep
{
    /// <summary>
    /// Gets the key of the step.
    /// </summary>
    string Key { get; }

    /// <summary>
    /// Gets where the step comes on the checklist.
    /// </summary>
    int Position { get; }

    /// <summary>
    /// Gets the title of the step.
    /// </summary>
    LocalizedString Title { get; }

    /// <summary>
    /// Gets what the step asks for.
    /// </summary>
    LocalizedString Hint { get; }

    /// <summary>
    /// Returns the address of the page that does the step.
    /// </summary>
    /// <param name="url">The URL helper.</param>
    string GetUrl(IUrlHelper url);

    /// <summary>
    /// Returns whether the step is done: the record it asks for exists.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    Task<bool> IsDoneAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// A step of the checklist as the Get Started page shows it.
/// </summary>
/// <param name="Key">The key of the step.</param>
/// <param name="Title">The title.</param>
/// <param name="Hint">What the step asks for.</param>
/// <param name="Url">The address of the page that does it.</param>
/// <param name="IsDone">Whether it is done.</param>
public sealed record ProfessionalServicesChecklistItem(string Key, LocalizedString Title, LocalizedString Hint, string Url, bool IsDone);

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
