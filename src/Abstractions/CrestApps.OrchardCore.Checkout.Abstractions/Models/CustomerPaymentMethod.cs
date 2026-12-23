using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Checkout.Models;

/// <summary>
/// A payment method a party kept with a provider, so it can be charged again later without anyone present. It belongs to
/// a party of any kind (<see cref="Owner"/>): a user who kept it at checkout, or an account whose billing admins added it.
/// It is recorded when a checkout that keeps the method (<see cref="CheckoutSession.SavePaymentMethod"/>) completes or a
/// provider sets one up (<see cref="ICheckoutPaymentMethodSetupProvider"/>), and is read and charged through
/// <see cref="ISavedPaymentMethodStore"/>.
/// </summary>
public sealed class CustomerPaymentMethod
{
    /// <summary>
    /// Gets or sets the YesSql document identifier.
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the kept payment method.
    /// </summary>
    public string ItemId { get; set; }

    /// <summary>
    /// Gets or sets the kind of party the payment method belongs to, one of the party kinds such as <c>User</c> or
    /// <c>Account</c>. A payment method kept before owners had a kind belongs to a user.
    /// </summary>
    public string OwnerKind { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the party named by <see cref="OwnerKind"/>, such as a user id or an account id.
    /// </summary>
    public string OwnerId { get; set; }

    /// <summary>
    /// Gets or sets the party the payment method belongs to. It is computed from <see cref="OwnerKind"/> and
    /// <see cref="OwnerId"/>, so it is not stored.
    /// </summary>
    [JsonIgnore]
    public PartyRef Owner
    {
        get => string.IsNullOrEmpty(OwnerId)
            ? default
            : new PartyRef(string.IsNullOrEmpty(OwnerKind) ? PartyKinds.User : OwnerKind, OwnerId);
        set
        {
            OwnerKind = value.IsEmpty ? null : value.Kind;
            OwnerId = value.IsEmpty ? null : value.Id;
        }
    }

    /// <summary>
    /// Gets or sets the payment method as the provider kept it: its references and how it is described to a person.
    /// </summary>
    public SavedPaymentMethod PaymentMethod { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether this is the owner's default payment method, the one charged when no
    /// other is named. A provider with a test and a live mode has a default in each, so one kept with test keys never takes
    /// the place of the live one: <see cref="Services.ISavedPaymentMethodStore.GetDefaultAsync(PartyRef, CancellationToken)"/> says which one is
    /// charged now.
    /// </summary>
    public bool IsDefault { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether someone picked this payment method as the default. One that became the
    /// default because it was the first gives way when it turns out it may have been kept in the provider's other mode; one
    /// that was picked stays.
    /// </summary>
    public bool IsDefaultPicked { get; set; }

    /// <summary>
    /// Gets or sets the checkout session that kept the payment method, when one did.
    /// </summary>
    public string SourceSessionId { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the user who added the payment method, or <see langword="null"/> when nobody signed in
    /// did, or when it was kept before this was recorded. It is a record only: the payment method belongs to
    /// <see cref="Owner"/>, also after this user left it.
    /// </summary>
    public string AddedById { get; set; }

    /// <summary>
    /// Gets or sets when the payment method was first kept, by <see cref="AddedById"/> when it is known.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when the payment method was last kept again or changed.
    /// </summary>
    public DateTime UpdatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when the payment method got its current <see cref="ItemId"/>, or <see langword="null"/> when it still has
    /// its first one.
    /// </summary>
    public DateTime? RenewedUtc { get; set; }

    /// <summary>
    /// Gets or sets when the payment method was last charged successfully without the owner present.
    /// </summary>
    public DateTime? LastChargedUtc { get; set; }
}
