using Stripe;
using Stripe.Terminal;

namespace CrestApps.OrchardCore.Stripe.Api;

internal static class StripeTerminalReaders
{
    internal static async Task<IReadOnlyList<ApiStripeReader>> ListAsync(StripeClient stripeClient, CancellationToken token)
    {
        var readers = await new ReaderService(stripeClient).ListAsync(new ReaderListOptions { Limit = 100 }, cancellationToken: token);

        return readers.Data.Select(StripeTerminalApiEndpoints.ToApi).ToList();
    }
}
