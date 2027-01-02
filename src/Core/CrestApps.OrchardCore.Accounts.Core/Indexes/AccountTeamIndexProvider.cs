using CrestApps.OrchardCore.Accounts.Models;
using OrchardCore.ContentManagement;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Accounts.Indexes;

/// <summary>
/// Indexes the account teams of the accounts that have the <see cref="AccountTeamPart"/>.
/// </summary>
public sealed class AccountTeamIndexProvider : IndexProvider<ContentItem>
{
    /// <inheritdoc/>
    public override void Describe(DescribeContext<ContentItem> context)
        => context.For<AccountTeamIndex>()
            .ExclusiveToDocumentType()
            .When(contentItem => contentItem.Has<AccountTeamPart>())
            .Map(contentItem =>
            {
                var team = contentItem.TryGet<AccountTeamPart>(out var part) ? part : null;
                var owner = team?.OwnerStaffId;
                var rows = new List<AccountTeamIndex>();

                if (!string.IsNullOrEmpty(owner))
                {
                    rows.Add(Row(contentItem, owner, true));
                }

                foreach (var staffId in (team?.TeamStaffIds ?? []).Where(id => !string.IsNullOrEmpty(id) && !string.Equals(id, owner, StringComparison.Ordinal)).Distinct(StringComparer.Ordinal))
                {
                    rows.Add(Row(contentItem, staffId, false));
                }

                return rows;
            });

    private static AccountTeamIndex Row(ContentItem contentItem, string staffMemberId, bool owner)
        => new()
        {
            AccountContentItemId = contentItem.ContentItemId,
            StaffMemberId = staffMemberId,
            Owner = owner,
            Published = contentItem.Published,
            Latest = contentItem.Latest,
        };
}
