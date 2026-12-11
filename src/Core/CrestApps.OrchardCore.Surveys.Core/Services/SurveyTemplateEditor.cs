using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Surveys.Core.Services;

/// <summary>
/// Checks and applies the fields of a survey template as the template editor saves them, and finds the survey a new
/// template may copy. The Survey Templates pages and the AI tools use it, so a template made either way follows the same
/// rules.
/// </summary>
public sealed class SurveyTemplateEditor
{
    /// <summary>
    /// The icon a template gets when none is given.
    /// </summary>
    public const string DefaultIcon = "fa-solid fa-clipboard-list";

    private readonly SurveyTemplateStore _store;
    private readonly SurveyStore _surveys;
    private readonly ISurveyAuthorizationService _surveyAuthorization;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyTemplateEditor"/> class.
    /// </summary>
    /// <param name="store">The template store.</param>
    /// <param name="surveys">The survey store.</param>
    /// <param name="surveyAuthorization">The survey authorization service.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public SurveyTemplateEditor(
        SurveyTemplateStore store,
        SurveyStore surveys,
        ISurveyAuthorizationService surveyAuthorization,
        IClock clock,
        IStringLocalizer<SurveyTemplateEditor> stringLocalizer)
    {
        _store = store;
        _surveys = surveys;
        _surveyAuthorization = surveyAuthorization;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <summary>
    /// Makes a new, unsaved template owned by a user.
    /// </summary>
    /// <param name="user">The user who adds it.</param>
    /// <returns>The template.</returns>
    public SurveyTemplate New(ClaimsPrincipal user)
        => new()
        {
            ItemId = IdGenerator.GenerateId(),
            CreatedUtc = _clock.UtcNow,
            OwnerId = SurveyUserIds.Of(user),
            Author = user?.Identity?.Name,
        };

    /// <summary>
    /// Finds a survey to copy into a template. A template carries the draft with its answer keys, so the user must be
    /// allowed to edit the survey; course-owned surveys are never copied.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="surveyId">The survey, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The survey, or <see langword="null"/> when there is none the user may copy.</returns>
    public async Task<Survey> FindCopyableSurveyAsync(ClaimsPrincipal user, string surveyId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(surveyId))
        {
            return null;
        }

        var survey = await _surveys.FindByIdAsync(surveyId, cancellationToken);

        if (survey is null || survey.Owner is not null
            || !await _surveyAuthorization.AuthorizeAsync(user, survey, SurveyOperation.Manage, cancellationToken))
        {
            return null;
        }

        return survey;
    }

    /// <summary>
    /// Checks the fields of a template and, when they are valid, applies them: the title is required, the technical name
    /// (made from the title when empty) must be free and not the blank template's, the kind must be one the pages offer,
    /// and the questions come from the survey copied (a new template only, when no questions are given) or from the
    /// questions given as JSON of a survey definition.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="template">The template, changed only when the fields are valid.</param>
    /// <param name="fields">The fields.</param>
    /// <param name="isNew">Whether the template is new.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The errors, keyed by the field they are about; empty when the template was changed.</returns>
    public async Task<IReadOnlyList<SurveyFieldError>> ApplyAsync(ClaimsPrincipal user, SurveyTemplate template, SurveyTemplateFields fields, bool isNew, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(fields);

        var errors = new List<SurveyFieldError>();
        var name = SurveyNames.Slugify(string.IsNullOrWhiteSpace(fields.Name) ? fields.Title : fields.Name);

        if (string.IsNullOrWhiteSpace(fields.Title))
        {
            errors.Add(new(nameof(SurveyTemplateFields.Title), S["The title is required."]));
        }

        if (string.IsNullOrEmpty(name) || string.Equals(name, SurveyTemplateNames.Blank, StringComparison.OrdinalIgnoreCase))
        {
            errors.Add(new(nameof(SurveyTemplateFields.Name), S["Enter another technical name."]));
        }
        else if (await _store.FindByNameAsync(name, cancellationToken) is { } existing && existing.ItemId != template.ItemId)
        {
            errors.Add(new(nameof(SurveyTemplateFields.Name), S["Another template already has this technical name."]));
        }

        // The select offers the built-in kinds and a template's own; a posted kind is checked here, since the staff pages
        // show it.
        if (!string.IsNullOrWhiteSpace(fields.Kind) && !SurveyKinds.IsValid(fields.Kind.Trim()))
        {
            errors.Add(new(nameof(SurveyTemplateFields.Kind), S["Pick a kind from the list."]));
        }

        var definition = new SurveyDefinition();

        if (fields.KeepDefinition)
        {
            definition = template.Definition ?? definition;
        }
        else if (isNew && string.IsNullOrWhiteSpace(fields.DefinitionJson) && !string.IsNullOrEmpty(fields.FromSurveyId))
        {
            var survey = await FindCopyableSurveyAsync(user, fields.FromSurveyId, cancellationToken);

            if (survey is null)
            {
                errors.Add(new(nameof(SurveyTemplateFields.FromSurveyId), S["Pick a survey you may edit."]));
            }
            else
            {
                definition = survey.Draft ?? definition;
            }
        }
        else if (!string.IsNullOrWhiteSpace(fields.DefinitionJson))
        {
            try
            {
                definition = JsonSerializer.Deserialize<SurveyDefinition>(fields.DefinitionJson, CatalogDeploymentSerializer.Options) ?? definition;
            }
            catch (JsonException)
            {
                errors.Add(new(nameof(SurveyTemplateFields.DefinitionJson), S["The questions are not valid JSON of a survey definition."]));
            }
        }

        if (errors.Count > 0)
        {
            return errors;
        }

        SurveyDefinitions.EnsureBasics(definition);

        template.Title = fields.Title.Trim();
        template.Name = name;
        template.Description = fields.Description?.Trim();
        template.Kind = string.IsNullOrWhiteSpace(fields.Kind) ? SurveyKinds.Survey : fields.Kind.Trim();
        template.Icon = string.IsNullOrWhiteSpace(fields.Icon) ? DefaultIcon : fields.Icon.Trim();
        template.Position = fields.Position;
        template.Definition = definition;

        return errors;
    }

    /// <summary>
    /// Saves a template the fields were applied to.
    /// </summary>
    /// <param name="template">The template.</param>
    /// <param name="isNew">Whether it is new.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when it is saved.</returns>
    public async Task SaveAsync(SurveyTemplate template, bool isNew, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(template);

        if (isNew)
        {
            await _store.CreateAsync(template, cancellationToken);

            return;
        }

        template.ModifiedUtc = _clock.UtcNow;
        await _store.UpdateAsync(template, cancellationToken);
    }
}

/// <summary>
/// The fields of the template editor.
/// </summary>
public sealed class SurveyTemplateFields
{
    /// <summary>
    /// Gets or sets the title.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets the technical name, made from the title when empty.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the description.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the kind: survey, quiz or poll.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the icon class.
    /// </summary>
    public string Icon { get; set; }

    /// <summary>
    /// Gets or sets the position among the templates.
    /// </summary>
    public int Position { get; set; }

    /// <summary>
    /// Gets or sets the questions, as JSON of a survey definition.
    /// </summary>
    public string DefinitionJson { get; set; }

    /// <summary>
    /// Gets or sets the survey whose draft a new template copies when no questions are given.
    /// </summary>
    public string FromSurveyId { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the template keeps its questions as they are, for an editor that changes
    /// only its other fields; <see cref="DefinitionJson"/> and <see cref="FromSurveyId"/> are then ignored.
    /// </summary>
    public bool KeepDefinition { get; set; }
}
