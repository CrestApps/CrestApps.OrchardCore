using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Surveys.Models;
using CrestApps.OrchardCore.Learning.Surveys.ViewModels;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.Core.Indexes;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore;
using OrchardCore.ContentManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using YesSql;

namespace CrestApps.OrchardCore.Learning.Surveys.Drivers;

/// <summary>
/// Renders an evaluation rule's admin list row and its editor: the survey, the courses it is about, and who is asked when.
/// </summary>
internal sealed class EvaluationRuleDisplayDriver : DisplayDriver<EvaluationRule>
{
    private const int MaxSurveyOptions = 500;

    private static readonly LocalizationSource _coursesSource = LocalizationSource.Create<EvaluationRuleDisplayDriver>("Courses the rule is for");
    private static readonly LocalizationSource _timingSource = LocalizationSource.Create<EvaluationRuleDisplayDriver>("Who is asked and when");

    private readonly ISession _session;
    private readonly IContentManager _contentManager;
    private readonly CourseCategoryService _categories;
    private readonly IServiceProvider _serviceProvider;

    private Dictionary<string, string> _surveyTitles;

    /// <summary>
    /// Initializes a new instance of the <see cref="EvaluationRuleDisplayDriver"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="categories">The course categories.</param>
    /// <param name="serviceProvider">The services, for Staff, which a site may not have.</param>
    public EvaluationRuleDisplayDriver(
        ISession session,
        IContentManager contentManager,
        CourseCategoryService categories,
        IServiceProvider serviceProvider)
    {
        _session = session;
        _contentManager = contentManager;
        _categories = categories;
        _serviceProvider = serviceProvider;
    }

    /// <inheritdoc />
    public override Task<IDisplayResult> DisplayAsync(EvaluationRule rule, BuildDisplayContext context)
    {
        // The row's classes and attributes are rendered on its row element, in both admin list layouts.
        if (context.DisplayType is OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid
            && context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = rule.DisplayText?.ToLowerInvariant() ?? string.Empty;
        }

        return CombineAsync(
            View("EvaluationRule_Fields_SummaryAdmin", rule)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            Initialize<EvaluationRuleRowViewModel>("EvaluationRule_Description_SummaryAdmin", async model => model.SurveyTitle = (await GetSurveyTitlesAsync(rule.SurveyId)).GetValueOrDefault(rule.SurveyId ?? string.Empty))
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:5"),
            View("EvaluationRule_Who_SummaryAdmin", rule)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Who:1"),
            View("EvaluationRule_When_SummaryAdmin", rule)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "When:1"),
            View("EvaluationRule_Status_SummaryAdmin", rule)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Status:1"),
            View("EvaluationRule_Buttons_SummaryAdmin", rule).Location("Actions:5"));
    }

    /// <inheritdoc />
    public override IDisplayResult Edit(EvaluationRule rule, BuildEditorContext context)
        => Combine(
            Initialize<EvaluationRuleViewModel>("EvaluationRuleGeneral_Edit", async model =>
            {
                model.DisplayText = rule.DisplayText;
                model.Enabled = rule.Enabled;
                model.SurveyId = rule.SurveyId;
                model.Surveys = [.. (await GetSurveyTitlesAsync(rule.SurveyId)).OrderBy(pair => pair.Value, StringComparer.CurrentCultureIgnoreCase).Select(pair => new SelectListItem(pair.Value, pair.Key))];
            }).Location(l => l.Zone("Content", "1").Card(CommonLocalizationSources.General, "10")),
            Initialize<EvaluationRuleViewModel>("EvaluationRuleCourses_Edit", async model =>
            {
                model.CourseIds = [.. rule.CourseIds ?? []];
                model.CategoryIds = [.. rule.CategoryIds ?? []];
                model.CoursesJson = await CoursePickerItems.GetChosenJsonAsync(_contentManager, rule.CourseIds);

                if (await _categories.GetTreeAsync() is { } tree)
                {
                    model.Categories = [.. tree.Nodes.Select(node => new SelectListItem(tree.GetPathText(node.Id), node.Id))];
                }
            }).Location(l => l.Zone("Content", "2").Card(_coursesSource, "20")),
            Initialize<EvaluationRuleViewModel>("EvaluationRuleTiming_Edit", model =>
            {
                model.Who = rule.Who;
                model.DaysAfterCompletion = rule.DaysAfterCompletion;
                model.MinimumDaysBetween = rule.MinimumDaysBetween;
                model.ShareWithLearner = rule.ShareWithLearner;
                model.HasStaff = _serviceProvider.GetService<IStaffMemberManager>() is not null;
            }).Location(l => l.Zone("Content", "3").Card(_timingSource, "30")));

    /// <inheritdoc />
    public override async Task<IDisplayResult> UpdateAsync(EvaluationRule rule, UpdateEditorContext context)
    {
        var model = new EvaluationRuleViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        rule.DisplayText = model.DisplayText?.Trim();
        rule.Enabled = model.Enabled;
        rule.SurveyId = model.SurveyId;
        rule.CourseIds = Clean(model.CourseIds);
        rule.CategoryIds = Clean(model.CategoryIds);
        rule.Who = model.Who;
        rule.DaysAfterCompletion = model.DaysAfterCompletion;
        rule.MinimumDaysBetween = model.MinimumDaysBetween;
        rule.ShareWithLearner = model.ShareWithLearner;

        // What a rule needs is checked by its handler, for the editor, a recipe and a deployment plan alike.
        return Edit(rule, context);
    }

    // The first surveys by title, read once for the page from the index (no survey is loaded), and the one a rule names.
    private async Task<Dictionary<string, string>> GetSurveyTitlesAsync(string surveyId)
    {
        _surveyTitles ??= (await _session.QueryIndex<SurveyIndex>(collection: SurveysConstants.CollectionName)
            .OrderBy(index => index.Title)
            .ThenBy(index => index.Id)
            .Take(MaxSurveyOptions)
            .ListAsync())
            .ToDictionary(row => row.ItemId, TitleOf, StringComparer.Ordinal);

        if (!string.IsNullOrEmpty(surveyId)
            && !_surveyTitles.ContainsKey(surveyId)
            && await _session.QueryIndex<SurveyIndex>(index => index.ItemId == surveyId, collection: SurveysConstants.CollectionName).FirstOrDefaultAsync() is { } row)
        {
            _surveyTitles[surveyId] = TitleOf(row);
        }

        return _surveyTitles;
    }

    private static string TitleOf(SurveyIndex row)
        => row.Title ?? row.Name ?? row.ItemId;

    private static List<string> Clean(IEnumerable<string> values)
        => [.. (values ?? []).Where(value => !string.IsNullOrWhiteSpace(value)).Distinct(StringComparer.Ordinal)];
}
