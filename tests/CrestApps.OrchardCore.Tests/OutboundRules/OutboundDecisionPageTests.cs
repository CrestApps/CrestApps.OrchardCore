using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.PhoneNumbers;

namespace CrestApps.OrchardCore.Tests.OutboundRules;

/// <summary>
/// Tests how an administrator looks decisions up on a real store.
/// </summary>
public sealed class OutboundDecisionPageTests
{
    [Fact]
    public async Task Decisions_AreListedNewestFirst_AndFiltered()
    {
        // Arrange: three calls at noon, and one to another number late at night.
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await OutboundRulesSite.CreateAsync(cancellationToken);
        await using var node = site.CreateNode();
        var noonUtc = site.NowUtc;

        for (var number = 1; number <= 3; number++)
        {
            site.NowUtc = noonUtc.AddMinutes(number);
            await node.Gate.AuthorizeAsync(Call($"noon-{number}"), cancellationToken: cancellationToken);
        }

        site.NowUtc = noonUtc.AddHours(11);
        await node.Gate.AuthorizeAsync(Call("night") with { Destination = PhoneNumber.FromE164("+13055550102") }, cancellationToken: cancellationToken);

        // Act
        var first = await node.Decisions.PageAsync(new OutboundDecisionQuery { Take = 2 }, cancellationToken);
        var second = await node.Decisions.PageAsync(new OutboundDecisionQuery { Skip = 2, Take = 2 }, cancellationToken);
        var allowed = await node.Decisions.PageAsync(new OutboundDecisionQuery { Outcome = OutboundOutcome.Allowed, Take = 10 }, cancellationToken);
        var toNumber = await node.Decisions.PageAsync(new OutboundDecisionQuery { Destination = "+13055550102", Take = 10 }, cancellationToken);
        var late = await node.Decisions.PageAsync(new OutboundDecisionQuery { FromUtc = noonUtc.AddHours(1), Take = 10 }, cancellationToken);
        var otherSource = await node.Decisions.PageAsync(new OutboundDecisionQuery { SourceKey = "other", Take = 10 }, cancellationToken);
        var overridden = await node.Decisions.PageAsync(new OutboundDecisionQuery { OnlyOverridden = true, Take = 10 }, cancellationToken);

        // Assert
        Assert.Equal(4, first.Count);
        Assert.Equal(["night", "noon-3"], Keys(first));
        Assert.Equal(4, second.Count);
        Assert.Equal(["noon-2", "noon-1"], Keys(second));
        Assert.Equal(["noon-3", "noon-2", "noon-1"], Keys(allowed));
        Assert.Equal(["night"], Keys(toNumber));
        Assert.Equal(["night"], Keys(late));
        Assert.Equal(0, otherSource.Count);
        Assert.Equal(0, overridden.Count);
    }

    private static string[] Keys(OutboundDecisionPage page)
        => [.. page.Decisions.Select(decision => decision.AttemptKey)];

    private static OutboundContactRequest Call(string attemptKey)
        => OutboundRulesKit.Selling() with { SourceKey = OutboundRulesSite.SourceKey, AttemptKey = attemptKey };
}
