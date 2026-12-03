using CrestApps.OrchardCore.PhoneNumbers;
using CrestApps.OrchardCore.PhoneNumbers.Core.Indexes;
using CrestApps.OrchardCore.PhoneNumbers.Core.Models;
using CrestApps.OrchardCore.PhoneNumbers.Core.Services;
using CrestApps.OrchardCore.PhoneNumbers.Verifications.Indexes;
using CrestApps.OrchardCore.PhoneNumbers.Verifications.Services;
using CrestApps.OrchardCore.Tests.Utilities;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Entities;
using OrchardCore.Settings;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;
using ISession = YesSql.ISession;
using IStore = YesSql.IStore;
using StoreFactory = YesSql.StoreFactory;

namespace CrestApps.OrchardCore.Tests.Modules.PhoneNumbers.Verifications;

/// <summary>
/// Pins the re-queueing the phone number verification records page moved into
/// <see cref="PhoneNumberVerificationRecordsService"/>: only records with a verification part are re-queued, their failures
/// cleared and marked pending, and "retry all failed" finds the failed records, on a real SQLite store.
/// </summary>
public sealed class PhoneNumberVerificationRecordsServiceTests : IAsyncLifetime
{
    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"phone-verification-records-{Guid.NewGuid():N}.db");
    private IStore _store;

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
    {
        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_databasePath};Pooling=False"));
        _store.RegisterIndexes([new ContentItemIndexProvider(), new PhoneNumberVerificationPartIndexProvider()]);
        await _store.InitializeAsync(TestContext.Current.CancellationToken);

        await using (var session = _store.CreateSession())
        {
            var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
            var schemaBuilder = new SchemaBuilder(_store.Configuration, transaction);

            await schemaBuilder.CreateMapIndexTableAsync<ContentItemIndex>(table => table
                .Column<string>("ContentItemId", column => column.WithLength(26))
                .Column<string>("ContentItemVersionId", column => column.WithLength(26))
                .Column<bool>("Published")
                .Column<bool>("Latest")
                .Column<string>("ContentType", column => column.WithLength(255))
                .Column<DateTime>("ModifiedUtc")
                .Column<DateTime>("PublishedUtc")
                .Column<DateTime>("CreatedUtc")
                .Column<string>("Owner", column => column.WithLength(255))
                .Column<string>("Author", column => column.WithLength(255))
                .Column<string>("DisplayText", column => column.WithLength(255)));

            await schemaBuilder.CreateMapIndexTableAsync<PhoneNumberVerificationPartIndex>(table => table
                .Column<string>("ContentItemId", column => column.WithLength(26))
                .Column<string>("PhoneNumber", column => column.WithLength(50))
                .Column<string>("NormalizedPhoneNumber", column => column.WithLength(30))
                .Column<bool>("IsVerified", column => column.NotNull().WithDefault(false))
                .Column<PhoneNumberVerificationStatus>("VerificationStatus")
                .Column<string>("VerificationProvider", column => column.WithLength(64))
                .Column<DateTime>("LastVerifiedUtc")
                .Column<DateTime>("NextVerificationDueUtc")
                .Column<int>("FailedAttemptCount", column => column.NotNull().WithDefault(0))
                .Column<DateTime>("LastAttemptUtc")
                .Column<string>("CountryCode", column => column.WithLength(2))
                .Column<string>("Carrier", column => column.WithLength(128))
                .Column<bool>("IsMobile", column => column.NotNull().WithDefault(false))
                .Column<bool>("IsLandline", column => column.NotNull().WithDefault(false))
                .Column<bool>("IsVoip", column => column.NotNull().WithDefault(false))
                .Column<string>("LineStatus", column => column.WithLength(32)));

            await transaction.CommitAsync(TestContext.Current.CancellationToken);
        }

        await using (var session = _store.CreateSession())
        {
            await session.SaveAsync(Contact("verified", "+15125550100", PhoneNumberVerificationStatus.Verified, failedAttempts: 0), cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveAsync(Contact("failed", "+15125550101", PhoneNumberVerificationStatus.Failed, failedAttempts: 1, lastError: "Busy"), cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveAsync(Contact("exhausted", "+15125550102", PhoneNumberVerificationStatus.Failed, failedAttempts: 3, lastError: "Busy"), cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveAsync(new ContentItem { ContentItemId = "plain", ContentItemVersionId = "plain-v1", ContentType = "Article", Latest = true, Published = true }, cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _databasePath);

        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// The records asked for are re-queued once each: marked pending with their failures, error and due date cleared;
    /// an unknown id, a blank one and an item without a verification part are skipped, and other records stay as they
    /// were.
    /// </summary>
    [Fact]
    public async Task RequeueAsync_RequeuesOnlyTheRecordsAskedFor()
    {
        // Arrange

        // Act
        var requeued = await InSessionAsync(service => service.RequeueAsync(["failed", "exhausted", "failed", "", null, "missing", "plain"], processAfterRequest: false));

        // Assert
        Assert.Equal(["exhausted", "failed"], requeued.Order(StringComparer.Ordinal));
        var failed = await ReadPartAsync("failed");
        Assert.Equal(PhoneNumberVerificationStatus.Unverified, failed.VerificationStatus);
        Assert.Equal(0, failed.FailedAttemptCount);
        Assert.Null(failed.LastError);
        Assert.Null(failed.NextVerificationDueUtc);
        Assert.Equal(PhoneNumberVerificationStatus.Unverified, (await ReadPartAsync("exhausted")).VerificationStatus);
        Assert.Equal(PhoneNumberVerificationStatus.Verified, (await ReadPartAsync("verified")).VerificationStatus);
        Assert.False(await HasPartAsync("plain"));
    }

    /// <summary>
    /// Nothing to re-queue returns nothing and changes nothing.
    /// </summary>
    [Fact]
    public async Task RequeueAsync_NoIds_RequeuesNothing()
    {
        // Arrange

        // Act
        var requeued = await InSessionAsync(service => service.RequeueAsync(["", null], processAfterRequest: false));

        // Assert
        Assert.Empty(requeued);
        Assert.Equal(PhoneNumberVerificationStatus.Failed, (await ReadPartAsync("failed")).VerificationStatus);
    }

    /// <summary>
    /// "Retry all failed" finds every failed record, the exhausted ones included, narrowed by a search in the number.
    /// </summary>
    [Fact]
    public async Task GetFailedContentItemIdsAsync_FindsTheFailedRecords()
    {
        // Arrange

        // Act
        var all = await InSessionAsync(service => service.GetFailedContentItemIdsAsync(null));
        var searched = await InSessionAsync(service => service.GetFailedContentItemIdsAsync("0102"));

        // Assert
        Assert.Equal(["exhausted", "failed"], all.Order(StringComparer.Ordinal));
        Assert.Equal(["exhausted"], searched);
    }

    /// <summary>
    /// The records page counts a record as exhausted after the configured number of failures, or the default when none
    /// is configured.
    /// </summary>
    [Theory]
    [InlineData(5, 5)]
    [InlineData(0, PhoneNumberVerificationsSettings.DefaultMaxVerificationAttempts)]
    public async Task GetMaxAttemptsAsync_UsesTheSettingOrTheDefault(int configured, int expected)
    {
        // Arrange

        // Act
        var maxAttempts = await InSessionAsync(service => service.GetMaxAttemptsAsync(), configured);

        // Assert
        Assert.Equal(expected, maxAttempts);
    }

    private static ContentItem Contact(string id, string number, PhoneNumberVerificationStatus status, int failedAttempts, string lastError = null)
    {
        var contact = new ContentItem
        {
            ContentItemId = id,
            ContentItemVersionId = id + "-v1",
            ContentType = "Contact",
            DisplayText = "Contact " + id,
            Published = true,
            Latest = true,
            CreatedUtc = new DateTime(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc),
        };

        contact.Alter<PhoneNumberVerificationPart>(part =>
        {
            part.PhoneNumber = number;
            part.NormalizedPhoneNumber = number;
            part.VerificationStatus = status;
            part.FailedAttemptCount = failedAttempts;
            part.LastError = lastError;
            part.LastAttemptUtc = new DateTime(2026, 11, 2, 12, 0, 0, DateTimeKind.Utc);
            part.NextVerificationDueUtc = new DateTime(2026, 11, 9, 12, 0, 0, DateTimeKind.Utc);
        });

        return contact;
    }

    private async Task<T> InSessionAsync<T>(Func<PhoneNumberVerificationRecordsService, Task<T>> work, int maxAttempts = 3)
    {
        var site = new SiteSettings();
        site.Put(new PhoneNumberVerificationsSettings { MaxVerificationAttempts = maxAttempts });
        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site);

        await using var session = _store.CreateSession();
        var result = await work(new PhoneNumberVerificationRecordsService(session, siteService.Object));
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);

        return result;
    }

    private async Task<PhoneNumberVerificationPart> ReadPartAsync(string contentItemId)
    {
        await using var session = _store.CreateSession();
        var item = await session.Query<ContentItem, ContentItemIndex>(index => index.ContentItemId == contentItemId && index.Latest).FirstOrDefaultAsync(TestContext.Current.CancellationToken);

        return item.TryGet<PhoneNumberVerificationPart>(out var part) ? part : null;
    }

    private async Task<bool> HasPartAsync(string contentItemId)
    {
        await using var session = _store.CreateSession();
        var item = await session.Query<ContentItem, ContentItemIndex>(index => index.ContentItemId == contentItemId && index.Latest).FirstOrDefaultAsync(TestContext.Current.CancellationToken);

        return item.Has<PhoneNumberVerificationPart>();
    }
}
