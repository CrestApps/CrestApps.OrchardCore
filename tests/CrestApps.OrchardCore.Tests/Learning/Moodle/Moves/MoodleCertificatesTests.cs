using System.Globalization;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Certificates;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.Localization;
using Moq;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle.Moves;

/// <summary>
/// What the move of certificates takes from Moodle, asks about, and hands to the site.
/// </summary>
public sealed class MoodleCertificatesTests
{
    [Theory]
    [InlineData("31536000", 12)]
    [InlineData("63072000", 24)]
    [InlineData("2592000", 1)]
    [InlineData("86400", 1)]
    [InlineData("0", null)]
    [InlineData(null, null)]
    public async Task ABadge_IsValidForMonths(string seconds, int? months)
    {
        // Arrange
        var record = new MoodleRecord(MoodleTables.Badges, "1", new Dictionary<string, string> { ["name"] = "Badge", ["expireperiod"] = seconds, ["courseid"] = "0" });

        // Act
        var type = await new MoodleBadgeReader().ReadTypeAsync(new StubRecordSource(), record, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(months, type.ValidityMonths);
        Assert.Null(type.CourseId);
    }

    [Fact]
    public async Task TheQuestions_SuggestTheCertificationOfTheSameName_ThenANewOne_AndLeaveOutWhatNobodyHas()
    {
        // Arrange
        var source = new StubRecordSource()
            .Add(MoodleTables.Certificates, "1", ("name", "forklift license"))
            .Add(MoodleTables.Certificates, "2", ("name", "Fire warden"))
            .Add(MoodleTables.CertificateIssues, "1", ("customcertid", "2"), ("userid", "3"))
            .Add(MoodleTables.CertificateIssues, "2", ("customcertid", "2"), ("userid", "4"))
            .Add(MoodleTables.Badges, "1", ("name", "Safe driver"));
        var certifications = new Mock<ICertificationManager>();
        certifications.Setup(manager => manager.GetEnabledAsync(It.IsAny<CancellationToken>())).ReturnsAsync([new Certification { ItemId = "cert", Name = "Forklift license" }]);
        IMoodleCertificateReader[] readers = [new MoodleCustomCertificateReader(), new MoodleBadgeReader()];

        // Act
        var questions = await new MoodleCertificateSection(readers, [certifications.Object], new PlainLocalizer<MoodleCertificateSection>()).GetQuestionsAsync(source, TestContext.Current.CancellationToken);
        var off = await new MoodleCertificateSection(readers, [], new PlainLocalizer<MoodleCertificateSection>()).GetQuestionsAsync(source, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(
            ["certificates:customcert:1 cert 0", "certificates:customcert:2 new 2", "certificates:badge:1 none 0"],
            questions.Select(question => $"{question.Key} {question.Suggestion} {question.Count}"));
        Assert.All(questions, question => Assert.Equal(["new", "cert", "none"], question.Options.Select(option => option.Value)));
        Assert.Empty(off);
    }

    [Fact]
    public async Task TheCertificatesOfAnotherPlugIn_AreMovedThroughItsReader_WithTheirPdfAndWithdrawal()
    {
        // Arrange
        var source = new StubRecordSource()
            .Add(OtherReader.Issues, "7", ("certificateid", "1"), ("userid", "3"))
            .Add(OtherReader.Issues, "8", ("certificateid", "1"), ("userid", "3"), ("timerevoked", "1740000000"));
        var hash = source.AddFile("%PDF"u8.ToArray());
        var ledger = new Mock<IImportLedger>();
        ledger
            .Setup(value => value.FindAsync(It.IsAny<IReadOnlyCollection<ExternalRecordKey>>(), It.IsAny<ImportRun>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<ExternalRecordKey> keys, ImportRun _, CancellationToken _) => keys
                .Where(key => key.Kind != OtherReader.Issues)
                .ToDictionary(key => key, key => new ImportLedgerEntry { Outcome = ImportOutcome.Created, Label = "Ada", Target = new RecordRef("Thing", "here-" + key.Id) }));
        var imported = new List<CertificateImport>();
        var importer = new Mock<ICertificateImporter>();
        importer
            .Setup(value => value.ImportAsync(It.IsAny<CertificateImport>(), It.IsAny<CancellationToken>()))
            .Callback((CertificateImport import, CancellationToken _) => imported.Add(import))
            .ReturnsAsync((CertificateImport import, CancellationToken _) => new CertificateImportResult { Record = import.Record });
        var certifications = new Mock<ICertificationManager>();
        var carrier = new MoodleCertificateCarrier(
            new OtherReader(hash),
            [importer.Object],
            [Mock.Of<ICertificationRecordService>()],
            [certifications.Object],
            new FixedOffsetLocalClock(() => new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), TimeSpan.FromHours(-5)));
        var context = new MoodleCarryContext(new ImportRun { ItemId = "run", SourceSystem = "Moodle/abc" }, source, null, ledger.Object);
        var records = new List<MoodleRecord>();

        await foreach (var record in source.ReadAsync(OtherReader.Issues, TestContext.Current.CancellationToken))
        {
            records.Add(record);
        }

        // Act
        var plans = await carrier.PlanAsync(context, records, TestContext.Current.CancellationToken);
        await carrier.CarryAsync(context, plans, TestContext.Current.CancellationToken);

        // Assert
        Assert.All(plans, plan => Assert.Equal(ImportOutcome.Created, plan.Outcome));
        Assert.Equal(("here-1", "here-3", "Ada", "Moodle/abc", "certificate_issues:7"), (imported[0].Record.CertificationId, imported[0].Record.SubjectId, imported[0].Record.SubjectName, imported[0].Record.Source, imported[0].Record.SourceId));
        Assert.Equal(("old.pdf", 4), (imported[0].DocumentName, imported[0].Document.Length));
        // 3 o'clock at night in UTC is still the day before on this site.
        Assert.Equal(new DateOnly(2025, 2, 10), imported[0].Record.IssuedOn);
        Assert.Equal((CertificationStatus.Valid, CertificationStatus.Revoked), (imported[0].Record.Status, imported[1].Record.Status));
        Assert.NotNull(imported[1].Record.RevokedUtc);
    }

    private sealed class OtherReader(string documentHash) : IMoodleCertificateReader
    {
        public const string Issues = "certificate_issues";

        public string TypeKind => "certificate";

        public string IssueKind => Issues;

        public ValueTask<MoodleCertificateType> ReadTypeAsync(IMoodleRecordSource source, MoodleRecord record, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(new MoodleCertificateType { Name = record.Get("name") });

        public ValueTask<MoodleCertificateIssue> ReadIssueAsync(IMoodleRecordSource source, MoodleRecord record, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(new MoodleCertificateIssue
            {
                TypeId = record.Get("certificateid"),
                Code = "OLD" + record.Id,
                IssuedUtc = new DateTime(2025, 2, 11, 3, 0, 0, DateTimeKind.Utc),
                RevokedUtc = record.GetTimeUtc("timerevoked"),
                DocumentHash = documentHash,
                DocumentName = "old.pdf",
            });
    }

    private sealed class PlainLocalizer<T> : IStringLocalizer<T>
    {
        public LocalizedString this[string name] => new(name, name);

        public LocalizedString this[string name, params object[] arguments] => new(name, string.Format(CultureInfo.InvariantCulture, name, arguments));

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }
}
