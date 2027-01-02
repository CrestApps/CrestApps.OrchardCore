namespace CrestApps.OrchardCore.Consent.Grants;

/// <summary>
/// Which consents to list.
/// </summary>
public sealed class ConsentGrantQuery
{
    /// <summary>
    /// Gets or sets the address, in the form the channel stores it or as a person wrote it; empty for every address.
    /// </summary>
    public string Address { get; set; }

    /// <summary>
    /// Gets or sets the channel; empty for every channel.
    /// </summary>
    public string Channel { get; set; }

    /// <summary>
    /// Gets or sets the state; <see langword="null"/> for every state.
    /// </summary>
    public ConsentGrantState? State { get; set; }

    /// <summary>
    /// Gets or sets how many to leave out first.
    /// </summary>
    public int Skip { get; set; }

    /// <summary>
    /// Gets or sets how many to return.
    /// </summary>
    public int Take { get; set; } = 50;
}
