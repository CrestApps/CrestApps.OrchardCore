using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Learning.ViewModels;

/// <summary>
/// The card of the course editor that chooses the Skills certifications and skills a learner must hold before
/// enrolling.
/// </summary>
public class CourseSkillPrerequisitesViewModel
{
    /// <summary>
    /// Gets or sets whether the card was on the form. A post without it leaves the prerequisites as they are.
    /// </summary>
    public bool Rendered { get; set; }

    /// <summary>
    /// Gets or sets the ids of the certifications a learner must hold a valid certificate of.
    /// </summary>
    public string[] PrerequisiteCertificationIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the ids of the skills a learner must hold.
    /// </summary>
    public string[] PrerequisiteSkillIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the certifications to choose from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> Certifications { get; set; } = [];

    /// <summary>
    /// Gets or sets the skills to choose from, grouped by their category.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> Skills { get; set; } = [];
}
