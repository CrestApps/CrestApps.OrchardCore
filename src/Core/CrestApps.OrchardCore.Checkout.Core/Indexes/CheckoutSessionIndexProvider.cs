using System.Security.Cryptography;
using System.Text;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Core.Throttling;
using OrchardCore.Entities;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Checkout.Core.Indexes;

/// <summary>
/// Maps <see cref="CheckoutSession"/> documents to <see cref="CheckoutSessionIndex"/> rows.
/// </summary>
public sealed class CheckoutSessionIndexProvider : IndexProvider<CheckoutSession>
{
    /// <inheritdoc/>
    public override void Describe(DescribeContext<CheckoutSession> context)
    {
        context.For<CheckoutSessionIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(session => new CheckoutSessionIndex
            {
                SessionId = session.SessionId,
                ReferenceType = session.ReferenceType,
                ReferenceId = session.ReferenceId,
                ReferenceVersionId = session.ReferenceVersionId,
                OwnerId = session.OwnerId,
                Status = session.Status,
                CreatedUtc = session.CreatedUtc,
                ModifiedUtc = session.ModifiedUtc,
                CompletedUtc = session.CompletedUtc,
                ClientNetworkHash = session.TryGet<CheckoutClientInfo>(out var client) && !client.NetworkIsProxy
                    ? HashNetwork(client.NetworkKey)
                    : null,
                ClientPlatformHash = HashNetwork(ClientNetworkKey.GetAgentPlatform(client?.NetworkKey)),
            });
    }

    /// <summary>
    /// The length of <see cref="HashNetwork(string)"/>.
    /// </summary>
    public const int NetworkHashLength = 64;

    /// <summary>
    /// The value <see cref="CheckoutSessionIndex.ClientNetworkHash"/> holds for a network key, and
    /// <see cref="CheckoutSessionIndex.ClientPlatformHash"/> for an agent platform's key: its SHA-256, so the index never
    /// lists an address next to a checkout. It only keeps addresses out of sight: an IPv4 key's hash can be guessed.
    /// </summary>
    /// <param name="networkKey">The network key, as <c>CheckoutClientInfo.NetworkKey</c> holds it, or a platform's key.</param>
    /// <returns>The hash, or <see langword="null"/> for an empty key.</returns>
    public static string HashNetwork(string networkKey)
        => string.IsNullOrEmpty(networkKey)
            ? null
            : Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(networkKey)));
}
