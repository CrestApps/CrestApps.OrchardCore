using System.Collections.Concurrent;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Handlers;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.PlaywrightTests.Orders;

/// <summary>
/// Leaves a checkout a journey names between taking its payment and completing, as a server that stops at that moment does.
/// </summary>
internal sealed class InterruptedCheckouts : CheckoutHandlerBase
{
    private static readonly ConcurrentDictionary<string, bool> _sessions = new(StringComparer.Ordinal);

    /// <summary>
    /// Keeps the checkout from completing from now on.
    /// </summary>
    /// <param name="sessionId">The checkout session.</param>
    public static void Interrupt(string sessionId)
        => _sessions[sessionId] = true;

    /// <inheritdoc/>
    public override Task CompletingAsync(CheckoutFlowCompletingContext context)
        => _sessions.ContainsKey(context.Flow.Session.SessionId)
            ? throw new InvalidOperationException("The server stopped before the checkout completed.")
            : Task.CompletedTask;
}

/// <summary>
/// Adds what the order journeys need to the hosted site.
/// </summary>
internal static class InterruptedCheckoutsServiceCollectionExtensions
{
    /// <summary>
    /// Lets a journey leave a checkout paid and not completed (<see cref="InterruptedCheckouts.Interrupt"/>).
    /// </summary>
    /// <param name="services">The tenant's services.</param>
    /// <returns>The same services.</returns>
    public static IServiceCollection AddInterruptedCheckouts(this IServiceCollection services)
        => services.AddScoped<ICheckoutHandler, InterruptedCheckouts>();
}
