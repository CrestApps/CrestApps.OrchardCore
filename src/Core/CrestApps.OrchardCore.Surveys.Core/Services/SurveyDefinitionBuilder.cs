using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;

namespace CrestApps.OrchardCore.Surveys.Core.Services;

/// <summary>
/// Builds the definition a new survey starts with, and prepares a definition to be stored as a draft.
/// </summary>
public sealed class SurveyDefinitionBuilder
{
    private readonly IEnumerable<ISurveyTemplateProvider> _templateProviders;
    private readonly ISurveyControlRegistry _registry;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyDefinitionBuilder"/> class.
    /// </summary>
    /// <param name="templateProviders">The template providers.</param>
    /// <param name="registry">The question type registry.</param>
    public SurveyDefinitionBuilder(IEnumerable<ISurveyTemplateProvider> templateProviders, ISurveyControlRegistry registry)
    {
        _templateProviders = templateProviders;
        _registry = registry;
    }

    /// <summary>
    /// Builds the definition of a new survey: a copy of the passed-in definition, else of the template's, else a blank one.
    /// </summary>
    /// <param name="request">What to create.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The definition, ready to be stored.</returns>
    public async Task<SurveyDefinition> BuildAsync(SurveyCreateRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var definition = request.Definition is not null
            ? SurveyDefinitionCloner.Clone(request.Definition)
            : await BuildFromTemplateAsync(request.Template, cancellationToken);

        if (definition is null)
        {
            definition = new SurveyDefinition();
        }
        else
        {
            // A template or a passed-in definition is copied with new ids, so two surveys never share one.
            SurveyDefinitionCloner.RegenerateIds(definition);
        }

        // Respondents see the definition's title. A template brings its own ("Untitled survey"), which says nothing about
        // the survey made from it, so the given title takes its place; a passed-in definition keeps the title it has.
        if (string.IsNullOrWhiteSpace(definition.Title) || (request.Definition is null && !string.IsNullOrWhiteSpace(request.Title)))
        {
            definition.Title = request.Title?.Trim();
        }

        Prepare(definition);

        return definition;
    }

    /// <summary>
    /// Makes sure a definition has a page and a default ending, and that its rules name choices by id.
    /// </summary>
    /// <param name="definition">The definition, changed in place.</param>
    public void Prepare(SurveyDefinition definition)
    {
        SurveyDefinitions.EnsureBasics(definition);
        SurveyRuleChoices.UseIds(definition, _registry);
    }

    private async Task<SurveyDefinition> BuildFromTemplateAsync(string template, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(template))
        {
            return null;
        }

        foreach (var provider in _templateProviders)
        {
            var definition = await provider.BuildAsync(template, cancellationToken);

            if (definition is not null)
            {
                return definition;
            }
        }

        return null;
    }
}
