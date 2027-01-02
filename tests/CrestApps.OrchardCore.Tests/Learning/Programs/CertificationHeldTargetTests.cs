using CrestApps.OrchardCore.Learning.Programs;
using CrestApps.OrchardCore.Learning.Programs.Core;
using CrestApps.OrchardCore.Learning.Programs.Models;
using CrestApps.OrchardCore.Learning.Programs.Services;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Learning.Programs;

/// <summary>
/// Required learning of a certification held: completed for the people who hold a valid certificate, started for the
/// people whose certificate waits for a check, and completed as soon as a certificate is checked.
/// </summary>
public sealed class CertificationHeldTargetTests
{
    private const string FirstAid = "first-aid";

    [Fact]
    public async Task RunAsync_CompletesItForHolders_StartsItForPendingCertificates_AndCompletesItWhenACertificateIsChecked()
    {
        // Arrange
        var compliance = new FakeCompliance();
        var h = await ProgramsHarness.CreateAsync(services => AddTarget(services, compliance));

        h.Audiences["coaches"] = ["ana", "ben", "cid"];
        compliance.Held["ana"] = Record("ana", CertificationStatus.Valid);
        compliance.Pending["ben"] = Record("ben", CertificationStatus.Pending);

        var requirement = new LearningRequirement
        {
            Name = "Coaches hold first aid",
            TargetKind = ProgramsConstants.TargetKinds.CertificationHeld,
            TargetId = FirstAid,
            AudienceName = "coaches",
            DueRule = RequiredLearningDueRule.DaysAfterRequired,
            DueDays = 30,
        };
        var errors = await h.RunAsync(services => services.GetRequiredService<IRequiredLearningService>().SaveAsync(requirement));

        // Act
        var run = await h.RunAsync(services => services.GetRequiredService<IRequiredLearningService>().RunAsync(requirement.ItemId, "admin"));
        var afterRun = await StatesAsync(h, requirement.ItemId);

        // Cid's certificate is checked: the record observers hear about it after the commit.
        var record = Record("cid", CertificationStatus.Valid);

        compliance.Held["cid"] = record;
        await h.RunAsync(async services =>
        {
            foreach (var observer in services.GetServices<ICertificationRecordObserver>())
            {
                await observer.VerifiedAsync(new CertificationRecordContext { Record = record, Actor = "reviewer" });
            }
        });
        var afterCheck = await StatesAsync(h, requirement.ItemId);

        // Assert
        Assert.Empty(errors);
        Assert.Equal(3, run.Covered);
        Assert.Equal(RequiredLearningState.Completed, afterRun["ana"].State);
        Assert.Equal(compliance.Held["ana"].VerifiedUtc, afterRun["ana"].CompletedUtc);
        Assert.Equal(RequiredLearningState.InProgress, afterRun["ben"].State);
        Assert.Equal(RequiredLearningState.Required, afterRun["cid"].State);
        Assert.Null(afterRun["cid"].StartError);
        Assert.Equal(RequiredLearningState.Completed, afterCheck["cid"].State);
        Assert.Contains("completed:cid", h.Observer.Events);
    }

    [Fact]
    public async Task RunAsync_RequiresItAgain_OfSomeoneWhoseCertificateEnded()
    {
        // Arrange
        var compliance = new FakeCompliance();
        var h = await ProgramsHarness.CreateAsync(services => AddTarget(services, compliance));

        h.Audiences["coaches"] = ["ana", "ben"];
        compliance.Held["ana"] = Record("ana", CertificationStatus.Valid);
        compliance.Held["ben"] = Record("ben", CertificationStatus.Valid);

        var requirement = new LearningRequirement
        {
            Name = "Coaches hold first aid",
            TargetKind = ProgramsConstants.TargetKinds.CertificationHeld,
            TargetId = FirstAid,
            AudienceName = "coaches",
            DueRule = RequiredLearningDueRule.DaysAfterRequired,
            DueDays = 30,
        };

        await h.RunAsync(services => services.GetRequiredService<IRequiredLearningService>().SaveAsync(requirement));
        await h.RunAsync(services => services.GetRequiredService<IRequiredLearningService>().RunAsync(requirement.ItemId, "admin"));

        // Act: Ana's certificate expires a year later.
        h.Clock.UtcNow = h.Clock.UtcNow.AddYears(1);
        compliance.Held.Remove("ana");

        var preview = await h.RunAsync(services => services.GetRequiredService<IRequiredLearningService>().PreviewRunAsync(requirement.ItemId));
        var run = await h.RunAsync(services => services.GetRequiredService<IRequiredLearningService>().RunAsync(requirement.ItemId, "admin"));
        var states = await StatesAsync(h, requirement.ItemId);

        // Assert
        Assert.Equal(["ana"], preview.Required.Select(person => person.UserId));
        Assert.Equal((2, 1, 0), (run.Covered, run.Added, run.Removed));
        Assert.Equal(RequiredLearningState.Required, states["ana"].State);
        Assert.Null(states["ana"].CompletedUtc);
        Assert.Equal(h.Clock.UtcNow.Date.AddDays(31).AddSeconds(-1), states["ana"].DueUtc);
        Assert.Equal(RequiredLearningState.Completed, states["ben"].State);
    }

