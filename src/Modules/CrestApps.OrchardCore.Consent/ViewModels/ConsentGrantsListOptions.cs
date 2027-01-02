using CrestApps.OrchardCore.Consent.Grants;

namespace CrestApps.OrchardCore.Consent.ViewModels;

/// <summary>
/// The search and the filters of the consents.
/// </summary>
public class ConsentGrantsListOptions
{
    /// <summary>
    /// Gets or sets the address to look for.
    /// </summary>
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets the channel.
    /// </summary>
    public string Channel { get; set; }

    /// <summary>
    /// Gets or sets the state.
    /// </summary>
    public ConsentGrantState? State { get; set; }
}
