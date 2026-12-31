namespace CrestApps.OrchardCore.Checkout.Handlers;

/// <summary>
/// Handles the lifecycle of a checkout flow. Features implement this to contribute steps, build the
/// invoice, guard step transitions, and react to completion or failure.
/// </summary>
public interface ICheckoutHandler
{
    /// <summary>
    /// Triggered before a new session is activated. Add steps and billing items here.
    /// </summary>
    /// <param name="context">The activating context.</param>
    Task ActivatingAsync(CheckoutFlowActivatingContext context);

    /// <summary>
    /// Triggered after a new session is activated. The invoice is built here.
    /// </summary>
    /// <param name="context">The activated context.</param>
    Task ActivatedAsync(CheckoutFlowActivatedContext context);

    /// <summary>
    /// Triggered before a session is initialized for display.
    /// </summary>
    /// <param name="context">The initializing context.</param>
    Task InitializingAsync(CheckoutFlowInitializingContext context);

    /// <summary>
    /// Triggered after a session is initialized for display.
    /// </summary>
    /// <param name="context">The initialized context.</param>
    Task InitializedAsync(CheckoutFlowInitializedContext context);

    /// <summary>
    /// Triggered before a session is loaded for the current step.
    /// </summary>
    /// <param name="context">The loading context.</param>
    Task LoadingAsync(CheckoutFlowLoadingContext context);

    /// <summary>
    /// Triggered after a session is loaded for the current step.
    /// </summary>
    /// <param name="context">The loaded context.</param>
    Task LoadedAsync(CheckoutFlowLoadedContext context);

    /// <summary>
    /// Triggered before a session is completed, after everything has been validated.
    /// </summary>
    /// <param name="context">The completing context.</param>
    Task CompletingAsync(CheckoutFlowCompletingContext context);

    /// <summary>
    /// Triggered after a session has completed and everything has been validated.
    /// </summary>
    /// <param name="context">The completed context.</param>
    Task CompletedAsync(CheckoutFlowCompletedContext context);

    /// <summary>
    /// Triggered when a session fails. When a handler fails, or what the handlers did can't be saved, every handler is
    /// triggered again for the same session each time the checkout page or the checkout API tries to complete it and answers
    /// that it failed, until all of them succeed and that is saved. So what it does has to be repeatable. Don't count on
    /// another run either: nothing triggers them again in the background, nor when a register, an agent or a provider's notice
    /// sees the payment fail.
    /// </summary>
    /// <param name="context">The failed context.</param>
    Task FailedAsync(CheckoutFlowFailedContext context);

    /// <summary>
    /// Triggered while a session is being canceled, inside its lock and before a payment provider gives anything back. What a
    /// handler writes here is saved together with the cancellation, and a handler that throws keeps the session from being
    /// canceled. Use it for what must never be missed, such as money already taken for it: nothing looks at a canceled session
    /// again.
    /// </summary>
    /// <param name="context">The canceling context.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <remarks>By default it does nothing, so a handler written before it existed still works.</remarks>
    Task CancelingAsync(CheckoutFlowCancelingContext context, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Triggered after a session is canceled before it completed, so what it held, such as an order or reserved
    /// stock, can be let go.
    /// </summary>
    /// <param name="context">The canceled context.</param>
    Task CanceledAsync(CheckoutFlowCanceledContext context);

    /// <summary>
    /// Triggered after a session nobody finished is expired, so what it held can be let go.
    /// </summary>
    /// <param name="context">The expired context.</param>
    Task ExpiredAsync(CheckoutFlowExpiredContext context);
}
