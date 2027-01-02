using System.Globalization;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Credentials;
using CrestApps.OrchardCore.Learning.Credentials.Models;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Certificates;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Skills;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using CrestApps.OrchardCore.Tests.Learning.Moodle.Moves;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Learning.IntegrationTests;

/// <summary>
/// The certificates and badges people received on a Moodle site moved to a running site, where each is still found by
/// the code it was checked by.
/// </summary>
public sealed class MoodleCertificateMoveTests
{
    private const string BadgeCode = "e90f30f419d8ebf4f296dbade702df966813db5a";

    private static readonly string[] _kinds = [MoodleTables.Certificates, MoodleTables.CertificateIssues, MoodleTables.Badges, MoodleTables.BadgeIssues, MoodleLedgerKinds.BadgeCredentials];

    [Fact]
    public async Task CertificatesAndBadges_AreFoundByTheirOldCode()
    {
        // Arrange
        await using var site = await MoodleMoveSite.StartAsync("moodle-certificates", features: [SkillsConstants.Features.IssuedCertificates, CredentialsConstants.Features.DigitalCredentials]);
        var source = CreateSource();
        var answers = new Dictionary<string, string>
        {
            [MoodleCertificateAnswers.For(MoodleTables.Certificates, "1")] = MoodleCertificateAnswers.New,
            [MoodleCertificateAnswers.For(MoodleTables.Certificates, "2")] = MoodleCertificateAnswers.None,
            [MoodleCertificateAnswers.For(MoodleTables.Badges, "1")] = MoodleCertificateAnswers.New,
        };

        await CarryAsync(site, source, MoodleTables.Users);

        // Act
        var predicted = await CarryAllAsync(site, source, answers, isDryRun: true);
        var before = await site.RunAsync(services => services.GetRequiredService<ICertificationRecordService>().PageAsync(new CertificationRecordQuery(), 0, 10));
        var moved = await CarryAllAsync(site, source, answers);
        var again = await CarryAllAsync(site, source, answers);
        var differences = await CompareAsync(site, source);

        // Assert
        Assert.Empty(before.Items);
        Assert.Equal(["customcert 1:Created", "customcert 2:NotCarried:ChosenNot", "customcert_issues 1:Created", "customcert_issues 2:Created", "customcert_issues 3:NotCarried:ChosenNot", "customcert_issues 4:NotCarried:PersonNotBrought", "badge 1:Created", "badge_issued 1:Created", "badge_credentials 1:Created"], moved);
        Assert.Equal(moved, predicted);
        Assert.Equal(moved.Select(line => line.Replace("Created", "Unchanged", StringComparison.Ordinal)), again);
        Assert.Equal(["customcert_issues Unchanged", "customcert_issues Unchanged", "customcert_issues NotCarried", "customcert_issues NotCarried", "badge_issued Unchanged"], differences);

        Assert.Equal("Forklift certificate | Ada Lovelace | 2025-02-11 | - | Valid | moodle.test", await DescribeAsync(site, "LabCert001"));
        Assert.Equal("Safe driver | Ada Lovelace | 2025-02-11 | 2026-02-11 | Expired | Moodle lab", await DescribeAsync(site, BadgeCode));

        var definition = await site.RunAsync(services => services.GetRequiredService<ISession>().Query<ContentItem, ContentItemIndex>(index => index.ContentType == CredentialsConstants.ContentTypes.CredentialDefinition).FirstOrDefaultAsync());
        var part = definition.GetOrCreate<CredentialDefinitionPart>();
        Assert.Equal(("Safe driver", false, "Completed Forklift basics.", 12), (definition.DisplayText, definition.Published, part.Description, part.ValidityMonths));
        Assert.Equal(CredentialsConstants.RuleKinds.CertificationIssued, Assert.Single(part.Rules).Kind);
    }

