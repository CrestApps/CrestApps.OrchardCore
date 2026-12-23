using System.Text.Encodings.Web;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Core.Liquid;
using Fluid;
using Fluid.Values;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// Renders what the author of an AI profile wrote with <see cref="RestrictedLiquid"/>: the standard filters, no
/// functions, and the given records as plain values.
/// </summary>
public sealed class AIProfileTextRenderer : IAIProfileTextRenderer
{
    private readonly ILocalClock _localClock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfileTextRenderer"/> class.
    /// </summary>
    /// <param name="localClock">The local clock, for the time zone dates are written in.</param>
    /// <param name="logger">The logger.</param>
    public AIProfileTextRenderer(
        ILocalClock localClock,
        ILogger<AIProfileTextRenderer> logger)
    {
        _localClock = localClock;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<string> RenderAsync(string text, IReadOnlyDictionary<string, object> models)
    {
        if (!RestrictedLiquid.HasLiquid(text))
        {
            return text;
        }

        if (!RestrictedLiquid.TryValidate(text, out var error))
        {
            _logger.LogWarning("A text of an AI profile can't be rendered as Liquid: {Error}", error);

            return null;
        }

        try
        {
            var values = new Dictionary<string, FluidValue>(StringComparer.OrdinalIgnoreCase);

            foreach (var (name, model) in models ?? new Dictionary<string, object>())
            {
                values[name] = ToValue(model);
            }

            return await RestrictedLiquid.RenderAsync(text, values, NullEncoder.Default, await RestrictedLiquidContexts.CreateAsync(_localClock));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogWarning(exception, "A text of an AI profile could not be rendered as Liquid.");

            return null;
        }
    }

    private static FluidValue ToValue(object model)
    {
        if (model is not ContentItem contentItem)
        {
            return LiquidModelValues.Create(model, RestrictedLiquid.Options);
        }

        // Orchard's templates read a content item's parts under Content, which its JSON leaves out.
        var json = LiquidModelValues.ToJson(contentItem);

        if (json is JsonObject item)
        {
            item[nameof(ContentItem.Content)] = item.DeepClone();
        }

        return FluidValue.Create(LiquidModelValues.ToPlain(json), RestrictedLiquid.Options);
    }
}
