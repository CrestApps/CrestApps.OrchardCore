namespace CrestApps.OrchardCore.Emails;

/// <summary>
/// The constants of the templated e-mail outbox.
/// </summary>
public static class TemplatedEmailOutboxConstants
{
    /// <summary>
    /// The feature that owns the outbox: its store, migration, retry task and retention. A feature that sends through
    /// <see cref="ITemplatedEmailOutbox"/> depends on it rather than registering the outbox itself, so the outbox's
    /// migration always belongs to this one feature, whatever else a tenant or the host has on.
    /// </summary>
    public const string Feature = "CrestApps.OrchardCore.EmailOutbox";
}
