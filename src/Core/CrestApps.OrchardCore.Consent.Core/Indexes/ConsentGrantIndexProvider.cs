using CrestApps.OrchardCore.Consent.Grants;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Consent.Core.Indexes;

/// <summary>
/// Maps a <see cref="ConsentGrant"/> to its <see cref="ConsentGrantIndex"/>.
/// </summary>
public sealed class ConsentGrantIndexProvider : IndexProvider<ConsentGrant>
{
    // The end of a consent without one. Every database can store it, which DateTime.MaxValue isn't.
    internal static readonly DateTime NoEndUtc = new(9999, 12, 31, 0, 0, 0, DateTimeKind.Utc);

    /// <inheritdoc/>
    public override void Describe(DescribeContext<ConsentGrant> context)
    {
        context
            .For<ConsentGrantIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(grant => new ConsentGrantIndex
            {
                ItemId = grant.ItemId,
                GrantKey = grant.Key,
                Channel = grant.Channel,
                Address = grant.Address,
                GivenUtc = grant.GivenUtc,
                EndsUtc = grant.EndsUtc ?? NoEndUtc,
                IsRevoked = grant.RevokedUtc is not null,
            });
    }
}
