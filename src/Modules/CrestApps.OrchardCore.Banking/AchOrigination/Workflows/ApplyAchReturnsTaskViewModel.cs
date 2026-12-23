namespace CrestApps.OrchardCore.Banking.AchOrigination.Workflows;

/// <summary>
/// The fields of the Apply ACH Returns task.
/// </summary>
public class ApplyAchReturnsTaskViewModel
{
    /// <summary>
    /// Gets or sets the Liquid template that gives the text of the bank's file.
    /// </summary>
    public string FileText { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether notices of change correct the bank accounts.
    /// </summary>
    public bool ApplyNotices { get; set; }
}
