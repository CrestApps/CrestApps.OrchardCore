using CrestApps.OrchardCore.AI.Suggestions;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Expenses.AI.Suggestions;

/// <summary>
/// Receipt extraction in AI Suggestions.
/// </summary>
[Feature(ExpensesConstants.Features.Expenses)]
[RequireFeatures(AISuggestionsConstants.Feature.Area)]
public sealed class AISuggestionsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddAISuggestionKind<ReceiptExtractionKind>();
}
