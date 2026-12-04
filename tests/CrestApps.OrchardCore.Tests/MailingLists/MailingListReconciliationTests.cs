using System.Globalization;
using CrestApps.Core;
using CrestApps.OrchardCore.MailingLists.Core.Services;
using CrestApps.OrchardCore.MailingLists.Core.Sync;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.MailingLists.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using YesSql;

namespace CrestApps.OrchardCore.Tests.MailingLists;

public sealed class MailingListReconciliationTests
{
    [Fact]
    public async Task ReconcileAsync_ARunThatStopsAtThePageCap_RecordsIt_AndTheNextRunGoesOnFromThere()
    {
        // Arrange: the provider has more changes than one run reads.
        var cancellationToken = TestContext.Current.CancellationToken;
        var clock = new MailingListTestClock { UtcNow = new DateTime(2026, 12, 1, 3, 40, 0, DateTimeKind.Utc) };
        var firstStarted = clock.UtcNow;
        var list = new MailingList { ItemId = "list1", Name = "news", DisplayText = "News", ProviderName = "Mailchimp" };
        var calls = new List<(DateTime Since, string Cursor)>();
        var changesLeft = true;
        var provider = new Mock<IMailingListProvider>();

        provider.SetupGet(source => source.Name).Returns("Mailchimp");
        provider.SetupGet(source => source.Capabilities).Returns(MailingListProviderCapabilities.ReportsChanges);
        provider.Setup(source => source.IsConfiguredAsync(It.IsAny<CancellationToken>())).ReturnsAsync(true);
        provider.Setup(source => source.GetChangesAsync(It.IsAny<MailingList>(), It.IsAny<DateTime>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((MailingList _, DateTime since, string cursor, CancellationToken _) =>
            {
                calls.Add((since, cursor));

                var next = (cursor is null ? 0 : int.Parse(cursor, CultureInfo.InvariantCulture)) + 1;

                return new MailingListProviderChangePage { NextCursor = changesLeft ? next.ToString(CultureInfo.InvariantCulture) : null };
            });

        var lists = new Mock<IMailingListManager>();
        lists.Setup(manager => manager.FindByIdAsync("list1", It.IsAny<CancellationToken>())).ReturnsAsync(list);

        var services = new ServiceCollection()
            .AddSingleton(lists.Object)
            .AddSingleton<IMailingListProviderResolver>(new DefaultMailingListProviderResolver([provider.Object]))
            .AddSingleton(Mock.Of<IMailingListMemberService>())
            .AddSingleton(Mock.Of<ISession>())
            .BuildServiceProvider();

        var reconciliation = new MailingListReconciliation(services.GetRequiredService<IServiceScopeFactory>(), clock, NullLogger<MailingListReconciliation>.Instance);

        // Act: the first run stops at the cap.
        await reconciliation.ReconcileAsync("list1", cancellationToken);

        // Assert: it keeps its window and its place, and says why.
        Assert.Equal(MailingListReconciliation.MaxPagesPerList, calls.Count);
        Assert.All(calls, call => Assert.Equal(firstStarted.AddDays(-1), call.Since));

        Assert.True(list.TryGet<MailingListReconciliationState>(out var stopped));
        Assert.Equal(firstStarted.AddDays(-1), stopped.LastRunUtc);
        Assert.Equal(MailingListReconciliation.MaxPagesPerList.ToString(CultureInfo.InvariantCulture), stopped.Cursor);
        Assert.Equal(firstStarted, stopped.PassStartedUtc);
        Assert.False(string.IsNullOrEmpty(stopped.LastError));

        // Act: the next day's run reads the rest.
        clock.UtcNow = firstStarted.AddDays(1);
        changesLeft = false;
        calls.Clear();

        await reconciliation.ReconcileAsync("list1", cancellationToken);

        // Assert: it went on from where the first run stopped, with the same window, and the pass is done.
        var call = Assert.Single(calls);
        Assert.Equal(firstStarted.AddDays(-1), call.Since);
        Assert.Equal(stopped.Cursor, call.Cursor);

        Assert.True(list.TryGet<MailingListReconciliationState>(out var done));
        Assert.Equal(firstStarted, done.LastRunUtc);
        Assert.Null(done.Cursor);
        Assert.Null(done.PassStartedUtc);
        Assert.Null(done.LastError);
    }
}
