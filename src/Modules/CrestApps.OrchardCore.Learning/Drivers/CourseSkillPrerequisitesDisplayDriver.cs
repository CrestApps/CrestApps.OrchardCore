using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.ViewModels;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Learning.Drivers;

/// <summary>
/// Adds a card to the course editor that chooses the Skills certifications and skills a learner must hold before
/// enrolling (the <see cref="CoursePrerequisiteKinds.Certification"/> and <see cref="CoursePrerequisiteKinds.Skill"/>
/// prerequisites). The course part's own editor keeps the course prerequisites, and each editor keeps the kinds it does
/// not edit.
/// </summary>
internal sealed class CourseSkillPrerequisitesDisplayDriver : ContentPartDisplayDriver<CoursePart>
{
    private readonly ICertificationManager _certificationManager;
    private readonly ISkillManager _skillManager;

    internal readonly IStringLocalizer S;

    public CourseSkillPrerequisitesDisplayDriver(
        ICertificationManager certificationManager,
        ISkillManager skillManager,
        IStringLocalizer<CourseSkillPrerequisitesDisplayDriver> stringLocalizer)
    {
        _certificationManager = certificationManager;
        _skillManager = skillManager;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(CoursePart part, BuildPartEditorContext context)
    {
        // Right after the course part's own cards, which choose the course prerequisites.
        var partPosition = context.TypePartDefinition?.GetSettings<ContentTypePartSettings>()?.Position;

        return Initialize<CourseSkillPrerequisitesViewModel>("CoursePart_SkillPrerequisites_Edit",async model =>
        {
            model.PrerequisiteCertificationIds = Ids(part, CoursePrerequisiteKinds.Certification);
            model.PrerequisiteSkillIds = Ids(part, CoursePrerequisiteKinds.Skill);
            model.Certifications = await CertificationOptionsAsync(model.PrerequisiteCertificationIds);
            model.Skills = await SkillOptionsAsync(model.PrerequisiteSkillIds);
        }).Location("Parts", string.IsNullOrEmpty(partPosition) ? "after" : partPosition + ".5");
    }

    public override async Task<IDisplayResult> UpdateAsync(CoursePart part, UpdatePartEditorContext context)
    {
        var model = new CourseSkillPrerequisitesViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix, value => value.Rendered, value => value.PrerequisiteCertificationIds, value => value.PrerequisiteSkillIds);

        // A form without the card (placed nowhere, or a post of another editor) posts no choice: it must not clear them.
        if (!model.Rendered)
        {
            return Edit(part, context);
        }

        part.Prerequisites = (part.Prerequisites ?? [])
            .Where(prerequisite => prerequisite is not null && !IsEditedKind(prerequisite.Kind))
            .Concat(Prerequisites(CoursePrerequisiteKinds.Certification, model.PrerequisiteCertificationIds))
            .Concat(Prerequisites(CoursePrerequisiteKinds.Skill, model.PrerequisiteSkillIds))
            .ToList();

        return Edit(part, context);
    }

    private static bool IsEditedKind(string kind)
        => string.Equals(kind, CoursePrerequisiteKinds.Certification, StringComparison.OrdinalIgnoreCase)
        || string.Equals(kind, CoursePrerequisiteKinds.Skill, StringComparison.OrdinalIgnoreCase);

    private static string[] Ids(CoursePart part, string kind)
        => (part.Prerequisites ?? [])
            .Where(prerequisite => prerequisite is not null && !string.IsNullOrEmpty(prerequisite.Id) && string.Equals(prerequisite.Kind, kind, StringComparison.OrdinalIgnoreCase))
            .Select(prerequisite => prerequisite.Id)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

    private static IEnumerable<CoursePrerequisite> Prerequisites(string kind, string[] ids)
        => (ids ?? [])
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.Ordinal)
            .Select(id => new CoursePrerequisite { Kind = kind, Id = id });

    private async Task<IList<SelectListItem>> CertificationOptionsAsync(IReadOnlyCollection<string> selected)
    {
        var chosen = new HashSet<string>(selected, StringComparer.Ordinal);
        var certifications = await _certificationManager.GetAllAsync();

        // A disabled certification stays listed only while the course still names it, and a certification that no longer
        // exists stays chosen, so saving the course never drops a prerequisite the editor did not show.
        var options = certifications
            .Where(certification => certification.Enabled || chosen.Contains(certification.ItemId))
            .OrderBy(certification => certification.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(certification => new SelectListItem(certification.Enabled ? certification.Name : S["{0} (disabled)", certification.Name].Value, certification.ItemId, chosen.Contains(certification.ItemId)))
            .ToList();

        AddMissing(options, chosen, certifications.Select(certification => certification.ItemId), id => S["Certification {0} (not found)", id].Value);

        return options;
    }

    private async Task<IList<SelectListItem>> SkillOptionsAsync(IReadOnlyCollection<string> selected)
    {
        var chosen = new HashSet<string>(selected, StringComparer.Ordinal);
        var skills = await _skillManager.GetAllAsync();
        var groups = new Dictionary<string, SelectListGroup>(StringComparer.OrdinalIgnoreCase);
        var noCategory = S["No category"].Value;

        var options = skills
            .Where(skill => skill.Enabled || chosen.Contains(skill.ItemId))
            .OrderBy(skill => string.IsNullOrEmpty(skill.Category) ? noCategory : skill.Category, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(skill => skill.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(skill =>
            {
                var category = string.IsNullOrEmpty(skill.Category) ? noCategory : skill.Category;

                if (!groups.TryGetValue(category, out var group))
                {
                    groups[category] = group = new SelectListGroup { Name = category };
                }

                return new SelectListItem(skill.Enabled ? skill.Name : S["{0} (disabled)", skill.Name].Value, skill.ItemId, chosen.Contains(skill.ItemId))
                {
                    Group = group,
                };
            })
            .ToList();

        AddMissing(options, chosen, skills.Select(skill => skill.ItemId), id => S["Skill {0} (not found)", id].Value);

        return options;
    }

    private static void AddMissing(List<SelectListItem> options, HashSet<string> chosen, IEnumerable<string> knownIds, Func<string, string> text)
    {
        var known = new HashSet<string>(knownIds, StringComparer.Ordinal);

        foreach (var id in chosen.Where(id => !known.Contains(id)).Order(StringComparer.Ordinal))
        {
            options.Add(new SelectListItem(text(id), id, true));
        }
    }
}
