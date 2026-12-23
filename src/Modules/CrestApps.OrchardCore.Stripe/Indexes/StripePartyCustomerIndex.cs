using CrestApps.OrchardCore.Stripe.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Stripe.Indexes;

/// <summary>
/// Indexes <see cref="StripePartyCustomer"/> by its party and mode.
/// </summary>
public sealed class StripePartyCustomerIndex : MapIndex
{
    /// <summary>
    /// Gets or sets the kind of party.
    /// </summary>
    public string OwnerKind { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the party.
    /// </summary>
    public string OwnerId { get; set; }

    /// <summary>
    /// Gets or sets whether the customer is in Stripe's live mode.
    /// </summary>
    public bool IsLive { get; set; }
}

/// <summary>
/// Maps <see cref="StripePartyCustomer"/> records to <see cref="StripePartyCustomerIndex"/>.
/// </summary>
public sealed class StripePartyCustomerIndexProvider : IndexProvider<StripePartyCustomer>
{
    /// <inheritdoc/>
    public override void Describe(DescribeContext<StripePartyCustomer> context)
        => context.For<StripePartyCustomerIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(customer => new StripePartyCustomerIndex
            {
                OwnerKind = customer.OwnerKind,
                OwnerId = customer.OwnerId,
                IsLive = customer.IsLive,
            });
}
