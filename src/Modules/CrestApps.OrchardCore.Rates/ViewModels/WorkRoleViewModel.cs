namespace CrestApps.OrchardCore.Rates.ViewModels;

/// <summary>
/// The editor of a work role.
/// </summary>
public class WorkRoleViewModel
{
    /// <summary>
    /// Gets or sets the code.
    /// </summary>
    public string Code { get; set; }

    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the description.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets whether the role can be chosen.
    /// </summary>
    public bool Active { get; set; }
}
