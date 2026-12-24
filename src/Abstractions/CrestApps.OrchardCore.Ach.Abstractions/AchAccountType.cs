namespace CrestApps.OrchardCore.Ach;

/// <summary>
/// The kind of deposit account an entry goes to, which picks its transaction code.
/// </summary>
public enum AchAccountType
{
    /// <summary>
    /// A checking (demand deposit) account.
    /// </summary>
    Checking,

    /// <summary>
    /// A savings account.
    /// </summary>
    Savings,
}
