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
