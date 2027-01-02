using System.Runtime.CompilerServices;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Chat;
using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Indexes;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Managements.Jobs;
using CrestApps.OrchardCore.Omnichannel.Sms.Handlers;
using CrestApps.OrchardCore.Omnichannel.Sms.Jobs;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Tests.Omnichannel.Automation;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Data;
using OrchardCore.Infrastructure;
using OrchardCore.Locking;
using OrchardCore.Modules;
using OrchardCore.Sms;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Modules.Omnichannel.Sms;

/// <summary>
/// The jobs of a tenant run at the same time, and three of them change the automated SMS conversations waiting for an
/// answer: the no-response timeout, the follow-ups and the owed replies. None may undo what another saved, and a conflict
/// may not lose the record of a text that already went out. Against a real database, so a conflict is the one it reports.
/// </summary>
public sealed class SmsJobConflictTests
{
    private const string SubjectType = "LeadFollowUp";
    private const string FollowUpText = "Still interested?";

    private static readonly DateTime _now = AutomatedActivityScanHarness.Now;

    private readonly HookedClock _clock = new();
    private readonly List<string> _sent = [];
    private readonly Mock<ISubjectFlowSettingsService> _flowSettings = new();
    private Func<string, Task> _whileSending = _ => Task.CompletedTask;
    private Func<Task> _whileWritingTheText = () => Task.CompletedTask;
    private Func<IServiceProvider, string, Task> _whileReadingTheConversation = (_, _) => Task.CompletedTask;

    [Fact]
    public async Task TheTimeoutRunsWhileAFollowUpIsSent_BothChangesAreKept_AndNobodyIsTextedTwice()
    {
        await AutomatedActivityScanHarness.WithStoreAsync("timeout-during-follow-up", async store =>
        {
            // Arrange: two contacts are due a follow-up, and past the no-response timeout too. The timeout runs while the
            // text to the second is on its way.
            await using var provider = CreateProvider(store);
            await SeedAsync(store, "first", "second");

            _whileSending = to => to == "to-second"
                ? RunJobAsync(provider, new AutomatedActivitiesProcessorJob())
                : Task.CompletedTask;

            // Act
            await RunJobAsync(provider, new SmsReEngagementJob());

            _whileSending = _ => Task.CompletedTask;
            await RunJobAsync(provider, new SmsReEngagementJob());

            // Assert
            Assert.Equal(["to-first", "to-second"], _sent);

            var first = await FindAsync(store, "first");
            Assert.Equal(ActivityStatus.AwaitingCustomerAnswer, first.Status);
            Assert.Equal(1, first.ReEngagementAttempts);
            Assert.True(first.ScheduledUtc > _now);

            var second = await FindAsync(store, "second");
            Assert.Equal(ActivityStatus.Failed, second.Status);
            Assert.Equal(1, second.ReEngagementAttempts);
            Assert.Equal(_now, second.LastReEngagementUtc);

            await using var session = store.CreateSession();
            Assert.Equal(["session-first", "session-second"], (await PromptsAsync(session))
                .Where(prompt => prompt.Content == FollowUpText)
                .Select(prompt => prompt.SessionId)
                .Order(StringComparer.Ordinal));
        });
    }

    [Fact]
    public async Task AFollowUpIsSavedAfterTheTimeoutListedTheConversation_TheConversationStaysOpen()
    {
        await AutomatedActivityScanHarness.WithStoreAsync("follow-up-during-timeout", async store =>
        {
            // Arrange: the first contact gets a follow-up, and with it more time, after the timeout listed both.
            await using var provider = CreateProvider(store);
            await SeedAsync(store, "first", "second");

            _clock.AfterTheListIsRead = () => ChangeAsync(store, "first", activity =>
            {
                activity.ReEngagementAttempts = 1;
                activity.ScheduledUtc = _now.AddHours(1);
            });

            // Act
            await RunJobAsync(provider, new AutomatedActivitiesProcessorJob());

            // Assert
            var first = await FindAsync(store, "first");
            Assert.Equal(ActivityStatus.AwaitingCustomerAnswer, first.Status);
            Assert.Equal(1, first.ReEngagementAttempts);
            Assert.Equal(ActivityStatus.Failed, (await FindAsync(store, "second")).Status);
        });
    }

