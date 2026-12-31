using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Services;
using CrestApps.Core.Services;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Models;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Services;
using CrestApps.OrchardCore.Core.Recipes;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;
using OrchardCore.Recipes.Models;
using OrchardCore.Recipes.Services;

namespace CrestApps.OrchardCore.AI.Recipes;

internal sealed class CreateAIProfileFromTemplateStep : NamedRecipeStepHandler
{
    public const string StepKey = "CreateAIProfileFromTemplate";

    private readonly IAIProfileManager _profileManager;
    private readonly INamedSourceCatalogManager<AIProfileTemplate> _templateManager;
    private readonly AIProfileTemplateProfileFactory _profileFactory;
    private readonly IEnumerable<IAIProfileTemplateApplicationHandler> _handlers;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    public CreateAIProfileFromTemplateStep(
        IAIProfileManager profileManager,
        INamedSourceCatalogManager<AIProfileTemplate> templateManager,
        AIProfileTemplateProfileFactory profileFactory,
        IEnumerable<IAIProfileTemplateApplicationHandler> handlers,
        ILogger<CreateAIProfileFromTemplateStep> logger,
        IStringLocalizer<CreateAIProfileFromTemplateStep> stringLocalizer)
        : base(StepKey)
    {
        _profileManager = profileManager;
        _templateManager = templateManager;
        _profileFactory = profileFactory;
        _handlers = handlers;
        _logger = logger;
        S = stringLocalizer;
    }

    protected override async Task HandleAsync(RecipeExecutionContext context)
    {
        var model = context.Step.ToObject<CreateAIProfileFromTemplateStepModel>();
        var tokens = model.Profiles?.Cast<JsonObject>() ?? [];

        foreach (var token in tokens)
        {
            var templateId = token[nameof(CreateAIProfileFromTemplateModel.TemplateId)]?.GetValue<string>()?.Trim();

            if (string.IsNullOrEmpty(templateId))
            {
                context.Errors.Add(S["'{0}' is required for '{1}' recipe step.", nameof(CreateAIProfileFromTemplateModel.TemplateId), StepKey]);
                continue;
            }

            var template = await _templateManager.FindByIdAsync(templateId)
                ?? await _templateManager.FindByNameAsync(templateId);

            if (template is null)
            {
                context.Errors.Add(S["AI template '{0}' could not be found.", templateId]);
                continue;
            }

            if (template.Source != AITemplateSources.Profile)
            {
                context.Errors.Add(S["AI template '{0}' is not a profile template.", templateId]);
                continue;
            }

            var tokenOverrides = token.DeepClone() as JsonObject ?? [];
            tokenOverrides.Remove(nameof(CreateAIProfileFromTemplateModel.TemplateId));

            var existing = await GetExistingProfileAsync(tokenOverrides);
            var isNew = existing is null;

            // The template and the overrides are applied to a profile that isn't stored (a copy of the existing one),
            // which is validated before anything is written, as the AI profile step checks an update on a detached
            // copy: the manager writes a profile as it applies JSON to it.
            var candidate = isNew ? await _profileManager.NewAsync(new JsonObject()) : existing.Clone();

            // As on the page, the tools and agents of the template that this site doesn't have are left out. The ones the
            // overrides name are the recipe's own choice and stay.
            await _profileFactory.ApplyAsync(candidate, template);

            var leftOut = AIProfileTemplateProfileFactory.GetLeftOut(candidate, template);

            await CatalogEntryDetachedUpdate.ApplyAsync(candidate, tokenOverrides);

            var id = tokenOverrides[nameof(AIProfile.ItemId)]?.GetValue<string>();

            if (isNew && !string.IsNullOrEmpty(id) && UniqueId.IsValid(id))
            {
                candidate.ItemId = id;
            }

            var validationResult = await _profileManager.ValidateAsync(candidate);

            if (!validationResult.Succeeded)
            {
                foreach (var error in validationResult.Errors)
                {
                    context.Errors.Add(error.ErrorMessage);
                }

                continue;
            }

            // As the editor's factory does: every template handler finishes the profile before it is saved, so a
            // profile made by a recipe is the same as one made on the page, and what the handlers change is saved.
            await _handlers.InvokeAsync((handler, ctx) => handler.AppliedAsync(ctx), new AIProfileTemplateAppliedContext(candidate, template) { IsNew = isNew }, _logger);

            if (isNew)
            {
                await _profileManager.CreateAsync(candidate);
            }
            else
            {
                CopyTo(candidate, existing);

                await _profileManager.UpdateAsync(existing);
            }

            if (leftOut.Length > 0 && _logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation(
                    "The AI template '{TemplateId}' names tools or agents this site doesn't have, so the profile '{ProfileName}' didn't get them from it: {Names}.",
                    templateId.SanitizeLogValue(),
                    candidate.Name.SanitizeLogValue(),
                    string.Join(", ", leftOut).SanitizeLogValue());
            }
        }
    }

    // The stored profile takes what the template, the overrides and the template handlers gave the copy. Its own
    // version number stays: the update numbers the next version once.
    private static void CopyTo(AIProfile candidate, AIProfile existing)
    {
        // It leaves out what identifies a profile and who made it, which a recipe may set, as the AI profile step does.
        AIProfileVersionRestorer.Restore(existing, candidate);

        existing.Name = candidate.Name;
        existing.Type = candidate.Type;
        existing.Source = candidate.Source;
        existing.OwnerId = candidate.OwnerId;
        existing.Author = candidate.Author;
        existing.CreatedUtc = candidate.CreatedUtc;
#pragma warning disable CS0618 // Type or member is obsolete - an older profile, and a recipe exported from it, still name a connection.
        existing.ConnectionName = candidate.ConnectionName;
#pragma warning restore CS0618
    }

    private async Task<AIProfile> GetExistingProfileAsync(JsonObject token)
    {
        var id = token[nameof(AIProfile.ItemId)]?.GetValue<string>();

        if (!string.IsNullOrWhiteSpace(id))
        {
            var existing = await _profileManager.FindByIdAsync(id);

            if (existing is not null)
            {
                return existing;
            }
        }

        var name = token[nameof(AIProfile.Name)]?.GetValue<string>()?.Trim();

        if (!string.IsNullOrEmpty(name))
        {
            return await _profileManager.FindByNameAsync(name);
        }

        return null;
    }

    private sealed class CreateAIProfileFromTemplateStepModel
    {
        public JsonArray Profiles { get; set; }
    }

    private sealed class CreateAIProfileFromTemplateModel
    {
        public string TemplateId { get; set; }
    }
}
