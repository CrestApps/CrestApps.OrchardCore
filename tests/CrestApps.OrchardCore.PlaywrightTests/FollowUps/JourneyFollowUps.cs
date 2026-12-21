using System.Security.Claims;
using CrestApps.OrchardCore.FollowUps;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.PlaywrightTests.FollowUps;

/// <summary>
/// The kind of follow-up and the made-up proposals the Follow-ups journey uses. The module registers no kind itself.
/// </summary>
internal static class JourneyFollowUps
{
    /// <summary>
    /// The name of the kind.
    /// </summary>
    public const string Kind = "JourneyProposalFollowUp";

    /// <summary>
    /// The kind of the made-up records.
    /// </summary>
    public const string RecordKind = "JourneyProposal";

    /// <summary>
    /// Registers the kind and the records.
    /// </summary>
    /// <param name="services">The tenant services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddJourneyFollowUps(this IServiceCollection services)
        => services
            .AddRecordSource<ProposalSource>()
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

    private sealed class ProposalSource : IRecordSource
    {
        public string Kind => RecordKind;

        public LocalizationSource DisplayName { get; } = LocalizationSource.Create<ProposalSource>("Proposal");

        public Task<bool> CanSearchAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
            => Task.FromResult(false);

        public Task<IReadOnlyList<RecordSummary>> SearchAsync(RecordSearch search, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<RecordSummary>>([]);

        public Task<IReadOnlyDictionary<string, RecordSummary>> GetSummariesAsync(IReadOnlyCollection<string> ids, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyDictionary<string, RecordSummary>>(ids.ToDictionary(id => id, id => new RecordSummary
            {
                Id = id,
                Title = $"Proposal {id} for Contoso",
            }));
    }
}
