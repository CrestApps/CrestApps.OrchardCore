namespace CrestApps.OrchardCore.Verification.Inventory;

/// <summary>
/// What happened to a module between two sides.
/// </summary>
internal enum ModuleState
{
    /// <summary>
    /// Only the newer side has it.
    /// </summary>
    New,

    /// <summary>
    /// Both sides have it, and a file of it or of its libraries differs.
    /// </summary>
    Changed,

    /// <summary>
    /// Both sides have it, file for file the same.
    /// </summary>
    Same,

    /// <summary>
    /// Only the older side has it.
    /// </summary>
    Gone,
}
