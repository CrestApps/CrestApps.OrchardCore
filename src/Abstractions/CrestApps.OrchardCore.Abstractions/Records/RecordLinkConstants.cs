namespace CrestApps.OrchardCore.Records;

/// <summary>
/// The names record links are stored and exported under.
/// </summary>
public static class RecordLinkConstants
{
    /// <summary>
    /// The YesSql collection of record links.
    /// </summary>
    public const string CollectionName = "RecordLinks";

    /// <summary>
    /// The recipe and deployment step of record links.
    /// </summary>
    public const string RecipeStepName = "RecordLinks";

    /// <summary>
    /// The longest record kind or link kind kept in the index.
    /// </summary>
    public const int KindLength = 64;

    /// <summary>
    /// The longest record id kept in the index.
    /// </summary>
    public const int IdLength = 150;
}
