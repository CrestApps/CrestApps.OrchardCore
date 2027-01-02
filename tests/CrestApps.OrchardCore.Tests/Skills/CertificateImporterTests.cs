using System.Text;
using CrestApps.OrchardCore.Attachments;
using CrestApps.OrchardCore.Attachments.Core.Indexes;
using CrestApps.OrchardCore.Attachments.Core.Services;
using CrestApps.OrchardCore.Attachments.Services;
using CrestApps.OrchardCore.Skills;
using CrestApps.OrchardCore.Skills.Core.Indexes;
using CrestApps.OrchardCore.Skills.Core.Services;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Skills;

/// <summary>
/// Certificates another system issued: they keep their issuer, code and dates, nobody is told of them, no number of the
/// site is spent, and the daily check says nothing about days that passed before the move.
/// </summary>
public sealed class CertificateImporterTests
{
    private static readonly byte[] _pdf = Encoding.ASCII.GetBytes("%PDF-1.7\n1 0 obj\n<<>>\nendobj\n");

    [Fact]
    public async Task ImportAsync_KeepsTheIssuerAndCode_TellsNobody_AndSpendsNoNumber()
    {
        // Arrange
        var heard = new HeardObserver();
        await using var harness = await CreateHarnessAsync(services => services.AddSingleton<ICertificationRecordObserver>(heard));
        var cpr = await harness.AddCertificationAsync("CPR", certification => certification.GenerateNumbers = true);

        // Act
        var result = await ImportAsync(harness, Record(cpr.ItemId, "ana", "1", " aB12cd34Ef "));
        var issued = await harness.RunAsync(services => services.GetRequiredService<ICertificateIssuer>().IssueAsync(new CertificateIssueRequest
        {
            CertificationId = cpr.ItemId,
            Subject = SkillSubject.User("ben"),
            Source = "Test",
            SourceId = "1",
            IssuedOn = SkillsTestHarness.Today,
        }));

        // Assert
        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        Assert.True(result.Created);
        Assert.Equal("aB12cd34Ef", result.Record.ExternalCode);
        Assert.Equal("Old academy", result.Record.ExternalIssuer);
        Assert.Null(result.Record.Number);
        Assert.Null(result.Record.VerificationCode);
        Assert.EndsWith("000001", issued.Record.Number, StringComparison.Ordinal);
        Assert.Equal([issued.Record.ItemId], heard.Records);
    }

    [Fact]
    public async Task ImportAsync_Again_UpdatesTheSameCertificate()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        var cpr = await harness.AddCertificationAsync("CPR");

        // Act
        var first = await ImportAsync(harness, Record(cpr.ItemId, "ana", "1", "CODE-1"));
        var again = Record(cpr.ItemId, "ana", "1", "CODE-1");

        again.Status = CertificationStatus.Revoked;
        again.RevokedUtc = SkillsTestHarness.Now.AddDays(-20);
        again.RevokedReason = "Exam voided";

        var second = await ImportAsync(harness, again);
        var found = await FindAsync(harness, "CODE-1");

