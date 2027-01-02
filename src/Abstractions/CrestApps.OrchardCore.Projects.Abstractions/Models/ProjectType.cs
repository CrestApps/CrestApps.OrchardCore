using CrestApps.Core.Models;
using CrestApps.OrchardCore.Models;

namespace CrestApps.OrchardCore.Projects.Models;

/// <summary>
/// A kind of project, such as Customer onboarding or Migration, with the template its new projects start from.
/// </summary>
public sealed class ProjectType : CatalogItem, IAuditedModel
{
    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets what projects of the type are for.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the template new projects of the type start from, or <see langword="null"/>.
    /// </summary>
    public string DefaultTemplateId { get; set; }

    /// <summary>
    /// Gets or sets how new projects of the type are billed.
    /// </summary>
    public ProjectBillingMethod BillingMethod { get; set; }

    /// <summary>
    /// Gets or sets whether the type can be chosen for new projects.
    /// </summary>
    public bool Active { get; set; } = true;

    /// <inheritdoc/>
    public DateTime CreatedUtc { get; set; }

    /// <inheritdoc/>
    public DateTime? ModifiedUtc { get; set; }

    /// <inheritdoc/>
    public string OwnerId { get; set; }

    /// <inheritdoc/>
    public string Author { get; set; }
}
