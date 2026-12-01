using System.ComponentModel.DataAnnotations;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.Core.Recipes;
using Microsoft.Extensions.Localization;
using OrchardCore.Recipes.Models;

namespace CrestApps.OrchardCore.AI.Recipes;

/// <summary>
/// Imports AI profiles. A profile is matched by its item id, then by its name. An update is checked on a detached copy
/// before it is written, so a profile that fails validation, or would offer a tool to people who may not use it
/// (SEC-A3), is reported as a recipe error and left as it was.
/// </summary>
/// <remarks>
/// The step stays on <see cref="CatalogRecipeStepBase{TEntry}"/> rather than <see cref="NamedCatalogRecipeStep{TEntry}"/>:
/// the AI profile editor still holds its rules in display drivers, which the validation ownership gates refuse for
/// entries imported through the Core catalog recipe step. It checks updates on a detached copy the same way.
/// </remarks>
internal sealed class AIProfileStep : CatalogRecipeStepBase<AIProfile>
{
    /// <summary>
    /// The recipe step key used to identify this handler.
    /// </summary>
    public const string StepKey = "AIProfile";

    private readonly IAIProfileManager _profileManager;
    private readonly AIProfileToolExposureValidator _exposureValidator;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfileStep"/> class.
    /// </summary>
    /// <param name="profileManager">The AI profile manager.</param>
    /// <param name="exposureValidator">Finds tools that people who can use the profile may not use.</param>
    /// <param name="stringLocalizer">The string localizer for error messages.</param>
    public AIProfileStep(
        IAIProfileManager profileManager,
        AIProfileToolExposureValidator exposureValidator,
        IStringLocalizer<AIProfileStep> stringLocalizer)
        : base(StepKey, "Profiles")
    {
        _profileManager = profileManager;
        _exposureValidator = exposureValidator;
        S = stringLocalizer;
    }

    protected override ValueTask<AIProfile> FindByIdAsync(string id)
        => _profileManager.FindByIdAsync(id);

    protected override async ValueTask<CatalogRecipeLookup<AIProfile>> FindExistingAsync(JsonObject token, RecipeExecutionContext context)
    {
        var name = token[nameof(AIProfile.Name)]?.GetValue<string>()?.Trim();

        return CatalogRecipeLookup<AIProfile>.Found(string.IsNullOrEmpty(name) ? null : await _profileManager.FindByNameAsync(name));
    }

    // The JSON is applied to a copy through the profile's handlers, as the update will apply it; the stored profile is
    // written in CommitUpdateAsync once the copy is valid.
    protected override async ValueTask<AIProfile> PrepareUpdateAsync(AIProfile entry, JsonObject token)
    {
        var candidate = entry.Clone();

        await CatalogEntryDetachedUpdate.ApplyAsync(candidate, token);

        return candidate;
    }

    protected override ValueTask CommitUpdateAsync(AIProfile entry, JsonObject token)
        => _profileManager.UpdateAsync(entry, token);

    protected override ValueTask<AIProfile> NewAsync(JsonObject token, RecipeExecutionContext context)
        => _profileManager.NewAsync(token);

    protected override async ValueTask<ValidationResultDetails> ValidateAsync(AIProfile entry)
    {
        var result = await _profileManager.ValidateAsync(entry);

        foreach (var error in await _exposureValidator.GetErrorsAsync(entry))
        {
            result.Fail(new ValidationResult(error));
        }

        return result;
    }

    protected override ValueTask CreateAsync(AIProfile entry)
        => _profileManager.CreateAsync(entry);
}