    [Fact]
    public async Task ACertificate_TakesTheValidityOfTheChosenCertification_AndFollowsMoodleUntilSomebodyChangesItHere()
    {
        // Arrange
        await using var site = await MoodleMoveSite.StartAsync("moodle-certificates-mapped", features: SkillsConstants.Features.Skills);
        var source = CreateSource();
        var certificationId = await site.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<ICertificationManager>();
            var certification = await manager.NewAsync();
            certification.Name = "Forklift license";
            certification.Issuer = "The academy";
            certification.ValidityMonths = 24;
            await manager.CreateAsync(certification);

            return certification.ItemId;
        });
        var answers = new Dictionary<string, string>
        {
            [MoodleCertificateAnswers.For(MoodleTables.Certificates, "1")] = certificationId,
            [MoodleCertificateAnswers.For(MoodleTables.Certificates, "2")] = "gone",
        };

        await CarryAsync(site, source, MoodleTables.Users);

        // Act
        var types = await CarryAsync(site, source, MoodleTables.Certificates, answers);
        await CarryAsync(site, source, MoodleTables.CertificateIssues, answers);
        var first = await DescribeAsync(site, "LabCert001");

        Issue(source, "1", "3", "1", "LabCert001", new DateTime(2025, 3, 1, 12, 0, 0, DateTimeKind.Utc));
        Issue(source, "2", "4", "1", "LabCert002", new DateTime(2025, 3, 1, 12, 0, 0, DateTimeKind.Utc));
        await site.RunAsync(async services =>
        {
            var records = services.GetRequiredService<ICertificationRecordService>();
            var record = Assert.Single(await records.FindByExternalCodeAsync("LabCert002"));

            return await records.RevokeAsync(record.ItemId, "admin", "Lost it");
        });

        var second = await CarryAsync(site, source, MoodleTables.CertificateIssues, answers, only: ["1", "2"]);

        // Assert
        Assert.Equal(["1:Matched", "2:NotCarried:CertificationMissing"], types);
        Assert.Equal("Forklift license | Ada Lovelace | 2025-02-11 | 2027-02-10 | Valid | The academy", first);
        Assert.Equal(["1:Updated", "2:Conflict:ChangedHere"], second);
        Assert.Equal("Forklift license | Ada Lovelace | 2025-03-01 | 2027-02-28 | Valid | The academy", await DescribeAsync(site, "LabCert001"));
        Assert.Contains("| Revoked |", await DescribeAsync(site, "LabCert002"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithoutCertifications_EveryRowSaysWhichFeatureIsOff()
    {
        // Arrange
        await using var site = await MoodleMoveSite.StartAsync("moodle-certificates-off");
        var source = CreateSource();

        await CarryAsync(site, source, MoodleTables.Users);

        // Act
        var moved = await CarryAllAsync(site, source, []);

        // Assert
        Assert.Equal(["customcert 1:NotCarried:FeatureOff", "customcert 2:NotCarried:FeatureOff", "customcert_issues 1:NotCarried:FeatureOff", "customcert_issues 2:NotCarried:FeatureOff", "customcert_issues 3:NotCarried:FeatureOff", "customcert_issues 4:NotCarried:FeatureOff", "badge 1:NotCarried:FeatureOff", "badge_issued 1:NotCarried:FeatureOff"], moved);
    }

    private static StubRecordSource CreateSource()
    {
        var source = new StubRecordSource()
            .AddPerson("3", "ada", "ada@lab.test", ("firstname", "Ada"), ("lastname", "Lovelace"))
            .AddPerson("4", "bruno", "bruno@lab.test", ("firstname", "Bruno"), ("lastname", "Silva"))
            .Add(MoodleTables.Certificates, "1", ("name", "Forklift certificate"), ("course", "2"))
            .Add(MoodleTables.Certificates, "2", ("name", "Attendance"), ("course", "2"))
            .Add(MoodleTables.Badges, "1", ("name", "Safe driver"), ("description", "<p>Completed Forklift basics.</p>"), ("issuername", "Moodle lab"), ("courseid", "2"), ("expireperiod", "31536000"))
            .Add(MoodleTables.BadgeIssues, "1", ("badgeid", "1"), ("userid", "3"), ("uniquehash", BadgeCode), ("dateissued", Seconds(new DateTime(2025, 2, 11, 12, 0, 0, DateTimeKind.Utc))), ("dateexpire", Seconds(new DateTime(2026, 2, 11, 12, 0, 0, DateTimeKind.Utc))));

        Issue(source, "1", "3", "1", "LabCert001", new DateTime(2025, 2, 11, 12, 0, 0, DateTimeKind.Utc));
        Issue(source, "2", "4", "1", "LabCert002", new DateTime(2025, 2, 12, 12, 0, 0, DateTimeKind.Utc));
        Issue(source, "3", "4", "2", "LabCert003", new DateTime(2025, 2, 12, 12, 0, 0, DateTimeKind.Utc));
        Issue(source, "4", "99", "1", "LabCert004", new DateTime(2025, 2, 12, 12, 0, 0, DateTimeKind.Utc));

        return source;
    }

    private static void Issue(StubRecordSource source, string id, string userId, string certificateId, string code, DateTime issuedUtc)
        => source.Add(MoodleTables.CertificateIssues, id, ("customcertid", certificateId), ("userid", userId), ("code", code), ("timecreated", Seconds(issuedUtc)));

    private static string Seconds(DateTime utc)
        => new DateTimeOffset(utc).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);

    private static Task<IReadOnlyList<string>> CarryAsync(MoodleMoveSite site, StubRecordSource source, string kind, Dictionary<string, string> answers = null, bool isDryRun = false, string[] only = null, string runId = null)
        => site.RunAsync(services => MoodleCarrying.CarryAsync(services, kind, source, answers, isDryRun, only, site.AdminId, runId));

    private static async Task<List<string>> CarryAllAsync(MoodleMoveSite site, StubRecordSource source, Dictionary<string, string> answers, bool isDryRun = false)
    {
        var lines = new List<string>();
        // A dry run finds only what it predicted itself.
        var runId = "all-" + Guid.NewGuid().ToString("N")[..8];

        foreach (var kind in _kinds)
        {
            lines.AddRange((await CarryAsync(site, source, kind, answers, isDryRun, runId: runId)).Select(line => $"{kind} {line}"));
        }

        return lines;
    }

    private static Task<List<string>> CompareAsync(MoodleMoveSite site, StubRecordSource source)
        => site.RunAsync(async services =>
        {
            var lines = new List<string>();
            var context = new MoodleCarryContext(new ImportRun { ItemId = "compare", SourceSystem = source.SiteKey }, source.Reopen(), new MoodleAnswers(), services.GetRequiredService<IImportLedger>()) { IsComparison = true };

            foreach (var checker in services.GetServices<IMoodleRecordChecker>().Where(checker => _kinds.Contains(checker.Kind)))
            {
                var records = new List<MoodleRecord>();

                await foreach (var record in checker.ReadAsync(context, TestContext.Current.CancellationToken))
                {
                    records.Add(record);
                }

                lines.AddRange((await checker.PlanAsync(context, records, TestContext.Current.CancellationToken)).Select(plan => $"{checker.Kind} {plan.Outcome}"));
            }

            return lines;
        });

    private static Task<string> DescribeAsync(MoodleMoveSite site, string code)
        => site.RunAsync(async services =>
        {
            var record = Assert.Single(await services.GetRequiredService<ICertificationRecordService>().FindByExternalCodeAsync(code));
            var certification = await services.GetRequiredService<ICertificationManager>().FindByIdAsync(record.CertificationId);

            return FormattableString.Invariant($"{certification.Name} | {record.SubjectName} | {record.IssuedOn:yyyy-MM-dd} | {(record.ExpiresOn is { } day ? day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "-")} | {record.Status} | {record.ExternalIssuer}");
        });
}
