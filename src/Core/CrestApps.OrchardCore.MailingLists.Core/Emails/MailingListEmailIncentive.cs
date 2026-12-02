namespace CrestApps.OrchardCore.MailingLists.Core.Emails;

/// <summary>
/// The welcome offer an e-mail carries, as the site's template reads it: <c>{{ Incentive.Code }}</c>,
/// <c>{{ Incentive.Url }}</c> (the link that redeems the offer), <c>{{ Incentive.Description }}</c> and
/// <c>{{ Incentive.Expires }}</c> (in the site's time zone).
/// </summary>
public sealed class MailingListEmailIncentive
{
    /// <summary>
    /// Gets or sets the code.
    /// </summary>
    public string Code { get; set; }

    /// <summary>
    /// Gets or sets the link that redeems the offer.
    /// </summary>
    public string Url { get; set; }

    /// <summary>
    /// Gets or sets the offer in words.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets when the offer ends, written in the site's time zone; empty when it has no end.
    /// </summary>
    public string Expires { get; set; }
}
