using CrestApps.OrchardCore.Subscriptions.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Subscriptions.ViewModels;

/// <summary>
/// One agreement on the administration screen, with its owner named.
/// </summary>
public class SubscriptionAgreementViewModel
{
    /// <summary>
    /// Gets or sets the agreement.
    /// </summary>
    public Subscription Subscription { get; set; }

    /// <summary>
    /// Gets or sets the name of the user who owns it, or <see langword="null"/> when they can't be found.
    /// </summary>
    public string OwnerName { get; set; }

    /// <summary>
    /// Gets or sets whether the agreement can be resumed now, by the rule the lifecycle service applies.
    /// </summary>
    public bool CanResume { get; set; }

    /// <summary>
    /// Gets or sets the sections other features add to the page.
    /// </summary>
    [BindNever]
    public IShape Additions { get; set; }
}