    [Fact]
    public async Task TheTimeoutClosesTheConversationWhileTheFollowUpIsWritten_NothingIsSent()
    {
        await AutomatedActivityScanHarness.WithStoreAsync("timeout-before-send", async store =>
        {
            // Arrange
            await using var provider = CreateProvider(store);
            await SeedAsync(store, "first");
            _whileWritingTheText = () => ChangeAsync(store, "first", activity => activity.Status = ActivityStatus.Failed);

            // Act
            await RunJobAsync(provider, new SmsReEngagementJob());

            // Assert
            Assert.Empty(_sent);
            Assert.Equal(0, (await FindAsync(store, "first")).ReEngagementAttempts);
        });
    }

    [Fact]
    public async Task OneOwedReplyConflicts_TheOtherConversationIsStillSaved()
    {
        await AutomatedActivityScanHarness.WithStoreAsync("owed-reply-conflict", async store =>
        {
            // Arrange: each conversation's turn changes its activity, and something else saves the first one meanwhile.
            await using var provider = CreateProvider(store);
            await SeedAsync(store, "first", "second");

            _whileReadingTheConversation = async (services, sessionId) =>
            {
                var id = sessionId["session-".Length..];
                var activities = services.GetRequiredService<IOmnichannelActivityStore>();
                var activity = await activities.FindByIdAsync(id, TestContext.Current.CancellationToken);

                if (id == "first")
                {
                    await ChangeAsync(store, id, changed => changed.Notes = "Changed meanwhile");
                }

                activity.Instructions = "Answered";
                await activities.UpdateAsync(activity, TestContext.Current.CancellationToken);
            };

            // Act: the conflict fails the run, once the other conversation is done.
            await Assert.ThrowsAsync<InvalidOperationException>(() => RunJobAsync(provider, new SmsOwedReplyRecoveryJob()));

            // Assert
            var first = await FindAsync(store, "first");
            Assert.Equal("Changed meanwhile", first.Notes);
            Assert.Null(first.Instructions);
            Assert.Equal("Answered", (await FindAsync(store, "second")).Instructions);
        });
    }

