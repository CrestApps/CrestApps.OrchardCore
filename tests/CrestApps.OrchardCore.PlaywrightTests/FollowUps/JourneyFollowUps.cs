using System.Security.Claims;
using CrestApps.OrchardCore.BusinessHours;
using CrestApps.OrchardCore.BusinessHours.Models;
using CrestApps.OrchardCore.BusinessHours.Services;
using CrestApps.OrchardCore.FollowUps;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Timeline;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Timeline.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Localization;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.PlaywrightTests.FollowUps;

/// <summary>
/// The kinds of follow-up, the made-up proposals and the business hours the Follow-ups journeys use. The module registers
/// no kind itself.
/// </summary>
internal static class JourneyFollowUps
{
    /// <summary>
    /// The name of the kind.
    /// </summary>
    public const string Kind = "JourneyProposalFollowUp";

    /// <summary>
    /// The name of the kind that sends at any time, so that a step can go out whenever the journey runs.
    /// </summary>
    public const string RenewalKind = "JourneyRenewalNotice";

    /// <summary>
    /// The id of a business hours schedule that is open from 22:00 to 23:00 in the site's time zone.
    /// </summary>
    public const string NightDesk = "journey-night-desk";

    /// <summary>
    /// The kind of the made-up records.
    /// </summary>
    public const string RecordKind = "JourneyProposal";

    /// <summary>
    /// What the ids of the proposals that no longer exist start with.
    /// </summary>
    public const string DeletedPrefix = "X-";

    /// <summary>
    /// Registers the kinds, the records with who may see them, and the business hours.
    /// </summary>
    /// <param name="services">The tenant services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddJourneyFollowUps(this IServiceCollection services)
        => services
            .AddRecordSource<ProposalSource>()
            .AddTimelineAccessProvider<ProposalAccess>()
            .AddHoursScheduleSource<NightDeskSource>()
            .AddFollowUpKind<ProposalHandler>(RenewalKind, kind =>
            {
                kind.DisplayName = LocalizationSource.Create<ProposalHandler>("Renewal notice");
                kind.Description = LocalizationSource.Create<ProposalHandler>("Tells the customer that their plan ends soon.");
                kind.DefaultOffsets = [TimeSpan.FromDays(2), TimeSpan.FromDays(5), TimeSpan.FromDays(10)];
                kind.DefaultSendWindow = new FollowUpSendWindow();
            })
            .AddFollowUpKind<ProposalHandler>(Kind, kind =>
            {
                kind.DisplayName = LocalizationSource.Create<ProposalHandler>("Proposal follow-up");
                kind.Description = LocalizationSource.Create<ProposalHandler>("Asks the customer about a proposal they have not signed.");
                kind.DefaultOffsets = [TimeSpan.FromDays(2), TimeSpan.FromDays(5), TimeSpan.FromDays(10)];
            });

    private sealed class ProposalHandler : IFollowUpKindHandler
    {
        public Task<FollowUpStepResult> SendAsync(FollowUpStepContext context, CancellationToken cancellationToken = default)
            => Task.FromResult(FollowUpStepResult.Sent());
    }

    private sealed class ProposalAccess : ITimelineAccessProvider
    {
        public string SubjectKind => RecordKind;

        public Task<bool> CanViewAsync(ClaimsPrincipal user, RecordRef subject, TimelineVisibility visibility, CancellationToken cancellationToken = default)
            => Task.FromResult(user.Identity?.IsAuthenticated == true && !subject.Id.StartsWith(DeletedPrefix, StringComparison.Ordinal));

        public Task<bool> CanAddAsync(ClaimsPrincipal user, RecordRef subject, string kind, TimelineVisibility visibility, CancellationToken cancellationToken = default)
            => Task.FromResult(false);
    }

    // The hours are in the site's time zone, as the send window's times are: a schedule without one is read in UTC.
    private sealed class NightDeskSource : IHoursScheduleSource
    {
        private readonly ISiteService _siteService;

        public NightDeskSource(ISiteService siteService)
        {
            _siteService = siteService;
        }

        public async Task<HoursSchedule> FindAsync(string scheduleId, CancellationToken cancellationToken = default)
            => scheduleId != NightDesk ? null : new HoursSchedule
            {
                TimeZoneId = (await _siteService.GetSiteSettingsAsync()).TimeZoneId,
                Windows = [.. Enum.GetValues<DayOfWeek>().Select(day => new HoursWindow { Day = day, OpenMinute = 22 * 60, CloseMinute = 23 * 60 })],
            };

        public Task<IReadOnlyList<HoursScheduleOption>> ListAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<HoursScheduleOption>>([new HoursScheduleOption(NightDesk, "Night desk")]);
    }

    private sealed class ProposalSource : IRecordSource
    {
        public string Kind => RecordKind;

        public LocalizationSource DisplayName { get; } = LocalizationSource.Create<ProposalSource>("Proposal");

        public Task<bool> CanSearchAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
            => Task.FromResult(false);

        public Task<IReadOnlyList<RecordSummary>> SearchAsync(RecordSearch search, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<RecordSummary>>([]);

        public Task<IReadOnlyDictionary<string, RecordSummary>> GetSummariesAsync(IReadOnlyCollection<string> ids, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyDictionary<string, RecordSummary>>(ids.Where(id => !id.StartsWith(DeletedPrefix, StringComparison.Ordinal)).ToDictionary(id => id, id => new RecordSummary
            {
                Id = id,
                Title = $"Proposal {id} for Contoso",
            }));
    }
}
