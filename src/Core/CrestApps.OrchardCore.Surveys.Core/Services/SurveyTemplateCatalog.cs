using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;

namespace CrestApps.OrchardCore.Surveys.Core.Services;

/// <summary>
/// The work of the new survey page: the templates every <see cref="ISurveyTemplateProvider"/> offers, in the page's
/// order, the check of an optional technical name, and a new draft made from a template. The Create page and the AI
/// tool that drafts a survey from a template share it.
/// </summary>
public sealed class SurveyTemplateCatalog
{
    private readonly IEnumerable<ISurveyTemplateProvider> _providers;
    private readonly ISurveyManager _manager;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyTemplateCatalog"/> class.
    /// </summary>
    /// <param name="providers">The template providers.</param>
    /// <param name="manager">The survey manager.</param>
    public SurveyTemplateCatalog(IEnumerable<ISurveyTemplateProvider> providers, ISurveyManager manager)
    {
        _providers = providers;
        _manager = manager;
    }

    /// <summary>
    /// Lists the templates of every provider, by position and then by title, as the new survey page shows them.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The templates.</returns>
    public async Task<IReadOnlyList<SurveyTemplateDescriptor>> ListAsync(CancellationToken cancellationToken = default)
    {
        var templates = new List<SurveyTemplateDescriptor>();

        foreach (var provider in _providers ?? [])
        {
            templates.AddRange(await provider.GetTemplatesAsync(cancellationToken) ?? []);
        }

        return templates
            .Where(template => template is not null)
            .OrderBy(template => template.Position)
            .ThenBy(template => template.Title, StringComparer.CurrentCulture)
            .ToList();
    }

    /// <summary>
    /// Checks the technical name an author asked for. An empty name is fine: the survey's title gives one.
    /// </summary>
    /// <param name="name">The name, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What is wrong with it, or <see cref="SurveyNameProblem.None"/>.</returns>
    public async Task<SurveyNameProblem> CheckNameAsync(string name, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return SurveyNameProblem.None;
        }

        if (!SurveyNames.IsValidName(name.Trim()))
        {
            return SurveyNameProblem.Invalid;
        }

        return await _manager.FindByNameAsync(name.Trim(), cancellationToken) is not null
            ? SurveyNameProblem.Taken
            : SurveyNameProblem.None;
    }

    /// <summary>
    /// Creates a draft survey from a template, of the template's kind. The caller has checked the name
    /// (<see cref="CheckNameAsync"/>) and that the person may create surveys.
    /// </summary>
    /// <param name="template">The template.</param>
    /// <param name="title">The title.</param>
    /// <param name="name">The technical name, or <see langword="null"/> to make one from the title.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The new survey.</returns>
    public Task<Survey> CreateAsync(SurveyTemplateDescriptor template, string title, string name, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(template);

        return _manager.CreateSurveyAsync(new SurveyCreateRequest
        {
            Title = title?.Trim(),
            Name = string.IsNullOrWhiteSpace(name) ? null : name.Trim(),
            Kind = template.Kind,
            Template = template.Name,
        }, cancellationToken);
    }
}
