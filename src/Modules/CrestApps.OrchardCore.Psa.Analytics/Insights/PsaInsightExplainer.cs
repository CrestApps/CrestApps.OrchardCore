using CrestApps.OrchardCore.AI.Suggestions.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Psa.Analytics.Insights;

/// <summary>
/// Whether a card offers an AI explanation: AI Suggestions is on and a model is set up. Asked once per request. Without
/// either, the cards show their reasons as they are.
/// </summary>
internal sealed class PsaInsightExplainer
{
    private readonly IServiceProvider _serviceProvider;
    private bool? _available;

    public PsaInsightExplainer(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    /// <summary>
    /// Whether a person may ask for an explanation of a card.
    /// </summary>
    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default)
        => _available ??= _serviceProvider.GetServices<IAISuggestionKind>().Any(kind => kind.Name == PsaInsightExplanationKind.KindName)
            && _serviceProvider.GetService<IAISuggestionService>() is { } suggestions
            && await suggestions.IsAvailableAsync(cancellationToken);
}
