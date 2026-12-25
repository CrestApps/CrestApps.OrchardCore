using CrestApps.OrchardCore.Accounts.Models;
using OrchardCore.ContentManagement;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Accounts.Indexes;

/// <summary>
/// One row for each member of staff on the account team of each version of an account, the owner (account manager)
/// included, so the accounts a member of staff looks after are found by their staff id.
/// </summary>
public sealed class AccountTeamIndex : MapIndex
{
    /// <summary>
    /// Gets or sets the account's content item id.
    /// </summary>
    public string AccountContentItemId { get; set; }

    /// <summary>
    /// Gets or sets the staff member's id.
    /// </summary>
    public string StaffMemberId { get; set; }

    /// <summary>
    /// Gets or sets whether the staff member owns the account: its account manager.
    /// </summary>
    public bool Owner { get; set; }

    /// <summary>
    /// Gets or sets whether the account version is published.
    /// </summary>
    public bool Published { get; set; }

    /// <summary>
    /// Gets or sets whether the account version is the latest.
    /// </summary>
    public bool Latest { get; set; }
}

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
