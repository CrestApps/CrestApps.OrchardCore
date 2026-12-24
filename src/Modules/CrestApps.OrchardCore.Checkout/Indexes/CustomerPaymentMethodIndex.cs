using CrestApps.OrchardCore.Checkout.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Checkout.Indexes;

/// <summary>
/// The queryable projection of a <see cref="CustomerPaymentMethod"/>.
/// </summary>
public sealed class CustomerPaymentMethodIndex : MapIndex
{
    public string ItemId { get; set; }

    /// <summary>
    /// Gets or sets the kind of party the payment method belongs to. It is <see langword="null"/> on a row kept before
    /// owners had a kind, until the document is saved again; such a row belongs to a user.
    /// </summary>
    public string OwnerKind { get; set; }

    public string OwnerId { get; set; }

    public string ProviderKey { get; set; }

    public string PaymentMethodReference { get; set; }

    public bool IsDefault { get; set; }

    public DateTime CreatedUtc { get; set; }
}

/// <summary>
/// Maps <see cref="CustomerPaymentMethod"/> documents to <see cref="CustomerPaymentMethodIndex"/> rows.
/// </summary>
public sealed class CustomerPaymentMethodIndexProvider : IndexProvider<CustomerPaymentMethod>
{
    public override void Describe(DescribeContext<CustomerPaymentMethod> context)
    {
        context.For<CustomerPaymentMethodIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(method => new CustomerPaymentMethodIndex
            {
                ItemId = method.ItemId,
                OwnerKind = method.OwnerKind,
                OwnerId = method.OwnerId,
                ProviderKey = method.PaymentMethod?.ProviderKey,
                PaymentMethodReference = method.PaymentMethod?.PaymentMethodReference,
                IsDefault = method.IsDefault,
                CreatedUtc = method.CreatedUtc,
            });
    }
}
