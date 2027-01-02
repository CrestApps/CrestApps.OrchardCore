namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.ViewModels;

/// <summary>
/// The settings of the email channel's workflow tasks; each task uses the ones it has.
/// </summary>
public class EmailTaskViewModel
{
    /// <summary>
    /// Gets or sets the quarantined email, by id (Liquid).
    /// </summary>
    public string QuarantineItemId { get; set; }
}