        // Assert
        Assert.False(second.Created);
        Assert.Equal(first.Record.ItemId, second.Record.ItemId);
        var record = Assert.Single(found);
        Assert.Equal(CertificationStatus.Revoked, record.Status);
        Assert.Equal("Exam voided", record.RevokedReason);
        Assert.Equal(SkillsTestHarness.Now.AddDays(-20), record.RevokedUtc);
    }

    [Fact]
    public async Task FindByExternalCodeAsync_TellsTwoSystemsWithTheSameCodeApart()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        var cpr = await harness.AddCertificationAsync("CPR");
        var other = Record(cpr.ItemId, "ben", "1", "SAME");

        other.Source = "other-system";
        other.ExternalIssuer = "Another academy";

        // Act
        await ImportAsync(harness, Record(cpr.ItemId, "ana", "1", "SAME"));
        await ImportAsync(harness, other);
        var found = await FindAsync(harness, "SAME");

        // Assert
        Assert.Equal(["Another academy", "Old academy"], found.Select(record => record.ExternalIssuer).Order());
    }

    [Fact]
    public async Task FindByExternalCodeAsync_TakesAnotherCase_ButPrefersTheExactCode()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        var cpr = await harness.AddCertificationAsync("CPR");

        await ImportAsync(harness, Record(cpr.ItemId, "ana", "1", "aBc"));
        await ImportAsync(harness, Record(cpr.ItemId, "ben", "2", "AbC"));
        await ImportAsync(harness, Record(cpr.ItemId, "cara", "3", "other"));

        // Act
        var exact = await FindAsync(harness, "aBc");
        var loose = await FindAsync(harness, " ABC ");
        var unknown = await FindAsync(harness, "nope");
        var tooLong = await FindAsync(harness, new string('a', SkillsConstants.ExternalCodeLength + 1));

        // Assert
        Assert.Equal("ana", Assert.Single(exact).SubjectId);
        Assert.Equal(2, loose.Count);
        Assert.Empty(unknown);
        Assert.Empty(tooLong);
    }

    [Fact]
    public async Task TheDailyCheck_SaysNothingOfDaysThatPassedBeforeTheMove_AndSendsTheRemindersStillToCome()
    {
        // Arrange
        var observer = new ExpiryObserver();
        await using var harness = await CreateHarnessAsync(services => services.AddSingleton<ICertificationExpiryObserver>(observer));
        var cpr = await harness.AddCertificationAsync("CPR", certification => certification.ReminderDays = [60, 30, 7]);
        var lastYear = Record(cpr.ItemId, "ana", "1", "A");
        var tenDays = Record(cpr.ItemId, "ben", "2", "B");

        lastYear.ExpiresOn = SkillsTestHarness.Today.AddYears(-1);
        tenDays.ExpiresOn = SkillsTestHarness.Today.AddDays(10);

        // Act
        var expired = await ImportAsync(harness, lastYear);
        var expiring = await ImportAsync(harness, tenDays);

        await CheckAsync(harness, SkillsTestHarness.Today);
        await CheckAsync(harness, SkillsTestHarness.Today.AddDays(2));
        var before = observer.Heard.ToArray();

        await CheckAsync(harness, SkillsTestHarness.Today.AddDays(3));
        await CheckAsync(harness, SkillsTestHarness.Today.AddDays(4));
        await CheckAsync(harness, SkillsTestHarness.Today.AddDays(11));

        // Assert
        Assert.Equal(CertificationStatus.Expired, expired.Record.Status);
        Assert.Equal(CertificationStatus.Valid, expiring.Record.Status);
        Assert.Empty(before);
        Assert.Equal([$"expiring {expiring.Record.ItemId} 7", $"expired {expiring.Record.ItemId}"], observer.Heard);
    }

    [Fact]
    public async Task ImportAsync_RefusesACertificateWithoutHolderCertificationIssuerOrAShortEnoughCode()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        var record = Record("missing", null, null, new string('x', SkillsConstants.ExternalCodeLength + 1));

        record.ExternalIssuer = null;
        record.ExpiresOn = record.IssuedOn.Value.AddDays(-1);

        // Act
        var result = await ImportAsync(harness, record);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Equal(5, result.Errors.Count);
        Assert.Null(result.Record);
    }

    [Fact]
    public async Task ImportAsync_KeepsTheOriginalAsAPrivateFile_AndReplacesItNextTime()
    {
        // Arrange
        var files = new InMemoryAttachmentFileStore();
        await using var harness = await SkillsTestHarness.CreateAsync(
            services =>
            {
                services.AddAttachmentsCore();
                services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
                services.AddSingleton<IAttachmentFileStore>(files);
                AddClock(services);
            },
            AttachmentsIndexSchema.CreateAsync,
            [new AttachmentIndexProvider()],
            [AttachmentsConstants.CollectionName]);
        var cpr = await harness.AddCertificationAsync("CPR", certification => certification.RequiresDocument = true);

        // Act
        var withoutCopy = await ImportAsync(harness, Record(cpr.ItemId, "ben", "2", "B"));
        var first = await ImportAsync(harness, Record(cpr.ItemId, "ana", "1", "A"), _pdf);
        var firstDocument = first.Record.DocumentId;
        var second = await ImportAsync(harness, Record(cpr.ItemId, "ana", "1", "A"), _pdf);
        var third = await ImportAsync(harness, Record(cpr.ItemId, "ana", "1", "A"));

        // Assert: what another system issued needs no copy here to count.
        Assert.True(withoutCopy.Succeeded, string.Join(" ", withoutCopy.Errors));
        Assert.Empty(first.DocumentErrors);
        Assert.NotNull(firstDocument);
        Assert.NotEqual(firstDocument, second.Record.DocumentId);
        Assert.Equal(second.Record.DocumentId, third.Record.DocumentId);
        Assert.Single(files.Files);
    }

    [Fact]
    public async Task TheMigration_KeepsTheCertificatesAlreadyThere()
    {
        // Arrange: the table as version 6 left it, with a certificate in it.
        await using var harness = await CreateHarnessAsync();
        var cpr = await harness.AddCertificationAsync("CPR");
        var existing = await SkillsTests.SaveRecordAsync(harness, SkillSubject.User("ben"), cpr.ItemId, SkillsTestHarness.Today, CertificationStatus.Valid);

        await AlterAsync(harness, schema => schema.AlterIndexTableAsync<CertificationRecordIndex>(table =>
        {
            table.DropIndex("IDX_CertificationRecordIndex_ExternalCode");
            table.DropColumn("ExternalCode");
        }, collection: SkillsConstants.CollectionName));

        // Act
        await AlterAsync(harness, SkillsIndexSchema.AddExternalCodeColumnAsync);
        await ImportAsync(harness, Record(cpr.ItemId, "ana", "1", "NEW"));
        var kept = await harness.RunAsync(services => services.GetRequiredService<ICertificationRecordService>().GetForSubjectAsync(SkillSubject.User("ben")), commit: false);
        var found = await FindAsync(harness, "NEW");

        // Assert
        Assert.Equal(existing.ItemId, Assert.Single(kept).ItemId);
        Assert.Equal("ana", Assert.Single(found).SubjectId);
    }

    private static async Task AlterAsync(SkillsTestHarness harness, Func<ISchemaBuilder, Task> change)
    {
        await using var session = harness.Store.CreateSession();
        var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);

        await change(new SchemaBuilder(harness.Store.Configuration, transaction));
        await transaction.CommitAsync(TestContext.Current.CancellationToken);
    }

    private static Task<SkillsTestHarness> CreateHarnessAsync(Action<IServiceCollection> configure = null)
        => SkillsTestHarness.CreateAsync(services =>
        {
            services.AddNumberSequence();
            AddClock(services);
            configure?.Invoke(services);
        });

    private static void AddClock(IServiceCollection services)
        => services.AddSingleton<ILocalClock>(new FixedOffsetLocalClock(() => SkillsTestHarness.Now, TimeSpan.Zero));

    private static CertificationRecord Record(string certificationId, string userId, string sourceId, string code)
        => new()
        {
            CertificationId = certificationId,
            SubjectKind = SkillSubjectKind.User,
            SubjectId = userId,
            SubjectName = "Ana Lima",
            Status = CertificationStatus.Valid,
            IssuedOn = SkillsTestHarness.Today.AddYears(-2),
            Source = "old-system",
            SourceId = sourceId,
            ExternalCode = code,
            ExternalIssuer = "Old academy",
        };

    private static Task<CertificateImportResult> ImportAsync(SkillsTestHarness harness, CertificationRecord record, byte[] document = null)
        => harness.RunAsync(services => services.GetRequiredService<ICertificateImporter>().ImportAsync(new CertificateImport
        {
            Record = record,
            DocumentName = document is null ? null : "original.pdf",
            Document = document,
        }));

    private static Task<IReadOnlyList<CertificationRecord>> FindAsync(SkillsTestHarness harness, string code)
        => harness.RunAsync(services => services.GetRequiredService<ICertificationRecordService>().FindByExternalCodeAsync(code), commit: false);

    private static Task CheckAsync(SkillsTestHarness harness, DateOnly today)
        => harness.RunAsync(services => services.GetRequiredService<SkillsDailyCheck>().RunAsync(today));

    private sealed class HeardObserver : ICertificationRecordObserver
    {
        public List<string> Records { get; } = [];

        public Task IssuedAsync(CertificationRecordContext context, CancellationToken cancellationToken = default) => HearAsync(context);

        public Task RenewedAsync(CertificationRecordContext context, CancellationToken cancellationToken = default) => HearAsync(context);

        public Task RevokedAsync(CertificationRecordContext context, CancellationToken cancellationToken = default) => HearAsync(context);

        private Task HearAsync(CertificationRecordContext context)
        {
            Records.Add(context.Record.ItemId);

            return Task.CompletedTask;
        }
    }

    private sealed class ExpiryObserver : ICertificationExpiryObserver
    {
        public List<string> Heard { get; } = [];

        public Task ExpiringAsync(CertificationRecord record, Certification certification, int daysBefore, CancellationToken cancellationToken = default)
        {
            Heard.Add($"expiring {record.ItemId} {daysBefore}");

            return Task.CompletedTask;
        }

        public Task ExpiredAsync(CertificationRecord record, Certification certification, CancellationToken cancellationToken = default)
        {
            Heard.Add($"expired {record.ItemId}");

            return Task.CompletedTask;
        }
    }
}