    private ServiceProvider CreateProvider(IStore store)
    {
        _flowSettings
            .Setup(service => service.GetConfiguredFlowSettingsAsync(It.IsAny<CancellationToken>()))
            .Callback(_clock.ExpectTheList)
            .ReturnsAsync([FlowSettings()]);
        _flowSettings
            .Setup(service => service.FindConfiguredFlowSettingsAsync(SubjectType, It.IsAny<CancellationToken>()))
            .ReturnsAsync(FlowSettings());

        var businessHours = new Mock<IBusinessHoursGate>();
        businessHours
            .Setup(gate => gate.IsOpenAsync(It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var sms = new Mock<ISmsProviderRouter>();
        sms
            .Setup(router => router.SendAsync(It.IsAny<SmsMessage>(), It.IsAny<CancellationToken>()))
            .Returns(async (SmsMessage message, CancellationToken _) =>
            {
                _sent.Add(message.To);
                await _whileSending(message.To);

                return Result.Success();
            });

        var profiles = new Mock<IAIProfileManager>();
        profiles
            .Setup(manager => manager.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(new ValueTask<AIProfile>(new AIProfile { Name = "agent", Type = AIProfileType.Chat }));

        var endpoints = new Mock<ICatalog<OmnichannelChannelEndpoint>>();
        endpoints
            .Setup(catalog => catalog.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(new ValueTask<OmnichannelChannelEndpoint>(new OmnichannelChannelEndpoint { ItemId = "endpoint", Channel = OmnichannelConstants.Channels.Sms, Value = "+15555550111" }));

        var cadences = new Mock<ICatalog<Cadence>>();
        cadences
            .Setup(catalog => catalog.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(new ValueTask<Cadence>(new Cadence
            {
                ItemId = "cadence",
                Enabled = true,
                Steps = [new CadenceStep { DelayMinutes = 30, Message = FollowUpText }, new CadenceStep { DelayMinutes = 30, Message = FollowUpText }],
            }));

        var locker = new Mock<ILocalLock>();
        locker
            .Setup(service => service.TryAcquireLockAsync(It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<TimeSpan?>()))
            .ReturnsAsync((Mock.Of<ILocker>(), true));

        var processor = new Mock<IOmnichannelProcessor>();
        processor.SetupGet(service => service.Channel).Returns(OmnichannelConstants.Channels.Sms);

        return new ServiceCollection()
            .AddLogging()
            .AddOptions()
            .AddSingleton(store)
            .AddScoped(_ => store.CreateSession())
            .AddSingleton<IClock>(_clock)
            .AddScoped<IOmnichannelActivityStore>(services => new OmnichannelActivityStore(services.GetRequiredService<ISession>(), [], [], store, Mock.Of<IDbConnectionAccessor>()))
            .AddScoped(CreatePromptStore)
            .AddScoped(CreateChatSessionManager)
            .AddSingleton(_flowSettings.Object)
            .AddSingleton(businessHours.Object)
            .AddSingleton(sms.Object)
            .AddSingleton(profiles.Object)
            .AddSingleton(endpoints.Object)
            .AddSingleton(cadences.Object)
            .AddSingleton(locker.Object)
            .AddSingleton(processor.Object)
            .AddSingleton(Mock.Of<IAutomatedConversationGate>())
            .AddSingleton(Mock.Of<IContactOptOutResolver>())
            .AddSingleton(Mock.Of<IContentManager>())
            .AddSingleton(Mock.Of<IAIDeploymentManager>())
            .AddSingleton(Mock.Of<IAICompletionContextBuilder>())
            .AddSingleton(Mock.Of<IAICompletionService>())
            // The owed-reply job runs only where the SMS handler is registered. No test here lets it get as far as calling it.
            .AddSingleton<IOmnichannelEventHandler>((SmsOmnichannelEventHandler)RuntimeHelpers.GetUninitializedObject(typeof(SmsOmnichannelEventHandler)))
            .BuildServiceProvider();
    }

    private static SubjectFlowSettings FlowSettings()
        => new() { SubjectContentType = SubjectType, NoResponseTimeoutInMinutes = 60 };

    // The transcript is saved with the session of its scope, as the real store does.
    private IAIChatSessionPromptStore CreatePromptStore(IServiceProvider services)
    {
        var reads = 0;
        var session = services.GetRequiredService<ISession>();
        var prompts = new Mock<IAIChatSessionPromptStore>();
        prompts
            .Setup(store => store.GetPromptsAsync(It.IsAny<string>()))
            .Returns(async (string sessionId) =>
            {
                // The follow-up reads the transcript once to see whether one is due, and again to write the text.
                if (++reads == 2)
                {
                    await _whileWritingTheText();
                }

                return (IReadOnlyList<AIChatSessionPrompt>)(await PromptsAsync(session))
                    .Where(prompt => prompt.SessionId == sessionId)
                    .OrderBy(prompt => prompt.CreatedUtc)
                    .ToArray();
            });
        prompts
            .Setup(store => store.CreateAsync(It.IsAny<AIChatSessionPrompt>(), It.IsAny<CancellationToken>()))
            .Returns(async (AIChatSessionPrompt prompt, CancellationToken token) => await session.SaveAsync(prompt, cancellationToken: token));

        return prompts.Object;
    }

    private IAIChatSessionManager CreateChatSessionManager(IServiceProvider services)
    {
        var session = services.GetRequiredService<ISession>();
        var manager = new Mock<IAIChatSessionManager>();
        manager
            .Setup(service => service.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(async (string sessionId, CancellationToken cancellationToken) =>
            {
                await _whileReadingTheConversation(services, sessionId);

                return (await session.Query<AIChatSession>().ListAsync(cancellationToken)).FirstOrDefault(chat => chat.SessionId == sessionId);
            });
        manager
            .Setup(service => service.SaveAsync(It.IsAny<AIChatSession>(), It.IsAny<CancellationToken>()))
            .Returns(async (AIChatSession chat, CancellationToken token) => await session.SaveAsync(chat, cancellationToken: token));

        return manager.Object;
    }

    private static async Task<IEnumerable<AIChatSessionPrompt>> PromptsAsync(ISession session)
        => await session.Query<AIChatSessionPrompt>().ListAsync(TestContext.Current.CancellationToken);

    // Each run has a scope of its own, saved when it ends, as Orchard Core runs a job.
    private static async Task RunJobAsync(IServiceProvider provider, ExclusiveJob job)
    {
        await using var scope = provider.CreateAsyncScope();

        await job.RunAsync(scope.ServiceProvider, TestContext.Current.CancellationToken);
        await scope.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private static async Task SeedAsync(IStore store, params string[] ids)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var session = store.CreateSession();

        foreach (var id in ids)
        {
            await session.SaveAsync(new OmnichannelActivity
            {
                ItemId = id,
                Channel = OmnichannelConstants.Channels.Sms,
                ChannelEndpointId = "endpoint",
                ContactContentItemId = $"contact-{id}",
                ContactContentType = "Lead",
                SubjectContentType = SubjectType,
                PreferredDestination = $"to-{id}",
                ScheduledUtc = _now.AddMinutes(-1),
                CreatedUtc = _now.AddDays(-1),
                InteractionType = ActivityInteractionType.Automated,
                Status = ActivityStatus.AwaitingCustomerAnswer,
                AISessionId = $"session-{id}",
                AIProfileId = "profile",
                CadenceId = "cadence",
            }, collection: OmnichannelConstants.CollectionName, cancellationToken: cancellationToken);

            await session.SaveAsync(new AIChatSession { SessionId = $"session-{id}", ProfileId = "profile", LastActivityUtc = _now.AddHours(-2) }, cancellationToken: cancellationToken);
            await session.SaveAsync(new AIChatSessionPrompt
            {
                ItemId = $"opening-{id}",
                SessionId = $"session-{id}",
                Role = ChatRole.Assistant,
                Content = "Hi there",
                CreatedUtc = _now.AddHours(-2),
            }, cancellationToken: cancellationToken);
        }

        await session.SaveChangesAsync(cancellationToken);
    }

    private static async Task ChangeAsync(IStore store, string id, Action<OmnichannelActivity> change)
    {
        await using var session = store.CreateSession();
        var activity = await FindAsync(session, id);
        change(activity);

        await session.SaveAsync(activity, checkConcurrency: true, collection: OmnichannelConstants.CollectionName, TestContext.Current.CancellationToken);
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<OmnichannelActivity> FindAsync(IStore store, string id)
    {
        await using var session = store.CreateSession();

        return await FindAsync(session, id);
    }

    private static Task<OmnichannelActivity> FindAsync(ISession session, string id)
        => session.Query<OmnichannelActivity, OmnichannelActivityIndex>(index => index.ItemId == id, collection: OmnichannelConstants.CollectionName)
            .FirstOrDefaultAsync(TestContext.Current.CancellationToken);

    /// <summary>
    /// A clock that stands still. The timeout pass reads it before it lists the conversations and again before it closes
    /// each one, so the second read is the moment between the two.
    /// </summary>
    private sealed class HookedClock : IClock
    {
        private int _readsLeft = -1;

        public Func<Task> AfterTheListIsRead { get; set; }

        public DateTime UtcNow
        {
            get
            {
                if (_readsLeft > 0 && --_readsLeft == 0)
                {
                    AfterTheListIsRead?.Invoke().GetAwaiter().GetResult();
                }

                return _now;
            }
        }

        public void ExpectTheList()
            => _readsLeft = 2;

        public ITimeZone[] GetTimeZones()
            => [];

        public ITimeZone GetTimeZone(string timeZoneId)
            => throw new NotSupportedException();

        public ITimeZone GetSystemTimeZone()
            => throw new NotSupportedException();

        public DateTimeOffset ConvertToTimeZone(DateTimeOffset dateTimeOffset, ITimeZone timeZone)
            => throw new NotSupportedException();
    }
}
