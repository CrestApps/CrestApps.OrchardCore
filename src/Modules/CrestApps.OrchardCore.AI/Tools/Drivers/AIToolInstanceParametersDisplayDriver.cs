using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.AI.Tooling.Instances;
using CrestApps.Core.AI.Tooling.Parameters;
using CrestApps.OrchardCore.AI.Tools.Services;
using CrestApps.OrchardCore.AI.ViewModels;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.AI.Tools.Drivers;

/// <summary>
/// Renders the optional user-declared parameters editor on a tool instance, for sources that opt into
/// parameter support by declaring <see cref="AIToolInstanceParameterCapabilities"/>. Values are persisted
/// to <see cref="AIToolInstanceParametersMetadata"/> on the instance.
/// </summary>
internal sealed class AIToolInstanceParametersDisplayDriver : DisplayDriver<AIToolInstance>
{
    private static readonly LocalizationSource _parametersSource = LocalizationSource.Create<AIToolInstanceParametersDisplayDriver>("Parameters");

    private readonly AIOptions _aiOptions;
    private readonly IEnumerable<IAIToolParameterContextResolver> _contextResolvers;
    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly HttpApiRequestSecretPlace _secretPlace;

    internal readonly IStringLocalizer S;

    public AIToolInstanceParametersDisplayDriver(
        IOptions<AIOptions> aiOptions,
        IEnumerable<IAIToolParameterContextResolver> contextResolvers,
        IDataProtectionProvider dataProtectionProvider,
        HttpApiRequestSecretPlace secretPlace,
        IStringLocalizer<AIToolInstanceParametersDisplayDriver> stringLocalizer)
    {
        _aiOptions = aiOptions.Value;
        _contextResolvers = contextResolvers;
        _dataProtectionProvider = dataProtectionProvider;
        _secretPlace = secretPlace;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(AIToolInstance instance, BuildEditorContext context)
    {
        var capabilities = GetCapabilities(instance);

        if (capabilities is not { Supported: true })
        {
            return null;
        }

        return Initialize<EditToolInstanceParametersViewModel>("AIToolInstanceParameters_Edit", model =>
        {
            model.Parameters = AIToolInstanceParameterViewModel.FromParameters(AIToolParameterBinder.GetParameters(instance));
            model.ParameterCapabilities = new Dictionary<string, AIToolInstanceParameterCapabilities>(StringComparer.OrdinalIgnoreCase)
            {
                [instance.Source] = capabilities,
            };
            model.ContextKeys = [.. _contextResolvers.SelectMany(resolver => resolver.SupportedKeys)];
        }).Location(l => l.Zone("Content", "10").Card(_parametersSource, "40"));
    }

    public override async Task<IDisplayResult> UpdateAsync(AIToolInstance instance, UpdateEditorContext context)
    {
        var capabilities = GetCapabilities(instance);

        if (capabilities is not { Supported: true })
        {
            return null;
        }

        var model = new EditToolInstanceParametersViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        // A fixed secret parameter, such as a key sent in a header, was given for the place the instance sends to. When the
        // post moves it, a blank secret box keeps nothing and the value must be entered again, on the same answer the
        // settings driver uses, whichever of the two drivers runs first.
        var stored = await _secretPlace.IsSamePlaceAsync(instance, context.Updater, Prefix)
            ? AIToolParameterBinder.GetParameters(instance)
            : [];

        var parameters = AIToolInstanceParameterViewModel.ToParameters(
            model.Parameters,
            stored,
            value => _dataProtectionProvider.ProtectSetting(HttpApiRequestToolConstants.DataProtectionPurpose, value));

        foreach (var (index, error) in AIToolParameterValidator.Validate(parameters, capabilities))
        {
            var key = index >= 0
                ? $"{nameof(model.Parameters)}[{index}].{nameof(AIToolInstanceParameterViewModel.Name)}"
                : nameof(model.Parameters);

            context.Updater.ModelState.AddModelError(Prefix, key, error);
        }

        if (context.Updater.ModelState.IsValid)
        {
            instance.Put(new AIToolInstanceParametersMetadata { Parameters = parameters });
        }

        return Edit(instance, context);
    }

    private AIToolInstanceParameterCapabilities GetCapabilities(AIToolInstance instance)
    {
        if (!string.IsNullOrEmpty(instance.Source) &&
            _aiOptions.ToolInstanceSources.TryGetValue(instance.Source, out var entry))
        {
            return entry.Parameters;
        }

        return null;
    }
}
