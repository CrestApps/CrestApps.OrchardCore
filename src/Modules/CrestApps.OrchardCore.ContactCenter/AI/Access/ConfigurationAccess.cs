namespace CrestApps.OrchardCore.ContactCenter.AI.Access;

/// <summary>
/// The settings a caller of the configuration tool may read, besides the names of the queues and campaigns they oversee.
/// <see cref="ListConfigurationPolicy"/> hands it to the tool.
/// </summary>
/// <param name="DialerProfiles">Whether the caller may read the dialer profiles.</param>
/// <param name="QueueSettings">Whether the caller may read the settings of the queues they oversee.</param>
internal sealed record ConfigurationAccess(bool DialerProfiles, bool QueueSettings)
{
    /// <summary>
    /// Gets the access of a caller nobody checked: none.
    /// </summary>
    public static ConfigurationAccess None { get; } = new(false, false);
}
