using System.ComponentModel.DataAnnotations;
using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Liquid;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.AI.Core.Handlers;

/// <summary>
/// Refuses an AI profile whose Liquid can't be rendered, such as instructions with a filter that isn't available: the
/// model would get the text with its braces. The editor names the field; this covers the API, recipes and AI tools.
/// </summary>
public sealed class AIProfileLiquidHandler : CatalogEntryHandlerBase<AIProfile>
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfileLiquidHandler"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIProfileLiquidHandler(IStringLocalizer<AIProfileLiquidHandler> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override Task ValidatingAsync(ValidatingContext<AIProfile> context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var profile = context.Model;

        profile.TryGet<AIProfileMetadata>(out var metadata);

        // Locked instructions can't be changed, so refusing them would keep the rest of the profile from being changed.
        if (!profile.GetSettings<AIProfileSettings>().LockSystemMessage && !RestrictedLiquid.TryValidate(metadata?.SystemMessage, out var error))
        {
            context.Result.Fail(new ValidationResult(S["The instructions aren't valid Liquid: {0}", error], [nameof(AIProfileMetadata.SystemMessage)]));
        }

        if (!RestrictedLiquid.TryValidate(metadata?.InitialPrompt, out error))
        {
            context.Result.Fail(new ValidationResult(S["The opening message isn't valid Liquid: {0}", error], [nameof(AIProfileMetadata.InitialPrompt)]));
        }

        if (profile.Type == AIProfileType.TemplatePrompt && !RestrictedLiquid.TryValidate(profile.PromptTemplate, out error))
        {
            context.Result.Fail(new ValidationResult(S["The prompt template isn't valid Liquid: {0}", error], [nameof(AIProfile.PromptTemplate)]));
        }

        return Task.CompletedTask;
    }
}
