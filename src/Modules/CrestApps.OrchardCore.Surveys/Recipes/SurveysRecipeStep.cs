using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Core.Indexes;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using OrchardCore;
using OrchardCore.Modules;
using OrchardCore.Recipes.Models;
using OrchardCore.Recipes.Services;
using YesSql;

namespace CrestApps.OrchardCore.Surveys.Recipes;

/// <summary>
/// Imports surveys with their versions and collectors. A survey is matched by id, then by name. Versions are immutable:
/// a version number the survey already has is skipped, and missing ones are created. Collectors without a token get a
/// new one; the anonymity secret is always made anew.
/// </summary>
internal sealed class SurveysRecipeStep : NamedRecipeStepHandler
{
    private readonly SurveyStore _surveyStore;
    private readonly SurveyVersionStore _versionStore;
    private readonly SurveyCollectorStore _collectorStore;
    private readonly ISurveyUserLookup _userLookup;
    private readonly SurveyAnonymitySecrets _secrets;
    private readonly IClock _clock;
    private readonly global::YesSql.ISession _session;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveysRecipeStep"/> class.
    /// </summary>
    /// <param name="surveyStore">The survey store.</param>
    /// <param name="versionStore">The version store.</param>
    /// <param name="collectorStore">The collector store.</param>
    /// <param name="userLookup">The user lookup, which turns user ids into user names and back.</param>
    /// <param name="secrets">The anonymity secrets.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="session">The YesSql session, for the responses of a survey that becomes anonymous.</param>
    public SurveysRecipeStep(
        SurveyStore surveyStore,
        SurveyVersionStore versionStore,
        SurveyCollectorStore collectorStore,
        ISurveyUserLookup userLookup,
        SurveyAnonymitySecrets secrets,
        IClock clock,
        global::YesSql.ISession session)
        : base(SurveysRecipeSteps.Surveys)
    {
        _session = session;
        _surveyStore = surveyStore;
        _versionStore = versionStore;
        _collectorStore = collectorStore;
        _userLookup = userLookup;
        _secrets = secrets;
        _clock = clock;
    }

