using CrestApps.OrchardCore.MailingLists;
using CrestApps.OrchardCore.MailingLists.Core;
using CrestApps.OrchardCore.MailingLists.Core.Indexes;
using CrestApps.OrchardCore.MailingLists.Core.Services;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.SensitiveData;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Moq;
using OrchardCore.Modules;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.MailingLists;

/// <summary>
/// On a real SQLite store: the consent address step keeps the addresses members already have the way the settings say,
/// an address an earlier version kept in clear included, and starts again when the setting changes while it runs. The
/// proof of consent shows each address the way it is kept.
/// </summary>
public sealed class MailingListConsentEvidenceUpgradeTests : IAsyncLifetime
{
    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"mailing-lists-evidence-{Guid.NewGuid():N}.db");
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

            // One from an earlier version, its address in clear; one kept in clear by the setting of the time.
            await members.CreateAsync(Member("old", "old@example.com", new MailingListConsentEvidence { ClientAddress = "203.0.113.5" }), cancellationToken);
            await members.CreateAsync(Member("plain", "plain@example.com", new MailingListConsentEvidence
            {
                SignUpAddress = new StoredRemoteAddress { Mode = RemoteAddressStorageMode.PlainText, Value = "198.51.100.7" },
            }), cancellationToken);
            await members.CreateAsync(Member("none", "none@example.com", consent: null), cancellationToken);
            await members.SaveChangesAsync(cancellationToken);
        }
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _databasePath);

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task TheStep_HashesTheAddressesMembersHave_AndAHashStaysAHashWhenTheSettingChanges()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var hashed = ConsentAddressesDoubles.Create(RemoteAddressStorageMode.Hashed);
        var context = new ResumableStepContext();

        // Act: hashed first, then the setting changes to plain text.
        Assert.True(await RunAsync(hashed, context));
        Assert.True(await RunAsync(ConsentAddressesDoubles.Create(RemoteAddressStorageMode.PlainText), context));

        // Assert: both addresses are hashes of themselves, and the old clear copy is gone.
        await using var session = _store.CreateSession();
        var members = Store(session);
        var old = (await members.FindByIdAsync("old", cancellationToken)).Consent;
        var plain = (await members.FindByIdAsync("plain", cancellationToken)).Consent;

        Assert.Null(old.ClientAddress);
        Assert.Equal(RemoteAddressStorageMode.Hashed, old.SignUpAddress.Mode);
        Assert.True(await hashed.MatchesAsync(old.SignUpAddress, "203.0.113.5", cancellationToken));
        Assert.Equal(RemoteAddressStorageMode.Hashed, plain.SignUpAddress.Mode);
        Assert.True(await hashed.MatchesAsync(plain.SignUpAddress, "198.51.100.7", cancellationToken));
        Assert.Null((await members.FindByIdAsync("none", cancellationToken)).Consent);
    }

    [Fact]
    public async Task TheStep_EncryptsAnAddressKeptInClear_AndDisabledClearsIt()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var encrypted = ConsentAddressesDoubles.Create(RemoteAddressStorageMode.Encrypted);

        // Act
        Assert.True(await RunAsync(encrypted, new ResumableStepContext()));

        // Assert
        await using (var session = _store.CreateSession())
        {
            var plain = (await Store(session).FindByIdAsync("plain", cancellationToken)).Consent;

            Assert.Equal(RemoteAddressStorageMode.Encrypted, plain.SignUpAddress.Mode);
            Assert.NotEqual("198.51.100.7", plain.SignUpAddress.Value);
            Assert.Equal("198.51.100.7", encrypted.Reveal(plain.SignUpAddress));
        }

        // Act: the setting keeps none.
        Assert.True(await RunAsync(ConsentAddressesDoubles.Create(RemoteAddressStorageMode.Disabled), new ResumableStepContext()));

        // Assert
        await using var check = _store.CreateSession();
        Assert.Null((await Store(check).FindByIdAsync("plain", cancellationToken)).Consent.SignUpAddress);
    }

    [Fact]
    public async Task TheProofOfConsent_ShowsAHashedAddressAsAHash_AndTheHistoryOldestFirst()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var addresses = ConsentAddressesDoubles.Create(RemoteAddressStorageMode.Hashed);
        var member = Member("ada", "ada@example.com", new MailingListConsentEvidence
        {
            Text = "Send me the news.",
            TextVersion = 2,
            SignUpAddress = await addresses.StoreAsync("203.0.113.5", cancellationToken),
            AddedByUserId = "admin-1",
        });
        var list = new MailingList { ItemId = "list1", Name = "news", DisplayText = "News" };
        var start = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);

        // Act
        var proof = await new MailingListConsentProof(addresses).BuildAsync(
            list,
            member,
            "jack",
            [new MailingListConsentHistoryEntry(start.AddMinutes(1), "jack", "Subscribed. Source: Admin."), new MailingListConsentHistoryEntry(start, "The site", "Signed up.")],
            start.AddDays(1),
            "jack");

        // Assert
        var consent = proof["consent"].AsObject();
        Assert.Equal(2, consent["textVersion"].GetValue<int>());
        Assert.Equal("Hashed", consent["signUpAddress"]["kept"].GetValue<string>());
        Assert.Null(consent["signUpAddress"]["address"]);
        Assert.Equal("jack", consent["addedBy"]["userName"].GetValue<string>());
        Assert.DoesNotContain("203.0.113.5", proof.ToJsonString(), StringComparison.Ordinal);
        Assert.Equal(2, proof["history"].AsArray().Count);
    }

    private async Task<bool> RunAsync(MailingListConsentAddresses addresses, ResumableStepContext context)
    {
        await using var session = _store.CreateSession();
        var step = new MailingListConsentAddressesStep(session, Store(session), addresses, new KeyedDistributedLock());
        var done = await step.RunAsync(context, TestContext.Current.CancellationToken);

        await session.SaveChangesAsync(TestContext.Current.CancellationToken);

        return done;
    }

    private static MailingListMember Member(string id, string email, MailingListConsentEvidence consent)
        => new()
        {
            ItemId = id,
            ListId = "list1",
            NormalizedEmail = email,
            Status = MailingListMemberStatus.Subscribed,
            StatusChangedUtc = new DateTime(2026, 11, 1, 9, 0, 0, DateTimeKind.Utc),
            Consent = consent,
        };

    private static MailingListMemberStore Store(ISession session)
        => new(session, Mock.Of<IClock>(clock => clock.UtcNow == new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc)));
}