    [Fact]
    public async Task SaveAsync_RefusesACertificationThatDoesNotExist()
    {
        // Arrange
        var h = await ProgramsHarness.CreateAsync(services => AddTarget(services, new FakeCompliance()));

        h.Audiences["coaches"] = ["ana"];

        // Act
        var errors = await h.RunAsync(services => services.GetRequiredService<IRequiredLearningService>().SaveAsync(new LearningRequirement
        {
            Name = "Coaches hold a missing certification",
            TargetKind = ProgramsConstants.TargetKinds.CertificationHeld,
            TargetId = "missing",
            AudienceName = "coaches",
        }));
        var options = await h.RunAsync(services => services.GetServices<IRequiredLearningTarget>().Single(target => target.Kind == ProgramsConstants.TargetKinds.CertificationHeld).GetOptionsAsync());

        // Assert
        Assert.Single(errors);
        Assert.Equal(FirstAid, Assert.Single(options).Id);
        Assert.Equal("First aid", options[0].DisplayText);
    }

    private static void AddTarget(IServiceCollection services, FakeCompliance compliance)
    {
        var firstAid = new Certification { ItemId = FirstAid, Name = "First aid", Enabled = true };
        var certifications = new Mock<ICertificationManager>();

        certifications.Setup(manager => manager.FindByIdAsync(FirstAid, It.IsAny<CancellationToken>())).ReturnsAsync(firstAid);
        certifications.Setup(manager => manager.GetEnabledAsync(It.IsAny<CancellationToken>())).ReturnsAsync([firstAid]);

        services.AddSingleton(certifications.Object);
        services.AddSingleton<ICertificationComplianceService>(compliance);
        services.AddRequiredLearningCertificationHeldTarget();
    }

    private static CertificationRecord Record(string userId, CertificationStatus status) => new()
    {
        ItemId = $"{userId}-record",
        SubjectKind = SkillSubjectKind.User,
        SubjectId = userId,
        CertificationId = FirstAid,
        Status = status,
        VerifiedUtc = status == CertificationStatus.Valid ? new DateTime(2026, 10, 1, 9, 0, 0, DateTimeKind.Utc) : null,
    };

    private static Task<Dictionary<string, RequiredLearningAssignment>> StatesAsync(ProgramsHarness h, string requirementId)
        => h.RunAsync(async services => (await services.GetRequiredService<IRequiredLearningService>().PageAsync(requirementId, null, 0, 10)).Items.ToDictionary(item => item.UserId));

    private sealed class FakeCompliance : ICertificationComplianceService
    {
        public Dictionary<string, CertificationRecord> Held { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, CertificationRecord> Pending { get; } = new(StringComparer.Ordinal);

        public Task<CertificationHolding> GetHoldingAsync(string userId, string certificationId, CancellationToken cancellationToken = default)
            => Task.FromResult(certificationId == FirstAid
                ? new CertificationHolding(Held.GetValueOrDefault(userId), Pending.GetValueOrDefault(userId))
                : new CertificationHolding(null, null));

        public Task<IReadOnlyList<string>> GetHolderUserIdsAsync(CertificationRecord record, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<string>>([record.SubjectId]);

        public Task<CertificationCompliance> CheckAsync(string userId, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<RequiredCertificationStanding> CheckAsync(string userId, string requirementId, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<(int Count, IReadOnlyList<RequiredCertificationStanding> Items)> PageAsync(string requirementId, CertificationComplianceState? state, int skip, int take, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<string>> ListCoveredUserIdsAsync(RequiredCertification requirement, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
    }
}