    /// <inheritdoc />
    protected override async Task HandleAsync(RecipeExecutionContext context)
    {
        foreach (var token in SurveysRecipeJson.Array(context.Step, SurveysRecipeSteps.SurveysSection))
        {
            var name = SurveysRecipeJson.String(token, nameof(Survey.Name));

            if (string.IsNullOrEmpty(name))
            {
                context.Errors.Add("A survey in the Surveys step has no Name and was skipped.");

                continue;
            }

            name = name.Trim();

            // The same rule as the editor: the name is part of links and lookups, so it is lowercase letters, digits
            // and dashes only.
            if (!SurveyNames.IsValidName(name))
            {
                context.Errors.Add($"The survey name '{name}' in the Surveys step may hold only lowercase letters, digits and dashes; the survey was skipped.");

                continue;
            }

            var id = SurveysRecipeJson.String(token, nameof(Survey.ItemId));
            var survey = (string.IsNullOrEmpty(id) ? null : await _surveyStore.FindByIdAsync(id)) ?? await _surveyStore.FindByNameAsync(name);

            if (survey is not null && !string.Equals(survey.Name, name, StringComparison.Ordinal) && await _surveyStore.FindByNameAsync(name) is { } other && other.ItemId != survey.ItemId)
            {
                context.Errors.Add($"Another survey already uses the name '{name}'; the survey was skipped.");

                continue;
            }

            // The delete mark belongs to the site: a new survey starts without one, and an existing one keeps its own, so
            // a delete that stopped halfway still finishes.
            string[] handled = ["Versions", "Collectors", nameof(Survey.AnonymitySecret), nameof(Survey.PublishedVersionId), nameof(Survey.DeletingUtc), SurveysRecipeJson.OwnerUserName];
            var now = _clock.UtcNow;
            var isNew = survey is null;

            if (isNew)
            {
                survey = SurveysRecipeJson.Read<Survey>(token, handled);
                survey.ItemId = !string.IsNullOrEmpty(id) && UniqueId.IsValid(id) ? id : IdGenerator.GenerateId();
                survey.CreatedUtc = now;
                survey.PublishedVersionId = null;
            }
            else
            {
                var wasAnonymous = SurveyAnonymity.IsAnonymous(survey);
                var anonymity = survey.Access?.Anonymity ?? AnonymityMode.Identified;

                SurveysRecipeJson.Populate(survey, token, handled);

                // The same rule as the access page: anonymity can't change once the survey has real responses, which
                // were given under the other promise.
                survey.Access ??= new SurveyAccessSettings();

                if (survey.Access.Anonymity != anonymity && await HasResponsesAsync(survey.ItemId))
                {
                    context.Errors.Add($"The anonymity of the survey '{name}' can't change once it has responses; it stays {anonymity}.");
                    survey.Access.Anonymity = anonymity;
                }

                if (survey.Access.Anonymity == AnonymityMode.Anonymous)
                {
                    survey.Access.CollectIpAddress = false;
                }

                // A recipe that turns an identified survey anonymous clears its responses' site-wide numbers, which an
                // anonymous survey never shows next to a named response's number.
                if (!wasAnonymous && SurveyAnonymity.IsAnonymous(survey))
                {
                    await SurveyAnonymousNumbers.ClearAsync(new SurveyResponseStore(_session), survey.ItemId);
                }
            }

            // The staff pages show the kind, so a recipe's kind follows the same rule as every other write.
            var recipeKind = survey.Kind?.Trim();
            survey.Kind = SurveyKinds.IsValid(recipeKind) ? recipeKind : SurveyKinds.Survey;

            survey.Name = name;

            // The owner comes by user name; a survey that has an owner on this site keeps it.
            if (string.IsNullOrEmpty(survey.OwnerId)
                && SurveysRecipeJson.String(token, SurveysRecipeJson.OwnerUserName) is { Length: > 0 } ownerName
                && await _userLookup.FindUserIdAsync(ownerName) is { Length: > 0 } ownerId)
            {
                survey.OwnerId = ownerId;
                survey.Author = ownerName;
            }

            _secrets.EnsureProtected(survey);
            survey.Draft ??= new SurveyDefinition();
            survey.ModifiedUtc = now;

            await ImportVersionsAsync(survey, token, context);
            await ImportCollectorsAsync(survey, token);

            if (isNew)
            {
                await _surveyStore.CreateAsync(survey);
            }
            else
            {
                await _surveyStore.UpdateAsync(survey);
            }
        }
    }

    private async Task ImportVersionsAsync(Survey survey, JsonObject token, RecipeExecutionContext context)
    {
        var existing = (await _versionStore.ListBySurveyAsync(survey.ItemId)).ToDictionary(version => version.Number);

        foreach (var node in SurveysRecipeJson.Array(token, "Versions"))
        {
            var number = SurveysRecipeJson.Int(node, nameof(SurveyVersion.Number)) ?? 0;

            if (number <= 0)
            {
                context.Errors.Add($"A version of the survey '{survey.Name}' has no Number and was skipped.");

                continue;
            }

            // A published version never changes: a number the survey already has is kept as it is.
            if (existing.ContainsKey(number))
            {
                continue;
            }

            var version = SurveysRecipeJson.Read<SurveyVersion>(node, "PublishedByUserName", nameof(SurveyVersion.SurveyId), nameof(SurveyVersion.PublishedBy));
            var versionId = SurveysRecipeJson.String(node, nameof(SurveyVersion.ItemId));

            version.ItemId = !string.IsNullOrEmpty(versionId) && UniqueId.IsValid(versionId) && await _versionStore.FindByIdAsync(versionId) is null
                ? versionId
                : IdGenerator.GenerateId();
            version.SurveyId = survey.ItemId;
            version.Number = number;
            version.Definition ??= new SurveyDefinition();

            // A published version skips the publisher's checks, so the one that keeps answers apart is made here.
            if (SurveyDefinitionValidator.HasTooLongRowId(version.Definition))
            {
                context.Errors.Add($"Version {number} of the survey '{survey.Name}' has a matrix row id longer than 64 characters and was skipped.");

                continue;
            }

            version.PublishedBy = await _userLookup.FindUserIdAsync(SurveysRecipeJson.String(node, "PublishedByUserName"));

            if (version.PublishedUtc == default)
            {
                version.PublishedUtc = _clock.UtcNow;
            }

            await _versionStore.CreateAsync(version);
            existing[number] = version;
        }

        // The published version is set last, once every version of the step exists.
        if (survey.PublishedVersionNumber > 0 && existing.TryGetValue(survey.PublishedVersionNumber, out var published))
        {
            survey.PublishedVersionId = published.ItemId;
        }
        else if (survey.PublishedVersionNumber > 0)
        {
            context.Errors.Add($"The survey '{survey.Name}' names published version {survey.PublishedVersionNumber}, which neither the site nor the step has.");
            survey.PublishedVersionNumber = existing.Count > 0 ? existing.Keys.Max() : 0;
            survey.PublishedVersionId = existing.Count > 0 ? existing[survey.PublishedVersionNumber].ItemId : null;
        }
        else if (!string.IsNullOrEmpty(survey.PublishedVersionId))
        {
            // A file of a survey never published, imported onto one that is: there is no unpublishing, so the survey keeps
            // the version it serves, and its number stays in step with it.
            var kept = existing.Values.FirstOrDefault(version => string.Equals(version.ItemId, survey.PublishedVersionId, StringComparison.Ordinal));

            if (kept is not null)
            {
                survey.PublishedVersionNumber = kept.Number;
            }
            else
            {
                survey.PublishedVersionId = null;
            }
        }
    }

