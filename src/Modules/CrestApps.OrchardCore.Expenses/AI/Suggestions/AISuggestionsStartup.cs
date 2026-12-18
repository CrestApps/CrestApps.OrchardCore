using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Suggestions;
using CrestApps.OrchardCore.AI.Suggestions.Core.Services;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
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

/// <summary>
/// Receipt extraction as an AI tool, for the user who chats.
/// </summary>
[Feature(ExpensesConstants.Features.Expenses)]
[RequireFeatures(AISuggestionsConstants.Feature.Area, AIFeatureIds.Agent)]
public sealed class AISuggestionToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AISuggestionToolsStartup"/> class.
    /// </summary>
    public AISuggestionToolsStartup(IStringLocalizer<AISuggestionToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        // The tool joins the AI Suggestions Agent only while this module is on.
        services.AddAISuggestionsAgentTools(AISuggestionTool<ReceiptExtractionKind>.ToolName(ReceiptExtractionKind.KindName));
        services.AddCoreAITool<AISuggestionTool<ReceiptExtractionKind>>(AISuggestionTool<ReceiptExtractionKind>.ToolName(ReceiptExtractionKind.KindName))
            .WithTitle(S["Read a receipt"])
            .WithDescription(S["Reads an expense's merchant, date, total and tax from a receipt's text; nothing is saved until the user confirms."])
            .WithCategory(S["Expenses"])
            .AsWrite().RequirePolicy<AISuggestionToolPolicy<ReceiptExtractionKind>>().Selectable();
    }
}
