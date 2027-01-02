using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.ViewModels;
using Microsoft.AspNetCore.Mvc.Localization;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Notify;

namespace CrestApps.OrchardCore.Subscriptions.Services;

/// <summary>
/// The two pages a plan is changed on, the same for the subscriber and for staff: which plans there are, and what one costs
/// and changes. Both are shapes, <c>SubscriptionPlanPicker</c> and <c>SubscriptionPlanReview</c>, so a theme can replace them.
/// </summary>
public sealed class SubscriptionPlanPages
{
    private readonly ISubscriptionPlanChangeService _changes;
    private readonly SubscriptionDisplayText _displayText;
    private readonly IShapeFactory _shapeFactory;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="SubscriptionPlanPages"/> class.
    /// </summary>
    /// <param name="changes">Changes plans.</param>
    /// <param name="displayText">What a problem is called.</param>
    /// <param name="shapeFactory">Creates the pages.</param>
    /// <param name="notifier">Tells the person what happened.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    public SubscriptionPlanPages(
        ISubscriptionPlanChangeService changes,
        SubscriptionDisplayText displayText,
        IShapeFactory shapeFactory,
        INotifier notifier,
        IHtmlLocalizer<SubscriptionPlanPages> htmlLocalizer)
    {
        _changes = changes;
        _displayText = displayText;
        _shapeFactory = shapeFactory;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    /// <summary>
    /// Whether a subscriber has another plan to choose, or a change that waits.
    /// </summary>
    /// <param name="subscription">The subscription.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether the page with the plans is worth a link.</returns>
    public async Task<bool> HasChoiceAsync(Subscription subscription, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subscription);

        return subscription.PlanChange is not null || (await _changes.GetOffersAsync(subscription, cancellationToken)).CanChange;
    }

    /// <summary>
    /// Builds the page with the plans.
    /// </summary>
    /// <param name="subscription">The subscription.</param>
    /// <param name="isStaff">Whether staff look at it.</param>
    /// <param name="getReviewUrl">The address of the page about one plan.</param>
    /// <param name="keepUrl">The address that takes back a change that waits.</param>
    /// <param name="backUrl">The address of the page to go back to.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    public async Task<IShape> CreatePickerAsync(Subscription subscription, bool isStaff, Func<SubscriptionPlanOffer, string> getReviewUrl, string keepUrl, string backUrl, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subscription);

        var offers = await _changes.GetOffersAsync(subscription, cancellationToken);

        return await _shapeFactory.CreateAsync<SubscriptionPlanPickerViewModel>("SubscriptionPlanPicker", model =>
        {
            model.Subscription = subscription;
            model.Problem = offers.Problem;
            model.Choices = [.. offers.Offers.Select(offer => new SubscriptionPlanChoiceViewModel { Offer = offer, ReviewUrl = offer.IsCurrent ? null : getReviewUrl(offer) })];
            model.KeepUrl = keepUrl;
            model.BackUrl = backUrl;
            model.IsStaff = isStaff;
        });
    }

    /// <summary>
    /// Builds the page that says what a plan costs and changes, or tells why it can't be chosen.
    /// </summary>
    /// <param name="subscription">The subscription.</param>
    /// <param name="planId">The plan.</param>
    /// <param name="priceId">Its price.</param>
    /// <param name="isStaff">Whether staff look at it.</param>
    /// <param name="changeUrl">The address that makes the change.</param>
    /// <param name="backUrl">The address of the page with the plans.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page, or <see langword="null"/> when the person was told why there is none.</returns>
    public async Task<IShape> CreateReviewAsync(Subscription subscription, string planId, string priceId, bool isStaff, string changeUrl, string backUrl, CancellationToken cancellationToken = default)
    {
        var quote = await _changes.PreviewAsync(subscription, planId, priceId, cancellationToken);

        if (quote.Problem != SubscriptionPlanChangeProblem.None)
        {
            await WarnAsync(quote.Problem);

            return null;
        }

        return await _shapeFactory.CreateAsync<SubscriptionPlanReviewViewModel>("SubscriptionPlanReview", model =>
        {
            model.Subscription = subscription;
            model.Quote = quote;
            model.ChangeUrl = changeUrl;
            model.BackUrl = backUrl;
            model.IsStaff = isStaff;
        });
    }

    /// <summary>
    /// Changes the plan and tells the person what happened.
    /// </summary>
    /// <param name="subscriptionId">The subscription.</param>
    /// <param name="token">What the person agreed to.</param>
    /// <param name="userId">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether the plan is changed, or will be.</returns>
    public async Task<bool> ChangeAsync(string subscriptionId, string token, string userId, CancellationToken cancellationToken = default)
    {
        var result = await _changes.ChangeAsync(subscriptionId, token, userId, cancellationToken);

        if (!result.Succeeded)
        {
            await WarnAsync(result.Problem);

            return false;
        }

        await _notifier.SuccessAsync(result.Subscription.PlanChange is { } waiting
            ? H["The plan changes to '{0}' at the end of the paid period.", waiting.Title]
            : H["The plan is changed to '{0}'.", result.Subscription.Title]);

        return true;
    }

    /// <summary>
    /// Takes back a change that waits and tells the person what happened.
    /// </summary>
    /// <param name="subscriptionId">The subscription.</param>
    /// <param name="userId">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task KeepAsync(string subscriptionId, string userId, CancellationToken cancellationToken = default)
    {
        var result = await _changes.KeepCurrentPlanAsync(subscriptionId, userId, cancellationToken);

        if (!result.Succeeded)
        {
            await WarnAsync(result.Problem);
        }
        else
        {
            await _notifier.SuccessAsync(H["The plan is '{0}' and no change is waiting.", result.Subscription.Title]);
        }
    }

    private ValueTask WarnAsync(SubscriptionPlanChangeProblem problem)
        => _notifier.WarningAsync(H["{0}", _displayText.PlanChangeProblem(problem)]);
}
