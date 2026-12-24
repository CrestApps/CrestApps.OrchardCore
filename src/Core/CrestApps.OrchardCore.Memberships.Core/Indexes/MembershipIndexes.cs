using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.OrchardCore.Memberships.Models;
using CrestApps.OrchardCore.Parties.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Memberships.Indexes;

public sealed class MembershipIndex : CatalogItemIndex
{
    public string UserId { get; set; }

    public string ContentItemId { get; set; }

    public string UserName { get; set; }

    public MembershipStatus Status { get; set; }

    public DateTime? EndsUtc { get; set; }

    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when the buyer of an active membership is due a renewal reminder, or <see langword="null"/> when
    /// none is due: it doesn't end, has no reminder, was reminded already, or doesn't last longer than the reminder.
    /// </summary>
    public DateTime? RemindAfterUtc { get; set; }
}

public sealed class MembershipIndexProvider : IndexProvider<Membership>
{
    public MembershipIndexProvider()
    {
        CollectionName = MembershipsConstants.CollectionName;
    }

    public override void Describe(DescribeContext<Membership> context)
        => context.For<MembershipIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(membership => new MembershipIndex
            {
                ItemId = membership.ItemId,
                UserId = membership.UserId,
                ContentItemId = membership.ContentItemId,
                UserName = membership.UserName?.Length > 255 ? membership.UserName[..255] : membership.UserName,
                Status = membership.Status,
                EndsUtc = membership.EndsUtc,
                CreatedUtc = membership.CreatedUtc,
                RemindAfterUtc = GetRemindAfterUtc(membership),
            });

    /// <summary>
    /// Returns when a membership's buyer is due a renewal reminder: its reminder days before it ends, for an active
    /// membership that wasn't reminded and lasts longer than its reminder, so a day pass gets none.
    /// </summary>
    internal static DateTime? GetRemindAfterUtc(Membership membership)
    {
        if (membership.Status != MembershipStatus.Active ||
            membership.ReminderSentUtc is not null ||
            membership.ReminderDays <= 0 ||
            membership.EndsUtc is not { } ends)
        {
            return null;
        }

        var remindAfter = ends.AddDays(-membership.ReminderDays);

        return remindAfter > membership.StartsUtc ? remindAfter : null;
    }
}

/// <summary>
/// One row for each person a membership covers, its buyer first: their card, and the user they are, so a card finds its
/// membership and a user finds the memberships they are one of the people of.
/// </summary>
public sealed class MembershipPersonIndex : MapIndex
{
    public string MembershipId { get; set; }

    /// <summary>
    /// Gets or sets the member's id, or <see langword="null"/> for the buyer.
    /// </summary>
    public string MemberId { get; set; }

    public string CardNumber { get; set; }

    /// <summary>
    /// Gets or sets the user the person is, or <see langword="null"/> for a person who isn't a user.
    /// </summary>
    public string UserId { get; set; }
}

public sealed class MembershipPersonIndexProvider : IndexProvider<Membership>
{
    public MembershipPersonIndexProvider()
    {
        CollectionName = MembershipsConstants.CollectionName;
    }

    public override void Describe(DescribeContext<Membership> context)
        => context.For<MembershipPersonIndex>()
            .ExclusiveToDocumentType()
            .Map(membership =>
            {
                var rows = new List<MembershipPersonIndex>
                {
                    new()
                    {
                        MembershipId = membership.ItemId,
                        CardNumber = membership.CardNumber,
                        UserId = membership.UserId,
                    },
                };

                foreach (var member in membership.Members ?? [])
                {
                    rows.Add(new MembershipPersonIndex
                    {
                        MembershipId = membership.ItemId,
                        MemberId = member.MemberId,
                        CardNumber = member.CardNumber,
                        UserId = member.Party.Kind == PartyKinds.User && !string.IsNullOrEmpty(member.Party.Id) ? member.Party.Id : null,
                    });
                }

                return rows;
            });
}

public sealed class MembershipVisitIndex : CatalogItemIndex
{
    public string MembershipId { get; set; }

    public string CardNumber { get; set; }

    public DateTime CheckedInUtc { get; set; }
}

public sealed class MembershipVisitIndexProvider : IndexProvider<MembershipVisit>
{
    public MembershipVisitIndexProvider()
    {
        CollectionName = MembershipsConstants.VisitsCollectionName;
    }

    public override void Describe(DescribeContext<MembershipVisit> context)
        => context.For<MembershipVisitIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(visit => new MembershipVisitIndex
            {
                ItemId = visit.ItemId,
                MembershipId = visit.MembershipId,
                CardNumber = visit.CardNumber,
                CheckedInUtc = visit.CheckedInUtc,
            });
}
