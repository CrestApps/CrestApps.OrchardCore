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
