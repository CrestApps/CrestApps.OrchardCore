using System.Security.Claims;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Services;
using CrestApps.OrchardCore.PhoneNumbers;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.Logging.Abstractions;
using static CrestApps.OrchardCore.Tests.OutboundRules.OutboundRulesKit;

namespace CrestApps.OrchardCore.Tests.OutboundRules;

/// <summary>
/// Tests the check of a whole campaign ahead of time: what it counts, and that it contacts and keeps nothing.
/// </summary>
public sealed class OutboundPreviewsTests
{
    private const string SubjectId = "load-1";

    [Fact]
    public async Task ACampaignOfTenThousand_IsCountedByReasonAndHour_AndLeavesNoDecision()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await OutboundRulesSite.CreateAsync(cancellationToken);
        site.Facts = Facts("US-FL");
        site.NowUtc = Local("America/New_York", "2026-11-10T22:30");
        await using var node = site.CreateNode();
        var source = new ListSource(10_000);
        var previews = node.CreatePreviews(source);

        // Act
        await previews.StartAsync(source.Key, SubjectId, cancellationToken);
        var isDone = await RunAsync(node, previews, site, cancellationToken);
        var preview = await previews.FindAsync(source.Key, SubjectId, cancellationToken);

        // Assert
        Assert.True(isDone);
        Assert.Equal(OutboundPreviewState.Done, preview.State);
        Assert.Equal((10_000, 0, 10_000, 0), (preview.Checked, preview.Allowed, preview.Later, preview.Refused));
        Assert.Contains(preview.Reasons, reason => reason.ReasonCode == OutboundReasonCodes.OutsideHours && reason.Count == 10_000);
        var hour = Assert.Single(preview.Hours);
        Assert.Equal((Local("America/New_York", "2026-11-11T09:00"), 10_000), (hour.StartUtc, hour.Count));
        Assert.Equal(OutboundPreview.MaximumFindings, preview.Findings.Count);
        Assert.Empty(await site.ListAsync(cancellationToken));
    }

    [Fact]
    public async Task ThePreview_SaysWhatTheGateSaysAtTheSameMoment()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await OutboundRulesSite.CreateAsync(cancellationToken);
        await using var node = site.CreateNode();
        var source = new ListSource(20);
        var previews = node.CreatePreviews(source);
        await previews.StartAsync(source.Key, SubjectId, cancellationToken);
        await RunAsync(node, previews, site, cancellationToken);
        var preview = await previews.FindAsync(source.Key, SubjectId, cancellationToken);

        // Act
        var decisions = new List<OutboundDecision>();

        foreach (var contact in source.Contacts)
        {
            decisions.Add(await node.Gate.DecideAsync(contact.Request with { AttemptKey = contact.Name }, cancellationToken));
        }

        // Assert
        Assert.Equal(decisions.Count(decision => decision.IsAllowed), preview.Allowed);
        Assert.Equal(decisions.Count(decision => decision.Outcome == OutboundOutcome.NotBefore), preview.Later);
        Assert.Equal(decisions.Count(decision => decision.Outcome == OutboundOutcome.Refused), preview.Refused);
    }

    [Fact]
    public async Task ANewCheck_ReplacesTheOneBefore_ButOneThatRunsGoesOn()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await OutboundRulesSite.CreateAsync(cancellationToken);
        await using var node = site.CreateNode();
        var source = new ListSource(3);
        var previews = node.CreatePreviews(source);

        // Act
        var first = await previews.StartAsync(source.Key, SubjectId, cancellationToken);
        var again = await previews.StartAsync(source.Key, SubjectId, cancellationToken);
        await RunAsync(node, previews, site, cancellationToken);
        var second = await previews.StartAsync(source.Key, SubjectId, cancellationToken);
        var found = await previews.FindAsync(source.Key, SubjectId, cancellationToken);

        // Assert
        Assert.Equal(first.ItemId, again.ItemId);
        Assert.NotEqual(first.ItemId, second.ItemId);
        Assert.Equal((second.ItemId, 0), (found.ItemId, found.Checked));
    }

    [Theory]
    [InlineData(true, "The list is gone.")]
    [InlineData(false, null)]
    public async Task ACampaignThatCantBeRead_IsFailed_WithoutTheErrorText(bool saysWhy, string expected)
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await OutboundRulesSite.CreateAsync(cancellationToken);
        await using var node = site.CreateNode();
        var source = new ListSource(3) { Problem = saysWhy ? "The list is gone." : null, Throws = !saysWhy };
        var previews = node.CreatePreviews(source);

        // Act
        await previews.StartAsync(source.Key, SubjectId, cancellationToken);
        var isDone = await RunAsync(node, previews, site, cancellationToken);
        var preview = await previews.FindAsync(source.Key, SubjectId, cancellationToken);

        // Assert
        Assert.True(isDone);
        Assert.Equal(OutboundPreviewState.Failed, preview.State);
        Assert.DoesNotContain("secret", preview.Problem, StringComparison.Ordinal);

        if (expected is not null)
        {
            Assert.Equal(expected, preview.Problem);
        }
    }

    [Fact]
    public async Task AnErasedNumber_LeavesTheCheck_ButNotItsCounts()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await OutboundRulesSite.CreateAsync(cancellationToken);
        site.NowUtc = Local("America/New_York", "2026-11-10T22:30");
        await using var node = site.CreateNode();
        var source = new ListSource(3);
        var previews = node.CreatePreviews(source);
        await previews.StartAsync(source.Key, SubjectId, cancellationToken);
        await RunAsync(node, previews, site, cancellationToken);

        // Act
        var erased = await previews.EraseAsync([source.Contacts[1].Request.Destination], cancellationToken);
        var preview = await previews.FindAsync(source.Key, SubjectId, cancellationToken);

        // Assert
        Assert.Equal(1, erased);
        Assert.Equal(["contact-0", "contact-2"], preview.Findings.Select(finding => finding.Name));
        Assert.Equal(3, preview.Checked);
    }

    private static async Task<bool> RunAsync(OutboundRulesSite.Node node, OutboundPreviews previews, OutboundRulesSite site, CancellationToken cancellationToken)
    {
        var step = new OutboundPreviewStep(
            previews,
            new OutboundNumberCheck(node.Gate),
            TimeProvider.System,
            NullLogger<OutboundPreviewStep>.Instance,
            new PassThroughStringLocalizer<OutboundPreviewStep>());

        await new ResumableSteps(site.PendingSteps).RunPendingAsync([step], NullLogger.Instance, cancellationToken);

        return !await new ResumableSteps(site.PendingSteps).IsPendingAsync(OutboundPreviewStep.StepName);
    }

    private sealed class ListSource : IOutboundPreviewSource
    {
        public ListSource(int count)
        {
            Contacts = [.. Enumerable.Range(0, count).Select(index => new OutboundPreviewContact
            {
                Name = $"contact-{index}",
                Request = new OutboundContactRequest
                {
                    SourceKey = OutboundRulesSite.SourceKey,
                    Destination = PhoneNumber.FromE164($"+1305555{index:D4}"),
                    CallerId = OwnNumber,
                    Purpose = ConsentPurposes.Marketing,
                },
            })];
        }

        public string Key => "list";

        public string Problem { get; init; }

        public bool Throws { get; init; }

        public OutboundPreviewContact[] Contacts { get; }

        public Task<OutboundPreviewSubject> FindAsync(ClaimsPrincipal user, string id, CancellationToken cancellationToken = default)
            => Task.FromResult(new OutboundPreviewSubject("A list", "~/"));

        public Task<OutboundPreviewPage> GetPageAsync(string id, string cursor, int size, CancellationToken cancellationToken = default)
        {
            if (Throws)
            {
                throw new InvalidOperationException("secret");
            }

            var start = cursor is null ? 0 : int.Parse(cursor, System.Globalization.CultureInfo.InvariantCulture);
            var end = start + size;

            return Task.FromResult(new OutboundPreviewPage
            {
                Problem = Problem,
                Contacts = [.. Contacts.Skip(start).Take(size)],
                NextCursor = end < Contacts.Length ? end.ToString(System.Globalization.CultureInfo.InvariantCulture) : null,
            });
        }
    }
}
