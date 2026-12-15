using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Indexes;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Inbound;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Migrations;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.PersonalData;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Utilities;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Omnichannel.Messaging.Email;

/// <summary>
/// The inbound e-mail records on a real SQLite store: the sender throttle commits each window inside its lock, so a
/// second node (another unit of work) counts the first one's e-mail even when that unit of work never commits; and the
/// e-mails held in the quarantine from a person's address take part in personal data requests.
/// </summary>
public sealed class EmailIntakeStoreTests : IAsyncLifetime
{
    private const string Collection = EmailChannelConstants.DeliverabilityCollectionName;

    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"email-intake-{Guid.NewGuid():N}.db");
    private IStore _store;

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_databasePath};Pooling=False"));
        _store.RegisterIndexes([new EmailQuarantineIndexProvider(), new EmailInboundSenderWindowIndexProvider()], Collection);

        await _store.InitializeAsync(cancellationToken);
        await _store.InitializeCollectionAsync(Collection, cancellationToken);

        await using var session = _store.CreateSession();
        var transaction = await session.BeginTransactionAsync(cancellationToken);
        Assert.Equal(1, await new EmailQuarantineMigrations { SchemaBuilder = new SchemaBuilder(_store.Configuration, transaction) }.CreateAsync());
        await transaction.CommitAsync(cancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _databasePath);

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task Throttle_CommitsTheWindowInsideItsLock_SoAnotherUnitOfWorkCountsIt()
    {
        // Arrange
        var address = new OmnichannelChannelEndpoint { ItemId = "address-support", Value = "support@contoso.com", Capabilities = [OmnichannelConstants.Channels.Email] };
        var settings = new EmailAddressSettings { InboundThrottle = new EmailInboundThrottleSettings { MaxMessages = 5, WindowMinutes = 60 } };
        var clock = new InboundSenderThrottleTests.SettableClock();
        var locks = new KeyedDistributedLock();

        // Act: node A counts an e-mail, then its unit of work fails and is never committed; node B counts the next one.
        await using (var sessionA = _store.CreateSession())
        {
            var windows = Windows(sessionA);
            await new InboundSenderThrottle(windows, locks, clock).CheckAsync(address, settings, "flood@example.com", TestContext.Current.CancellationToken);
            await DisposeIfNeededAsync(windows);
        }

        clock.UtcNow = clock.UtcNow.AddMinutes(1);
        InboundSenderThrottleDecision second;

        await using (var sessionB = _store.CreateSession())
        {
            var windows = Windows(sessionB);
            second = await new InboundSenderThrottle(windows, locks, clock).CheckAsync(address, settings, "flood@example.com", TestContext.Current.CancellationToken);
            await DisposeIfNeededAsync(windows);
        }

        // Assert
        Assert.Equal(2, second.Count);
    }

    [Fact]
    public void QuarantinedMail_HasAPersonalDataContributor()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        new global::CrestApps.OrchardCore.Omnichannel.Messaging.Email.Startup(RecipeRoundTrip.Localizer<global::CrestApps.OrchardCore.Omnichannel.Messaging.Email.Startup>()).ConfigureServices(services);

        // Assert
        Assert.Contains(services, descriptor => descriptor.ServiceType == typeof(IPersonalDataContributor) && descriptor.ImplementationType?.Name == "EmailQuarantinePersonalDataContributor");
    }

    [Fact]
    public async Task QuarantinedMail_IsExported_AndErasedWithThePersonsData()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;

        await using (var seed = _store.CreateSession())
        {
            await seed.SaveAsync(Held("mine", "ann@example.com", "Ann Doe"), false, Collection, cancellationToken);
            await seed.SaveAsync(Held("theirs", "bob@example.com", "Bob Roe"), false, Collection, cancellationToken);
            await seed.SaveChangesAsync(cancellationToken);
        }

        var subject = new PersonalDataSubject(email: "Ann@Example.com");
        var export = new PersonalDataExport();
        var result = new PersonalDataAnonymizeResult();

        // Act
        await using (var session = _store.CreateSession())
        {
            await Contributor(session).ExportAsync(new PersonalDataExportContext(subject, export), cancellationToken);
            await Contributor(session).AnonymizeAsync(new PersonalDataAnonymizeContext(subject, "[removed]", result), cancellationToken);
            await session.SaveChangesAsync(cancellationToken);
        }

        // Assert
        var record = Assert.Single(export.Records);
        Assert.Equal(("mine", "Ann Doe"), (record.Id, record.Fields[nameof(EmailQuarantineItem.SenderName)]));
        Assert.Equal(1, result.Records["QuarantinedEmail"]);

        await using var reader = _store.CreateSession();
        var left = await reader.Query<EmailQuarantineItem, EmailQuarantineIndex>(collection: Collection).ListAsync(cancellationToken);
        Assert.Equal(["theirs"], left.Select(item => item.ItemId));
    }

    // The production store, built from the services of a unit of work.
    private static EmailInboundSenderWindowStore Windows(ISession session)
    {
        var services = new ServiceCollection()
            .AddSingleton(session)
            .AddSingleton(session.Store)
            .BuildServiceProvider();

        return ActivatorUtilities.CreateInstance<EmailInboundSenderWindowStore>(services);
    }

    private static async ValueTask DisposeIfNeededAsync(object value)
    {
        if (value is IAsyncDisposable disposable)
        {
            await disposable.DisposeAsync();
        }
    }

    private static IPersonalDataContributor Contributor(ISession session)
    {
        var type = typeof(EmailInboundSenderWindowStore).Assembly.GetType("CrestApps.OrchardCore.Omnichannel.Messaging.Email.PersonalData.EmailQuarantinePersonalDataContributor", throwOnError: true);

        return (IPersonalDataContributor)Activator.CreateInstance(type, session);
    }

    private static EmailQuarantineItem Held(string id, string sender, string name)
        => new()
        {
            ItemId = id,
            AddressId = "address-support",
            ServiceAddress = "support@contoso.com",
            Sender = sender,
            SenderName = name,
            Subject = "Help",
            Cause = "AutomaticMail",
            Status = EmailQuarantineStatus.Held,
            QuarantinedUtc = new DateTime(2026, 12, 1, 15, 0, 0, DateTimeKind.Utc),
        };
}
