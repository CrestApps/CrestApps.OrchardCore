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

    internal static async Task<ApiStripeReader> PairAsync(StripeClient stripeClient, ApiRegisterReaderRequest request, CancellationToken token)
    {
        var locationId = request.StripeLocationId;

        // A reader belongs to a location in Stripe; one is made from the store's address when none is named.
        if (string.IsNullOrEmpty(locationId))
        {
            var location = await new LocationService(stripeClient).CreateAsync(new LocationCreateOptions
            {
                DisplayName = string.IsNullOrWhiteSpace(request.Label) ? request.Address.AddressLine1 : request.Label.Trim(),
                Address = new AddressOptions
                {
                    Line1 = request.Address.AddressLine1,
                    Line2 = request.Address.AddressLine2,
                    City = request.Address.City,
                    State = request.Address.Region,
                    PostalCode = request.Address.PostalCode,
                    Country = request.Address.Country,
                },
            }, cancellationToken: token);

            locationId = location.Id;
        }

        var reader = await new ReaderService(stripeClient).CreateAsync(new ReaderCreateOptions
        {
            RegistrationCode = request.RegistrationCode.Trim(),
            Label = string.IsNullOrWhiteSpace(request.Label) ? null : request.Label.Trim(),
            Location = locationId,
        }, cancellationToken: token);

        return StripeTerminalApiEndpoints.ToApi(reader);
    }
}