    // Whether the survey has a response that is not a test response.
    private async Task<bool> HasResponsesAsync(string surveyId)
        => await _session.QueryIndex<SurveyResponseIndex>(index => index.SurveyId == surveyId && !index.IsTest, collection: SurveysConstants.ResponsesCollectionName).CountAsync() > 0;

    private async Task ImportCollectorsAsync(Survey survey, JsonObject token)
    {
        var collectors = await _collectorStore.ListBySurveyAsync(survey.ItemId);

        foreach (var node in SurveysRecipeJson.Array(token, "Collectors"))
        {
            var collectorId = SurveysRecipeJson.String(node, nameof(SurveyCollector.ItemId));
            var collectorName = SurveysRecipeJson.String(node, nameof(SurveyCollector.Name));
            var collector = collectors.FirstOrDefault(item => item.ItemId == collectorId)
                ?? collectors.FirstOrDefault(item => !string.IsNullOrEmpty(collectorName) && string.Equals(item.Name, collectorName, StringComparison.OrdinalIgnoreCase));
            var token2 = SurveysRecipeJson.String(node, nameof(SurveyCollector.Token));
            var passwordHash = SurveysRecipeJson.String(node, nameof(SurveyCollector.PasswordHash));

            if (collector is null)
            {
                var imported = SurveysRecipeJson.Read<SurveyCollector>(node, nameof(SurveyCollector.SurveyId));

                imported.ItemId = !string.IsNullOrEmpty(collectorId) && UniqueId.IsValid(collectorId) && await _collectorStore.FindByIdAsync(collectorId) is null
                    ? collectorId
                    : IdGenerator.GenerateId();
                imported.SurveyId = survey.ItemId;
                imported.CreatedUtc = _clock.UtcNow;
                imported.ModifiedUtc = _clock.UtcNow;

                // A token exported without secrets is replaced by a new one, so a link never collides with another site's.
                imported.Token = token2 is not null && await _collectorStore.FindByTokenAsync(token2) is null ? token2 : SurveyTokens.NewCollectorToken();
                imported.PasswordHash = passwordHash;

                await _collectorStore.CreateAsync(imported);

                continue;
            }

            var keepToken = collector.Token;
            var keepHash = collector.PasswordHash;

            SurveysRecipeJson.Populate(collector, node, nameof(SurveyCollector.SurveyId), nameof(SurveyCollector.Token), nameof(SurveyCollector.PasswordHash));
            collector.SurveyId = survey.ItemId;
            collector.ModifiedUtc = _clock.UtcNow;
            collector.Token = token2 is not null && (token2 == keepToken || await _collectorStore.FindByTokenAsync(token2) is null) ? token2 : keepToken;
            collector.PasswordHash = passwordHash ?? keepHash;

            await _collectorStore.UpdateAsync(collector);
        }
    }
}
