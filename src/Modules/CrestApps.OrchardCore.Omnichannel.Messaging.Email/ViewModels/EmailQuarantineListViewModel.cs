using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.ViewModels;

/// <summary>
/// The list of quarantined emails.
/// </summary>
public class EmailQuarantineListViewModel
{
    /// <summary>
    /// Gets or sets the search.
    /// </summary>
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets how many emails match.
    /// </summary>
    public int TotalCount { get; set; }

    /// <summary>
    /// Gets or sets the rows, the filters and the pager the <c>admin-list</c> tag renders.
    /// </summary>
    [BindNever]
    public AdminListContext List { get; set; }
}

/// <summary>
/// The filters at the end of the quarantine list's toolbar.
/// </summary>
public class EmailQuarantineFiltersViewModel
{
    /// <summary>
    /// Gets or sets the id of the form the filters submit.
    /// </summary>
    public string FormId { get; set; }

    /// <summary>
    /// Gets or sets the statuses.
    /// </summary>
    public IList<SelectListItem> Statuses { get; set; } = [];

    /// <summary>
    /// Gets or sets the causes.
    /// </summary>
    public IList<SelectListItem> Causes { get; set; } = [];
}

/// <summary>
/// The OAuth sign-in of an email address, on its Email tab.
/// </summary>
public class EmailOAuthViewModel
{
    /// <summary>
    /// Gets or sets the address's identifier; empty on a new address, which is saved before it signs in.
    /// </summary>
    [BindNever]
    public string AddressId { get; set; }

    /// <summary>
    /// Gets or sets the provider; empty for passwords.
    /// </summary>
    public string Provider { get; set; }

    /// <summary>
    /// Gets or sets the Data Connection that holds the app registration.
    /// </summary>
    public string ConnectionId { get; set; }

    /// <summary>
    /// Gets or sets the Microsoft tenant.
    /// </summary>
    public string TenantId { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether IMAP signs in with OAuth.
    /// </summary>
    public bool UseForImap { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether SMTP signs in with OAuth.
    /// </summary>
    public bool UseForSmtp { get; set; }

    /// <summary>
    /// Gets or sets the mailbox that consented.
    /// </summary>
    [BindNever]
    public string Account { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether someone signed in.
    /// </summary>
    [BindNever]
    public bool IsConnected { get; set; }

    /// <summary>
    /// Gets or sets when the mailbox consented.
    /// </summary>
    [BindNever]
    public DateTime? ConnectedUtc { get; set; }

    /// <summary>
    /// Gets or sets when the sign-in stopped working.
    /// </summary>
    [BindNever]
    public DateTime? DisabledUtc { get; set; }

    /// <summary>
    /// Gets or sets why the sign-in stopped working.
    /// </summary>
    [BindNever]
    public string DisabledReason { get; set; }

    /// <summary>
    /// Gets or sets the providers to choose from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> Providers { get; set; } = [];

    /// <summary>
    /// Gets or sets the Data Connections to choose from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> Connections { get; set; } = [];
}

/// <summary>
/// The push sources (Microsoft Graph, Gmail) of an email address, on its Email tab.
/// </summary>
public class EmailPushSourceViewModel
{
    /// <summary>
    /// Gets or sets the Gmail Pub/Sub topic.
    /// </summary>
    public string GmailTopicName { get; set; }

    /// <summary>
    /// Gets or sets how the address receives mail, as saved.
    /// </summary>
    [BindNever]
    public Models.EmailInboundMode InboundMode { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the address is signed in with OAuth.
    /// </summary>
    [BindNever]
    public bool OAuthConnected { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the Microsoft Graph source is on.
    /// </summary>
    [BindNever]
    public bool HasGraph { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the Gmail source is on.
    /// </summary>
    [BindNever]
    public bool HasGmail { get; set; }

    /// <summary>
    /// Gets or sets the address Microsoft Graph posts its notifications to.
    /// </summary>
    [BindNever]
    public string GraphNotificationUrl { get; set; }

    /// <summary>
    /// Gets or sets the address the Gmail push subscription posts to, with the site's key.
    /// </summary>
    [BindNever]
    public string GmailPushUrl { get; set; }

    /// <summary>
    /// Gets or sets when the mailbox was last read.
    /// </summary>
    [BindNever]
    public DateTime? LastSucceededUtc { get; set; }

    /// <summary>
    /// Gets or sets why the last read failed.
    /// </summary>
    [BindNever]
    public string LastError { get; set; }

    /// <summary>
    /// Gets or sets when the push subscription ends; it is renewed before.
    /// </summary>
    [BindNever]
    public DateTime? SubscriptionExpiresUtc { get; set; }
}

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

/// <summary>
/// The editor of an address's inbound sender throttle, on its Email tab.
/// </summary>
public class EmailInboundThrottleViewModel
{
    /// <summary>
    /// Gets or sets how many emails one sender may send in the window; zero turns the throttle off.
    /// </summary>
    public int MaxMessages { get; set; }

    /// <summary>
    /// Gets or sets the window, in minutes.
    /// </summary>
    public int WindowMinutes { get; set; }
}
