using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.MailingLists;
using CrestApps.OrchardCore.MailingLists.Core;
using CrestApps.OrchardCore.MailingLists.Core.Indexes;
using CrestApps.OrchardCore.MailingLists.Core.Services;
using CrestApps.OrchardCore.MailingLists.Core.Sync;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.MailingLists.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.WorkQueues;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.MailingLists;

/// <summary>
/// On a real SQLite store, where a unit of work keeps the documents it read: a member read before its lock is a copy
/// from then, and saving it would undo what another request committed in between.
/// </summary>
public sealed class MailingListMemberLostUpdateTests : IAsyncLifetime
{
    private const string MemberId = "member1";

    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"mailing-lists-{Guid.NewGuid():N}.db");
    private IStore _store;

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_databasePath};Pooling=False"));
        _store.RegisterIndexes([new MailingListMemberIndexProvider()], MailingListsConstants.CollectionName);

        await _store.InitializeAsync(cancellationToken);
        await _store.InitializeCollectionAsync(MailingListsConstants.CollectionName, cancellationToken);

        await using (var session = _store.CreateSession())
        {
            var transaction = await session.BeginTransactionAsync(cancellationToken);
            await MailingListsIndexSchema.CreateAsync(new SchemaBuilder(_store.Configuration, transaction));
            await transaction.CommitAsync(cancellationToken);
        }

        await using (var session = _store.CreateSession())
        {
            var members = Store(session);

            await members.CreateAsync(new MailingListMember
            {
                ItemId = MemberId,
                ListId = "list1",
                NormalizedEmail = "ada@example.com",
                Status = MailingListMemberStatus.Subscribed,
                SyncState = MailingListSyncState.Pending,
            }, cancellationToken);
            await members.SaveChangesAsync(cancellationToken);
        }
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _databasePath);

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task FindCommittedAsync_ReadsWhatAnotherRequestCommitted_WhereReadingByIdAgainGivesTheOldCopy()
    {
        // Arrange: this unit of work read the member, then another request unsubscribed it.
        var cancellationToken = TestContext.Current.CancellationToken;

        await using var session = _store.CreateSession();
        var members = Store(session);
        var loaded = await members.FindByIdAsync(MemberId, cancellationToken);

        await UnsubscribeElsewhereAsync();

        // Act
        var again = await members.FindByIdAsync(MemberId, cancellationToken);
        var committed = await members.FindCommittedAsync(loaded, cancellationToken);

        // Assert: reading by id again gives back the copy this unit of work already held.
        Assert.Same(loaded, again);
        Assert.Equal(MailingListMemberStatus.Subscribed, again.Status);
        Assert.Equal(MailingListMemberStatus.Unsubscribed, committed.Status);
    }

    [Fact]
    public async Task TheSyncProcessor_DoesNotUndoAnUnsubscribeCommittedWhileTheProviderAnswered()
    {
        // Arrange: the person unsubscribes while the provider is taking the member's change.
        var cancellationToken = TestContext.Current.CancellationToken;
        var provider = new Mock<IMailingListProvider>();

        provider.SetupGet(source => source.Name).Returns("Mailchimp");
        provider.SetupGet(source => source.Capabilities).Returns(MailingListProviderCapabilities.ReportsChanges);
        provider.Setup(source => source.IsConfiguredAsync(It.IsAny<CancellationToken>())).ReturnsAsync(true);
        provider.Setup(source => source.GetDestination(It.IsAny<MailingList>())).Returns("audience-1");
        provider.Setup(source => source.PushAsync(It.IsAny<MailingList>(), It.IsAny<MailingListMember>(), It.IsAny<MailingListPushKind>(), It.IsAny<CancellationToken>()))
            .Returns(async () =>
            {
                await UnsubscribeElsewhereAsync();

                return MailingListPushResult.Success("mc-1");
            });

        var list = new MailingList { ItemId = "list1", Name = "news", DisplayText = "News", ProviderName = "Mailchimp" };
        var lists = new Mock<IMailingListManager>();
        lists.Setup(manager => manager.FindByIdAsync("list1", It.IsAny<CancellationToken>())).ReturnsAsync(list);

        var queue = new Mock<ILeasedWorkQueue<MailingListSyncItem>>();
        queue.Setup(work => work.ClaimDueAsync(It.IsAny<int>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new MailingListSyncItem { ItemId = "item1", ListId = "list1", MemberId = MemberId, Kind = MailingListPushKind.Upsert, OwnerToken = "owner" }]);
        queue.Setup(work => work.CompleteAsync(It.IsAny<MailingListSyncItem>(), It.IsAny<Action<MailingListSyncItem>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var services = new ServiceCollection()
            .AddSingleton(lists.Object)
            .AddSingleton<IMailingListProviderResolver>(new DefaultMailingListProviderResolver([provider.Object]))
            .AddSingleton<IDistributedLock>(new KeyedDistributedLock())
            .AddScoped(_ => _store.CreateSession())
            .AddScoped<IMailingListMemberStore>(scope => Store(scope.GetRequiredService<ISession>()))
            .BuildServiceProvider();

        var processor = new MailingListSyncProcessor(
            queue.Object,
            services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new MailingListsOptions()),
            NullLogger<MailingListSyncProcessor>.Instance);

        // Act
        await processor.RunBatchAsync(cancellationToken);

        // Assert: the push is recorded, and the unsubscribe stays.
        await using var session = _store.CreateSession();
        var member = await Store(session).FindByIdAsync(MemberId, cancellationToken);

        Assert.Equal(MailingListMemberStatus.Unsubscribed, member.Status);
        Assert.Equal(MailingListSyncState.Synced, member.SyncState);
        Assert.Equal("mc-1", member.ProviderMemberId);
    }

    [Fact]
    public async Task SubscribeAsync_ReadsTheMemberAgainUnderItsLock_SoAnImportNeverUndoesAnUnsubscribe()
    {
        // Arrange: the member waits for its confirmation. An import reads it, then the person unsubscribes before the
        // import's sign-up takes the member's lock.
        var cancellationToken = TestContext.Current.CancellationToken;

        await using (var other = _store.CreateSession())
        {
            var pending = await Store(other).FindByIdAsync(MemberId, cancellationToken);

            pending.Status = MailingListMemberStatus.Pending;

            await Store(other).UpdateAsync(pending, cancellationToken);
            await other.SaveChangesAsync(cancellationToken);
        }

        await using var session = _store.CreateSession();
        var members = Store(session);
        var service = MemberService(members);

        Assert.Equal(MailingListMemberStatus.Pending, (await members.FindAsync("list1", "ada@example.com", cancellationToken)).Status);

        await UnsubscribeElsewhereAsync();

        // Act
        var result = await service.SubscribeAsync(new MailingListSubscribeRequest
        {
            ListId = "list1",
            Email = "ada@example.com",
            Source = MailingListMemberSources.Import,
            Silent = true,
            Status = MailingListMemberStatus.Subscribed,
        }, cancellationToken);

        // Assert: the sign-up sees the unsubscribe and refuses, and the unsubscribe stays.
        Assert.Equal(MailingListSubscribeOutcome.Refused, result.Outcome);

        await using var check = _store.CreateSession();
        Assert.Equal(MailingListMemberStatus.Unsubscribed, (await Store(check).FindByIdAsync(MemberId, cancellationToken)).Status);
    }

    private static DefaultMailingListMemberService MemberService(IMailingListMemberStore members)
    {
        var clock = new MailingListTestClock { UtcNow = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Utc) };
        var list = new MailingList { ItemId = "list1", Name = "news", DisplayText = "News", Confirmation = MailingListConfirmation.Email };
        var lists = new Mock<IMailingListManager>();
        var consent = new Mock<IConsentService>();

        lists.Setup(manager => manager.FindByIdAsync("list1", It.IsAny<CancellationToken>())).ReturnsAsync(list);
        consent.Setup(service => service.GetAsync(It.IsAny<ConsentQuery>(), It.IsAny<CancellationToken>())).ReturnsAsync(ConsentStatus.NotOptedOut);

        return new DefaultMailingListMemberService(
            lists.Object,
            members,
            Mock.Of<IMailingListProviderResolver>(),
            Mock.Of<IMailingListSyncQueue>(),
            new RecordingMailingListEmails(),
            new MailingListConfirmationThrottle(new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())), Options.Create(new MailingListsOptions())),
            new MailingListMemberObserverRunner([], NullLogger<MailingListMemberObserverRunner>.Instance),
            consent.Object,
            new KeyedDistributedLock(),
            SignedLinkDoubles.Tokens(clock: clock),
            ConsentAddressesDoubles.Create(),
            clock,
            NullLogger<DefaultMailingListMemberService>.Instance);
    }

    private async Task UnsubscribeElsewhereAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await using var other = _store.CreateSession();
        var members = Store(other);
        var member = await members.FindByIdAsync(MemberId, cancellationToken);

        member.Status = MailingListMemberStatus.Unsubscribed;

        await members.UpdateAsync(member, cancellationToken);
        await members.SaveChangesAsync(cancellationToken);
    }

    private static MailingListMemberStore Store(ISession session)
        => new(session, Mock.Of<IClock>(clock => clock.UtcNow == new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc)));
}
