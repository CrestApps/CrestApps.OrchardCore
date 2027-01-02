using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Consent.Core.Indexes;
using CrestApps.OrchardCore.Consent.Core.Models;
using CrestApps.OrchardCore.Consent.Core.Services;
using CrestApps.OrchardCore.Consent.StopRequests;
using Microsoft.Extensions.DependencyInjection;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Consent;

/// <summary>
/// A stop is recorded with its times and told to every module, and a message that may be a stop waits for a person.
/// </summary>
public sealed class ConsentChangeTests
{
    private const string Number = "+12125550100";

    [Fact]
    public async Task AStop_IsKeptWithWhenItWasSaidAndWhenItWasHonored_AndToldToEveryObserver()
    {
        // Arrange
        var first = new Observer();
        await using var site = await ConsentChangeSite.CreateAsync(services => services.AddSingleton<IConsentChangeObserver>(first).AddSingleton(new ConsentChangeObserverDescriptor(typeof(Observer).FullName)));
        var said = site.NowUtc.AddDays(-2);

        // Act
        await site.UseAsync(services => services.GetRequiredService<IConsentService>().RecordAsync(
            ConsentChannels.Sms,
            "(212) 555-0100 ",
            new ConsentChange { OptedOut = true, Source = "test", ReceivedUtc = said, ReceivedOn = ConsentChannels.Phone },
            TestContext.Current.CancellationToken));
        var run = await site.RunWorkAsync();
        var again = await site.RunWorkAsync();

        // Assert
        Assert.Equal((1, 0), run);
        Assert.Equal((0, 0), again);
        var notice = Assert.Single(first.Notices);
        Assert.Equal((ConsentChannels.Sms, ConsentChannels.Phone, true), (notice.Channel, notice.ReceivedOn, notice.OptedOut));
        Assert.Equal((said, site.NowUtc), (notice.ReceivedUtc, notice.HonoredUtc));

        var record = await site.UseAsync(services => services.GetRequiredService<ISession>()
            .Query<ConsentChangeRecord, ConsentChangeRecordIndex>()
            .FirstOrDefaultAsync(TestContext.Current.CancellationToken));
        Assert.Equal((said, site.NowUtc), (record.Notice.ReceivedUtc, record.Notice.HonoredUtc));
    }

    [Fact]
    public async Task AnObserverThatFails_IsToldAgain()
    {
        // Arrange
        var observer = new Observer { Failures = 1 };
        await using var site = await ConsentChangeSite.CreateAsync(services => services.AddSingleton<IConsentChangeObserver>(observer).AddSingleton(new ConsentChangeObserverDescriptor(typeof(Observer).FullName)));
        await site.UseAsync(services => services.GetRequiredService<IConsentService>().RecordAsync(
            ConsentChannels.Phone,
            Number,
            new ConsentChange { OptedOut = true },
            TestContext.Current.CancellationToken));

        // Act
        var failed = await site.RunWorkAsync();
        site.NowUtc = site.NowUtc.AddHours(1);
        var done = await site.RunWorkAsync();

        // Assert
        Assert.Equal((0, 1), failed);
        Assert.Equal((1, 0), done);
        Assert.Single(observer.Notices);
    }

    [Fact]
    public async Task APossibleStop_WaitsUntilAPersonDecides_AndAStopCountsFromWhenItWasSaid()
    {
        // Arrange
        await using var site = await ConsentChangeSite.CreateAsync();
        var said = site.NowUtc;
        var request = await AddAsync(site, "wrong number");
        site.NowUtc = said.AddHours(3);
        await AddAsync(site, "who gave you this");
        await AddAsync(site, "who gave you this");

        // Act
        var waiting = await IsWaitingAsync(site);
        var decided = await DecideAsync(site, request.ItemId, isStop: true);
        var decidedAgain = await DecideAsync(site, request.ItemId, isStop: false);
        var waitingAfter = await IsWaitingAsync(site);

        // Assert
        Assert.True(waiting);
        Assert.True(decided);
        Assert.False(decidedAgain);
        Assert.False(waitingAfter);

        var (channel, address, change) = Assert.Single(site.Recorded);
        Assert.Equal((ConsentChannels.Sms, Number), (channel, address));
        Assert.True(change.OptedOut);
        Assert.Equal(said, change.ReceivedUtc);

        var kept = Assert.Single(await FindAsync(site));
        Assert.Equal("wrong number\nwho gave you this", kept.Text);
        Assert.Equal((StopRequestState.Stop, "user", said.AddHours(3)), (kept.State, kept.DecidedByUserId, kept.DecidedUtc));
    }

    [Fact]
    public async Task AMessageThatWasNoStop_RecordsNothing()
    {
        // Arrange
        await using var site = await ConsentChangeSite.CreateAsync();
        var request = await AddAsync(site, "stop by tomorrow at 5");

        // Act
        await DecideAsync(site, request.ItemId, isStop: false);

        // Assert
        Assert.Empty(site.Recorded);
        Assert.False(await IsWaitingAsync(site));
    }

    private static Task<StopRequest> AddAsync(ConsentChangeSite site, string text)
        => site.UseAsync(services => services.GetRequiredService<IStopRequestService>().AddAsync(
            new StopRequest { Channel = ConsentChannels.Sms, Address = Number, Text = text },
            TestContext.Current.CancellationToken));

    private static Task<bool> DecideAsync(ConsentChangeSite site, string id, bool isStop)
        => site.UseAsync(services => services.GetRequiredService<IStopRequestService>().DecideAsync(id, isStop, "user", TestContext.Current.CancellationToken));

    private static Task<bool> IsWaitingAsync(ConsentChangeSite site)
        => site.UseAsync(services => services.GetRequiredService<IStopRequestService>().IsWaitingAsync(Number, TestContext.Current.CancellationToken));

    private static Task<IReadOnlyList<StopRequest>> FindAsync(ConsentChangeSite site)
        => site.UseAsync(services => services.GetRequiredService<IStopRequestService>().FindAsync(Number, TestContext.Current.CancellationToken));

    private sealed class Observer : IConsentChangeObserver
    {
        public int Failures { get; set; }

        public List<ConsentChangeNotice> Notices { get; } = [];

        public Task ConsentChangedAsync(ConsentChangeNotice notice, CancellationToken cancellationToken = default)
        {
            if (Failures-- > 0)
            {
                throw new InvalidOperationException("Not now.");
            }

            Notices.Add(notice);

            return Task.CompletedTask;
        }
    }
}
