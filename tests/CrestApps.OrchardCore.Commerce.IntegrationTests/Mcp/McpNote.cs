namespace CrestApps.OrchardCore.Commerce.IntegrationTests.Mcp;

/// <summary>
/// The record the test tool stores in the tenant's database.
/// </summary>
public sealed class McpNote
{
    /// <summary>
    /// Gets or sets the text, which names the test that saved it.
    /// </summary>
    public string Text { get; set; }

    /// <summary>
    /// Gets or sets the name of the caller the tool saw when it saved the note.
    /// </summary>
    public string SavedBy { get; set; }
}
