using System.Globalization;
using System.Security.Claims;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.ServiceLevels;
using CrestApps.OrchardCore.ServiceLevels.Core.Indexes;
using CrestApps.OrchardCore.Tickets.Core.Indexes;
using CrestApps.OrchardCore.Tickets.Core.Services;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;
using YesSql;
using YesSql.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tickets.Services;

/// <summary>
/// The Tickets signals of an account's health, from the tickets the viewer may see: its open tickets, the share of its
/// service-level targets met in the last 30 days, and its requesters' satisfaction in the last 90 days.
/// </summary>
internal sealed class TicketAccountHealthSignalProvider : IAccountHealthSignalProvider
{
    public const string OpenKey = "tickets.open";
    public const string TargetsKey = "tickets.targets";
    public const string SatisfactionKey = "tickets.satisfaction";

    // Each open ticket takes this many points off the open tickets signal.
    private const int PointsPerOpenTicket = 10;

    private const int TargetDays = 30;
    private const int SatisfactionDays = 90;
    private const int IdBatchSize = 500;

    private static readonly TicketStatusCategory[] _open = [TicketStatusCategory.New, TicketStatusCategory.Open, TicketStatusCategory.Pending, TicketStatusCategory.OnHold];

    private readonly ITicketAccessService _access;
    private readonly ISession _session;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    public TicketAccountHealthSignalProvider(
        ITicketAccessService access,
        ISession session,
        IClock clock,
        IStringLocalizer<TicketAccountHealthSignalProvider> stringLocalizer)
    {
        _access = access;
        _session = session;
        _clock = clock;
        S = stringLocalizer;
    }

    public IReadOnlyList<AccountHealthSignalDescriptor> Describe()
        =>
        [
            new(OpenKey, S["Open tickets"]),
            new(TargetsKey, S["Service-level targets met"]),
            new(SatisfactionKey, S["Requester satisfaction"]),
        ];

    public async Task<IReadOnlyList<AccountHealthSignal>> GetSignalsAsync(string accountId, ClaimsPrincipal viewer, CancellationToken cancellationToken = default)
    {
        // Only the tickets the viewer may see count; a viewer who may see none gets no Tickets signal.
        if (await _access.ApplyScopeAsync(viewer, new TicketQuery { AccountId = accountId }, cancellationToken) is not { } scope)
        {
            return [];
        }

        var visible = TicketScopeFilter.ToPredicate(scope);
        var now = _clock.UtcNow;
        var signals = new List<AccountHealthSignal>();

        var open = await _session.QueryIndex<TicketIndex>(visible)
            .Where(index => index.AccountId == accountId && index.MergedIntoId == null && index.StatusCategory.IsIn(_open))
            .CountAsync(cancellationToken);

        signals.Add(new AccountHealthSignal(
            OpenKey,
            S["Open tickets"],
            Math.Max(0, 100 - (open * PointsPerOpenTicket)),
            open == 1 ? S["1 ticket open"] : S["{0} tickets open", open.ToString(CultureInfo.CurrentCulture)]));

        if (await GetTargetsAsync(visible, accountId, now.AddDays(-TargetDays), cancellationToken) is { Ended: > 0 } targets)
        {
            signals.Add(new AccountHealthSignal(
                TargetsKey,
                S["Service-level targets met"],
                (int)Math.Round(100m * targets.Met / targets.Ended, MidpointRounding.AwayFromZero),
                S["{0} of {1} targets met in {2} days", targets.Met, targets.Ended, TargetDays]));
        }

        var since = now.AddDays(-SatisfactionDays);
        var ratings = (await _session.QueryIndex<TicketIndex>(visible)
            .Where(index => index.AccountId == accountId && index.MergedIntoId == null && index.SolvedUtc != null && index.SolvedUtc >= since && index.SatisfactionScore != null)
            .ListAsync(cancellationToken))
            .Select(index => index.SatisfactionScore.Value)
            .ToList();

        if (ratings.Count > 0)
        {
            // Ratings go from 1 to 5: 1 scores 0 and 5 scores 100.
            var average = ratings.Average();

            signals.Add(new AccountHealthSignal(
                SatisfactionKey,
                S["Requester satisfaction"],
                (int)Math.Round((average - 1) * 25, MidpointRounding.AwayFromZero),
                S["Rated {0} of 5 on average by {1} requesters in {2} days", average.ToString("0.0", CultureInfo.CurrentCulture), ratings.Count, SatisfactionDays]));
        }

        return signals;
    }

    // The account's service-level targets that ended, or were missed, since the given time, on tickets the viewer may see.
    private async Task<(int Met, int Ended)> GetTargetsAsync(System.Linq.Expressions.Expression<Func<TicketIndex, bool>> visible, string accountId, DateTime since, CancellationToken cancellationToken)
    {
        var ticketIds = (await _session.QueryIndex<TicketIndex>(visible)
            .Where(index => index.AccountId == accountId && index.MergedIntoId == null && index.ModifiedUtc >= since)
            .ListAsync(cancellationToken))
            .Select(index => index.ContentItemId)
            .ToList();

        var met = 0;
        var ended = 0;

        foreach (var batch in ticketIds.Chunk(IdBatchSize))
        {
            var timers = await _session.QueryIndex<ServiceLevelTimerIndex>(
                index => index.SubjectKind == TicketsConstants.RecordKind && index.SubjectId.IsIn(batch)
                    && ((index.EndedUtc != null && index.EndedUtc >= since) || (index.Breached && index.DueUtc >= since)),
                collection: ServiceLevelsConstants.CollectionName)
                .ListAsync(cancellationToken);

            foreach (var timer in timers)
            {
                ended++;

                if (!timer.Breached)
                {
                    met++;
                }
            }
        }

        return (met, ended);
    }
}
