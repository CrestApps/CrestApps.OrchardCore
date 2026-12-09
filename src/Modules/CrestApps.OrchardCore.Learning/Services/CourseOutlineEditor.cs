using System.Globalization;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.ViewModels;
using OrchardCore;
using OrchardCore.ContentManagement.Metadata;

namespace CrestApps.OrchardCore.Learning.Services;

/// <summary>
/// Reads and writes a course's outline (its <see cref="CourseOutlinePart"/>) as the course editor's Outline card does, for
/// the editor and the authoring AI tools alike: the sections with their title, summary and "opens days after enrollment"
/// release rule, and the course's items placed in them in order, each required or not. Any content type with
/// <see cref="CourseItemPart"/> is a course item.
/// </summary>
public sealed class CourseOutlineEditor
{
    private readonly CourseEditorOptions _editorOptions;
    private readonly IContentDefinitionManager _contentDefinitionManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="CourseOutlineEditor"/> class.
    /// </summary>
    public CourseOutlineEditor(CourseEditorOptions editorOptions, IContentDefinitionManager contentDefinitionManager)
    {
        _editorOptions = editorOptions;
        _contentDefinitionManager = contentDefinitionManager;
    }

    /// <summary>
    /// Fills the outline's sections and, for a stored course, every item the course contains: placed items in their
    /// section and position, the others after them.
    /// </summary>
    /// <param name="model">The model.</param>
    /// <param name="part">The course's outline.</param>
    /// <param name="isNew">Whether the course is new and holds no items yet.</param>
    /// <returns>A task.</returns>
    public async Task FillAsync(CourseOutlinePartViewModel model, CourseOutlinePart part, bool isNew)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(part);

        model.IsNew = isNew;
        model.CourseId = part.ContentItem.ContentItemId;

        var order = 0;

        foreach (var section in part.Sections)
        {
            model.Sections.Add(new CourseOutlineSectionViewModel
            {
                Id = section.Id,
                Title = section.Title,
                Summary = section.Summary,
                Order = ++order,
                OpensDaysAfterEnrollment = DaysAfterEnrollment(section),
            });
        }

        if (isNew)
        {
            return;
        }

        var placed = part.Sections
            .SelectMany(section => section.Items.Select((item, position) => (Section: section, Item: item, Position: position)))
            .GroupBy(entry => entry.Item.ContentItemId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

        foreach (var item in await _editorOptions.GetContainedItemsAsync(model.CourseId))
        {
            var type = await _contentDefinitionManager.GetTypeDefinitionAsync(item.ContentType);
            var row = new CourseOutlineItemViewModel
            {
                ContentItemId = item.ContentItemId,
                Title = item.DisplayText,
                TypeDisplayName = type?.DisplayName ?? item.ContentType,
                Published = item.Published,
            };

            if (placed.TryGetValue(item.ContentItemId, out var entry))
            {
                row.SectionId = entry.Section.Id;
                row.Order = entry.Position + 1;
                row.Required = entry.Item.Required;
            }

            model.Items.Add(row);
        }

        var sectionOrder = model.Sections
            .Select((section, position) => (section.Id, Position: position))
            .ToDictionary(entry => entry.Id, entry => entry.Position, StringComparer.Ordinal);

        model.Items = model.Items
            .OrderBy(item => item.SectionId is not null && sectionOrder.TryGetValue(item.SectionId, out var position) ? position : int.MaxValue)
            .ThenBy(item => item.Order)
            .ToList();
    }

    /// <summary>
    /// Writes posted sections and items to the outline, as the editor's save does: sections without a title are left
    /// out, a section keeps its other release rules, and an item lands in the first section that names it. Without
    /// posted items (a new course) the sections keep the items they had.
    /// </summary>
    /// <param name="part">The course's outline.</param>
    /// <param name="model">The posted sections and items.</param>
    public static void Apply(CourseOutlinePart part, CourseOutlinePartViewModel model)
    {
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(model);

        var existing = part.Sections.ToDictionary(section => section.Id, StringComparer.Ordinal);
        var sections = new List<CourseSection>();

        foreach (var row in (model.Sections ?? []).Where(row => !string.IsNullOrWhiteSpace(row?.Title)).OrderBy(row => row.Order))
        {
            var id = string.IsNullOrWhiteSpace(row.Id) ? IdGenerator.GenerateId() : row.Id.Trim();
            var section = existing.TryGetValue(id, out var current) ? current : new CourseSection { Id = id };

            section.Title = row.Title.Trim();
            section.Summary = row.Summary?.Trim();
            section.ReleaseRules = section.ReleaseRules.Where(rule => rule.Name != LearningRuleNames.DaysAfterEnrollment).ToList();

            if (row.OpensDaysAfterEnrollment is > 0)
            {
                var rule = new LearningRuleSettings { Name = LearningRuleNames.DaysAfterEnrollment };
                rule.Values["Days"] = row.OpensDaysAfterEnrollment.Value.ToString(CultureInfo.InvariantCulture);
                section.ReleaseRules.Add(rule);
            }

            section.Items = [];
            sections.Add(section);
        }

        if (model.Items is { Count: > 0 })
        {
            foreach (var row in model.Items.Where(row => !string.IsNullOrEmpty(row?.ContentItemId)).OrderBy(row => row.Order))
            {
                var section = sections.FirstOrDefault(candidate => candidate.Id == row.SectionId);

                if (section is null || section.Items.Any(item => item.ContentItemId == row.ContentItemId))
                {
                    continue;
                }

                section.Items.Add(new CourseOutlineItem { ContentItemId = row.ContentItemId, Required = row.Required });
            }
        }
        else
        {
            // The items table was not posted, as on a new course: keep the items the sections had.
            foreach (var section in sections)
            {
                if (existing.TryGetValue(section.Id, out var current))
                {
                    section.Items = current.Items;
                }
            }
        }

        part.Sections = sections;
    }

    /// <summary>
    /// Gets the days after enrollment a section opens, or <see langword="null"/>.
    /// </summary>
    /// <param name="section">The section.</param>
    /// <returns>The days.</returns>
    public static int? DaysAfterEnrollment(CourseSection section)
    {
        var value = section?.ReleaseRules.FirstOrDefault(rule => rule.Name == LearningRuleNames.DaysAfterEnrollment)?.Get("Days");

        return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var days) ? days : null;
    }
}
