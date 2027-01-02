namespace CrestApps.OrchardCore.AI.Chat.Models;

/// <summary>
/// What one AI agent used and cost in a currency, on the AI usage report.
/// </summary>
internal sealed class AIAgentCostRow
{
    /// <summary>
    /// Gets the identifier of the AI profile, or <see langword="null"/> for the requests no AI profile made.
    /// </summary>
    public string ProfileId { get; init; }

    /// <summary>
    /// Gets the name the profile had when it ran, or <see langword="null"/> when the records do not say.
    /// </summary>
    public string RecordedName { get; init; }

    /// <summary>
    /// Gets the requests sent to an AI provider.
    /// </summary>
    public int RequestCount { get; init; }

    /// <summary>
    /// Gets the chat sessions and chat interactions the requests belong to.
    /// </summary>
    public int ConversationCount { get; init; }

    /// <summary>
    /// Gets the tokens in and out.
    /// </summary>
    public long TotalTokens { get; init; }

    /// <summary>
    /// Gets the currency of <see cref="EstimatedCost"/>, or <see langword="null"/> without a cost.
    /// </summary>
    public string Currency { get; init; }

    /// <summary>
    /// Gets the estimated cost, or <see langword="null"/> when no request went to a deployment with prices.
    /// </summary>
    public decimal? EstimatedCost { get; init; }

    /// <summary>
    /// Gets a value indicating whether some of the requests went to deployments without prices, so
    /// <see cref="EstimatedCost"/> is a minimum.
    /// </summary>
    public bool HasUnpricedRequests { get; init; }

    /// <summary>
    /// Gets or sets the share of everything that cost something in <see cref="Currency"/>, between 0 and 1, or
    /// <see langword="null"/> without a cost.
    /// </summary>
    public double? CostShare { get; set; }
}
