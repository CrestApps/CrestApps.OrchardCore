using System.Text.Json.Serialization;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Models;

/// <summary>
/// How the invoices of an agreement are collected. It is written by name, and read by name or number.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<AgreementCollectionMode>))]
public enum AgreementCollectionMode
{
    /// <summary>
    /// The invoice is issued and the account pays it by hand. Nothing is ever charged automatically.
    /// </summary>
    Manual,

    /// <summary>
    /// The invoice is issued and charged to the account's default payment method when it is due.
    /// </summary>
    AutoPay,
}
