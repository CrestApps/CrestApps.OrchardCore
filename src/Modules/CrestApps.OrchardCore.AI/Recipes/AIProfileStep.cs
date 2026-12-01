using System.ComponentModel.DataAnnotations;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.Core.Recipes;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.AI.Recipes;

/// <summary>
/// Imports AI profiles. A profile is matched by its item id, then by its name. An update is checked on a detached copy
/// before it is written, so a profile that fails validation, or would offer a tool to people who may not use it
/// (SEC-A3), is reported as a recipe error and left as it was.
/// </summary>
internal sealed class AIProfileStep : NamedCatalogRecipeStep<AIProfile>
{
    /// <summary>
    /// The recipe step key used to identify this handler.
    /// </summary>
    public const string StepKey = "AIProfile";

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
        : base(StepKey, "Profiles", profileManager)
    {
        _exposureValidator = exposureValidator;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override bool MatchByName => true;

    /// <inheritdoc/>
    protected override async ValueTask ValidatingAsync(AIProfile entry, ValidationResultDetails result)
    {
        foreach (var error in await _exposureValidator.GetErrorsAsync(entry))
        {
            result.Fail(new ValidationResult(error));
        }
    }
}
