using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.Marketplace;
using CrestApps.OrchardCore.Marketplace.Models;
using CrestApps.OrchardCore.Marketplace.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.PlaywrightTests.Marketplace;

/// <summary>
/// What the marketplace journeys need: a payout provider with no account anywhere, and a vendor with a history of payouts.
/// </summary>
internal static class JourneyMarketplace
{
    private const string PayoutProviderName = "JourneyPayouts";

    /// <summary>
    /// Adds the payout provider.
    /// </summary>
    /// <param name="services">The services of a tenant.</param>
    public static IServiceCollection AddJourneyVendorPayouts(this IServiceCollection services)
        => services.AddScoped<IVendorPayoutProvider, JourneyPayoutProvider>();

    /// <summary>
    /// Enables the marketplace, and the disbursements its payouts are sent as.
    /// </summary>
    /// <param name="host">The host.</param>
    public static Task SetUpAsync(OrchardTestHost host)
        => host.EnableFeaturesAsync(ShellSettings.DefaultShellName, MarketplaceConstants.Feature, DisbursementsConstants.Features.Disbursements);

    /// <summary>
    /// Creates a vendor whose oldest payout waits for staff to check it, with payouts made since.
    /// </summary>
    /// <param name="host">The host.</param>
    /// <param name="name">The vendor's name.</param>
    /// <param name="laterPayouts">How many payouts were made after the one to check.</param>
    /// <returns>The vendor's ID.</returns>
    public static Task<string> CreateVendorAsync(OrchardTestHost host, string name, int laterPayouts)
        => host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var earnings = services.GetRequiredService<IVendorEarningStore>();
            var payouts = services.GetRequiredService<IVendorPayoutStore>();
            var now = services.GetRequiredService<IClock>().UtcNow;
            var vendor = new Vendor { ItemId = NewId(), Name = name, Email = "pottery@example.com", PayoutsEnabled = true, StripeAccountId = "acct_test", CreatedUtc = now.AddDays(-200), ModifiedUtc = now.AddDays(-200) };

            await services.GetRequiredService<IVendorStore>().CreateAsync(vendor);

            for (var number = 0; number <= laterPayouts; number++)
            {
                var toCheck = number == 0;
                var createdUtc = now.AddDays(-150).AddDays(number);
                var orderNumber = $"1{number:000}";
                var gross = 20m + number;
                var earning = new VendorEarning
                {
                    ItemId = NewId(),
                    VendorId = vendor.ItemId,
                    OrderId = NewId(),
                    OrderNumber = orderNumber,
                    Title = "Stoneware mug",
                    Currency = "USD",
                    Gross = gross,
                    CommissionPercent = 10m,
                    Commission = gross / 10m,
                    Net = gross - (gross / 10m),
                    Status = toCheck ? VendorEarningStatus.Available : VendorEarningStatus.PaidOut,
                    HoldUntilUtc = createdUtc,
                    CreatedUtc = createdUtc,
                };
                var payout = new VendorPayout
                {
                    ItemId = NewId(),
                    VendorId = vendor.ItemId,
                    OrderId = earning.OrderId,
                    OrderNumber = orderNumber,
                    Amount = earning.Net,
                    Currency = "USD",
                    EarningIds = [earning.ItemId],
                    Provider = PayoutProviderName,
                    IdempotencyKey = "journey-" + earning.ItemId,
                    Status = toCheck ? VendorPayoutStatus.Pending : number % 40 == 0 ? VendorPayoutStatus.Failed : VendorPayoutStatus.Paid,
                    Failure = !toCheck && number % 40 == 0 ? "The payout account was closed." : null,
                    TransferId = toCheck || number % 40 == 0 ? null : $"tr_{number:000}",
                    UnconfirmedSinceUtc = toCheck ? createdUtc : null,
                    CreatedUtc = createdUtc,
                };

                earning.PayoutId = payout.ItemId;

                await earnings.CreateAsync(earning);
                await payouts.CreateAsync(payout);

                if (toCheck)
                {
                    await CreateSentDisbursementAsync(services, vendor, payout);
                }
            }

            return vendor.ItemId;
        });

    // The disbursement the payout to check was sent as: whether its transfer was made isn't known.
    private static async Task CreateSentDisbursementAsync(IServiceProvider services, Vendor vendor, VendorPayout payout)
    {
        var disbursements = services.GetRequiredService<IDisbursementManager>();
        var disbursement = await disbursements.NewAsync();

        disbursement.Payee = new PartyRef(MarketplaceConstants.VendorPartyKind, vendor.ItemId);
        disbursement.PayeeName = vendor.Name;
        disbursement.Amount = payout.Amount;
        disbursement.Currency = payout.Currency;
        disbursement.Method = PayoutProviderName;
        disbursement.Provider = PayoutProviderName;
        disbursement.SourceKind = MarketplaceConstants.PayoutSourceKind;
        disbursement.SourceId = payout.OrderId;
        disbursement.AccessScope = vendor.ItemId;
        disbursement.IdempotencyKey = payout.IdempotencyKey;
        disbursement.Status = DisbursementStatus.Submitted;
        disbursement.CreatedUtc = payout.CreatedUtc;

        await disbursements.CreateAsync(disbursement);
    }

    private static string NewId()
        => Guid.NewGuid().ToString("N")[..26];

    /// <summary>
    /// Has no transfer for any payout, and sends none.
    /// </summary>
    private sealed class JourneyPayoutProvider : IVendorPayoutProvider
    {
        public string Name => PayoutProviderName;

        public LocalizedString DisplayName => new(PayoutProviderName, "Test payouts");

        public string Method => PayoutProviderName;

        public Task<DisbursementSubmitResult> SubmitAsync(DisbursementBatch batch, IReadOnlyList<Disbursement> disbursements, CancellationToken cancellationToken = default)
            => Task.FromResult(new DisbursementSubmitResult { Errors = ["The test provider sends nothing."] });

        public Task<VendorPayoutResult> FindTransferAsync(Disbursement disbursement, CancellationToken cancellationToken = default)
            => Task.FromResult<VendorPayoutResult>(null);
    }
}
