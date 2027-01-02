namespace CrestApps.OrchardCore.Integrations.Rmm.Workflows;

/// <summary>
/// The settings of the RMM tasks; each task uses the ones it has.
/// </summary>
public class RmmTaskViewModel
{
    /// <summary>Gets or sets the connection, by id or name.</summary>
    public string Connection { get; set; }

    /// <summary>Gets or sets the organization's id in the tool.</summary>
    public string Organization { get; set; }

    /// <summary>Gets or sets the account's id.</summary>
    public string Account { get; set; }

    /// <summary>Gets or sets the desk's id.</summary>
    public string Desk { get; set; }
}
