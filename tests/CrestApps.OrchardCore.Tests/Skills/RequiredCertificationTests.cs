using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Skills;
using CrestApps.OrchardCore.Skills.Core.Services;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Recipes;
using CrestApps.OrchardCore.Skills.Services;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Recipes.Models;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Tests.Skills;

/// <summary>
/// Certifications required of roles and audiences: who they apply to, what each person is missing or holds, when it is
/// due, and the people a requirement counts days for.
/// </summary>
public sealed class RequiredCertificationTests
{
    [Fact]
    public async Task CheckAsync_TellsWhoMeetsTheRequirementOfTheirRole_AndWhatIsMissingOrExpiring()
    {
        // Arrange
        var people = new People().InRole("Coach", "ana", "ben", "cara", "dan");
        await using var harness = await CreateAsync(people);
        var safeguarding = await harness.AddCertificationAsync("Safeguarding");
        var requirement = await AddRequirementAsync(harness, "Coaches hold safeguarding", safeguarding.ItemId, r => r.Roles = ["Coach"]);

        await SkillsTests.SaveRecordAsync(harness, SkillSubject.User("ana"), safeguarding.ItemId, SkillsTestHarness.Today.AddYears(-1), CertificationStatus.Valid, SkillsTestHarness.Today.AddYears(1));
        await SkillsTests.SaveRecordAsync(harness, SkillSubject.User("ben"), safeguarding.ItemId, SkillsTestHarness.Today.AddYears(-1), CertificationStatus.Valid, SkillsTestHarness.Today.AddDays(10));
        await SkillsTests.SaveRecordAsync(harness, SkillSubject.User("cara"), safeguarding.ItemId, SkillsTestHarness.Today.AddYears(-2), CertificationStatus.Valid, SkillsTestHarness.Today.AddDays(-1));
        await SkillsTests.SaveRecordAsync(harness, SkillSubject.User("dan"), safeguarding.ItemId, SkillsTestHarness.Today, CertificationStatus.Pending);

        // Act
        var ana = await CheckAsync(harness, "ana");
        var ben = await CheckAsync(harness, "ben");
        var cara = await CheckAsync(harness, "cara");
        var dan = await CheckAsync(harness, "dan");
        var eve = await CheckAsync(harness, "eve");

        // Assert
        Assert.True(ana.IsCompliant);
        Assert.Equal(CertificationComplianceState.Met, Assert.Single(ana.Standings).State);
        Assert.Equal(requirement.ItemId, ana.Standings[0].Requirement.ItemId);
        Assert.Equal("Safeguarding", ana.Standings[0].Certification.Name);

        Assert.True(ben.IsCompliant);
        Assert.Equal(CertificationComplianceState.Expiring, Assert.Single(ben.Expiring).State);
        Assert.Equal(SkillsTestHarness.Today.AddDays(10), ben.Standings[0].ExpiresOn);

        Assert.False(cara.IsCompliant);
        Assert.Equal(CertificationComplianceState.Missing, Assert.Single(cara.Missing).State);
        Assert.Null(cara.Standings[0].ValidRecord);

        Assert.False(dan.IsCompliant);
        Assert.NotNull(dan.Standings[0].PendingRecord);
        Assert.Equal(CertificationComplianceState.Missing, dan.Standings[0].State);

        Assert.True(eve.IsCompliant);
        Assert.Empty(eve.Standings);
    }

    [Fact]
    public async Task CheckAsync_CoversTheMembersOfAnAudience_AndCountsACertificateOfTheirLinkedStaffRecord()
    {
        // Arrange
        var links = new Mock<ISkillSubjectLinkProvider>();

        links.Setup(provider => provider.GetLinkedSubjectsAsync(It.IsAny<SkillSubject>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        links.Setup(provider => provider.GetLinkedSubjectsAsync(SkillSubject.User("ben"), It.IsAny<CancellationToken>()))
            .ReturnsAsync([SkillSubject.Staff("ben-staff")]);

        var people = new People().InAudience("Volunteers", "ana", "ben");
        await using var harness = await CreateAsync(people, services => services.AddSingleton(links.Object));
        var firstAid = await harness.AddCertificationAsync("First aid");
        var requirement = await AddRequirementAsync(harness, "Volunteers hold first aid", firstAid.ItemId, r => r.AudienceName = "Volunteers");

        await SkillsTests.SaveRecordAsync(harness, SkillSubject.Staff("ben-staff"), firstAid.ItemId, SkillsTestHarness.Today.AddMonths(-1), CertificationStatus.Valid);

        // Act
        var ana = await harness.RunAsync(services => services.GetRequiredService<ICertificationComplianceService>().CheckAsync("ana", requirement.ItemId), commit: false);
        var ben = await harness.RunAsync(services => services.GetRequiredService<ICertificationComplianceService>().CheckAsync("ben", requirement.ItemId), commit: false);
        var eve = await harness.RunAsync(services => services.GetRequiredService<ICertificationComplianceService>().CheckAsync("eve", requirement.ItemId), commit: false);
        var holding = await harness.RunAsync(services => services.GetRequiredService<ICertificationComplianceService>().GetHoldingAsync("ben", firstAid.ItemId), commit: false);

        // Assert
        Assert.Equal(CertificationComplianceState.Missing, ana.State);
        Assert.Equal(CertificationComplianceState.Met, ben.State);
        Assert.Equal("ben-staff", ben.ValidRecord.SubjectId);
        Assert.Null(eve);
        Assert.True(holding.IsHeld);
    }

    [Fact]
    public async Task ADueRule_GivesPeopleWithoutTheCertificateTimeBeforeTheyMissIt()
    {
        // Arrange
        var people = new People().InRole("Coach", "ana").InRole("Referee", "ben");
        await using var harness = await CreateAsync(people);
        var safeguarding = await harness.AddCertificationAsync("Safeguarding");
        var withinDays = await AddRequirementAsync(harness, "New coaches have 30 days", safeguarding.ItemId, r =>
        {
            r.Roles = ["Coach"];
            r.DueRule = RequiredCertificationDueRule.DaysAfterCovered;
            r.DueDays = 30;
        });
        var byDay = await AddRequirementAsync(harness, "Referees by the season", safeguarding.ItemId, r =>
        {
            r.Roles = ["Referee"];
            r.DueRule = RequiredCertificationDueRule.FixedDate;
            r.DueDate = SkillsTestHarness.Today.AddDays(-1);
        });

        // Act
        var ana = await harness.RunAsync(services => services.GetRequiredService<ICertificationComplianceService>().CheckAsync("ana", withinDays.ItemId), commit: false);
        var ben = await harness.RunAsync(services => services.GetRequiredService<ICertificationComplianceService>().CheckAsync("ben", byDay.ItemId), commit: false);

        // Assert
        Assert.Equal(CertificationComplianceState.Due, ana.State);
        Assert.True(ana.IsCompliant);
        Assert.Equal(SkillsTestHarness.Today.AddDays(30), ana.DueOn);
        Assert.Equal(CertificationComplianceState.Missing, ben.State);
        Assert.Equal(SkillsTestHarness.Today.AddDays(-1), ben.DueOn);
    }

    [Fact]
    public async Task TheDailyCheck_RecordsTheDayPeopleCameUnderARequirement_SoTheirDueDayDoesNotMove()
    {
        // Arrange
        var people = new People().InRole("Coach", "ana");
        var clock = new MovableClock(SkillsTestHarness.Now);
        await using var harness = await CreateAsync(people, services => services.AddSingleton<IClock>(clock));
        var safeguarding = await harness.AddCertificationAsync("Safeguarding");
        var requirement = await AddRequirementAsync(harness, "New coaches have 30 days", safeguarding.ItemId, r =>
        {
            r.Roles = ["Coach"];
            r.DueRule = RequiredCertificationDueRule.DaysAfterCovered;
            r.DueDays = 30;
        });

        // Act
        await harness.RunAsync(services => services.GetRequiredService<SkillsDailyCheck>().RunAsync(SkillsTestHarness.Today));
        clock.UtcNow = SkillsTestHarness.Now.AddDays(31);
        var late = await harness.RunAsync(services => services.GetRequiredService<ICertificationComplianceService>().CheckAsync("ana", requirement.ItemId), commit: false);

        people.Roles["Coach"].Remove("ana");
        await harness.RunAsync(services => services.GetRequiredService<SkillsDailyCheck>().RunAsync(SkillsTestHarness.Today.AddDays(31)));
        people.Roles["Coach"].Add("ana");
        var back = await harness.RunAsync(services => services.GetRequiredService<ICertificationComplianceService>().CheckAsync("ana", requirement.ItemId), commit: false);

        // Assert
        Assert.Equal(CertificationComplianceState.Missing, late.State);
        Assert.Equal(SkillsTestHarness.Today.AddDays(30), late.DueOn);
        Assert.Equal(CertificationComplianceState.Due, back.State);
        Assert.Equal(SkillsTestHarness.Today.AddDays(61), back.DueOn);
    }

    [Fact]
    public async Task PageAsync_ListsThePeopleARequirementAppliesTo_ThoseMissingItFirst()
    {
        // Arrange
        var people = new People().InRole("Coach", "ana", "ben").InAudience("Volunteers", "ben", "cara");
        await using var harness = await CreateAsync(people);
        var safeguarding = await harness.AddCertificationAsync("Safeguarding");
        var requirement = await AddRequirementAsync(harness, "Everyone holds safeguarding", safeguarding.ItemId, r =>
        {
            r.Roles = ["Coach"];
            r.AudienceName = "Volunteers";
        });

        await SkillsTests.SaveRecordAsync(harness, SkillSubject.User("ben"), safeguarding.ItemId, SkillsTestHarness.Today.AddYears(-1), CertificationStatus.Valid);

        // Act
        var (count, everyone) = await harness.RunAsync(services => services.GetRequiredService<ICertificationComplianceService>().PageAsync(requirement.ItemId, null, 0, 10), commit: false);
        var (missingCount, missing) = await harness.RunAsync(services => services.GetRequiredService<ICertificationComplianceService>().PageAsync(requirement.ItemId, CertificationComplianceState.Missing, 1, 10), commit: false);

        // Assert
        Assert.Equal(3, count);
        Assert.Equal(["ana", "cara", "ben"], everyone.Select(standing => standing.UserId));
        Assert.Equal(2, missingCount);
        Assert.Equal("cara", Assert.Single(missing).UserId);
    }

    [Fact]
    public async Task ADisabledRequirement_AppliesToNobody()
    {
        // Arrange
        var people = new People().InRole("Coach", "ana");
        await using var harness = await CreateAsync(people);
        var safeguarding = await harness.AddCertificationAsync("Safeguarding");
        var requirement = await AddRequirementAsync(harness, "Coaches hold safeguarding", safeguarding.ItemId, r =>
        {
            r.Roles = ["Coach"];
            r.Enabled = false;
        });

        // Act
        var compliance = await CheckAsync(harness, "ana");
        var standing = await harness.RunAsync(services => services.GetRequiredService<ICertificationComplianceService>().CheckAsync("ana", requirement.ItemId), commit: false);

        // Assert
        Assert.True(compliance.IsCompliant);
        Assert.Empty(compliance.Standings);
        Assert.Null(standing);
    }

    [Fact]
    public async Task ValidateAsync_NeedsACertificationPeopleADueDayAndAUniqueName()
    {
        // Arrange
        var people = new People();
        await using var harness = await CreateAsync(people);
        var safeguarding = await harness.AddCertificationAsync("Safeguarding");
        await AddRequirementAsync(harness, "Coaches hold safeguarding", safeguarding.ItemId, r => r.Roles = ["Coach"]);

        // Act
        var errors = await harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IRequiredCertificationManager>();
            var requirement = await manager.NewAsync();

            requirement.Name = " coaches HOLD safeguarding ";
            requirement.DueRule = RequiredCertificationDueRule.FixedDate;
            requirement.AudienceName = "Unknown";
            requirement.ExpiringDays = -1;

            var result = await manager.ValidateAsync(requirement);

            return result.Errors.SelectMany(error => error.MemberNames).ToArray();
        }, commit: false);

        // Assert
        Assert.Equal(
            new[]
            {
                nameof(RequiredCertification.CertificationId),
                nameof(RequiredCertification.AudienceName),
                nameof(RequiredCertification.DueDate),
                nameof(RequiredCertification.ExpiringDays),
                nameof(RequiredCertification.Name),
            }.Order(StringComparer.Ordinal),
            errors.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task ARequirement_WithNoRoleOrAudience_IsRefused()
    {
        // Arrange
        var people = new People();
        await using var harness = await CreateAsync(people);
        var safeguarding = await harness.AddCertificationAsync("Safeguarding");

        // Act
        var errors = await harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IRequiredCertificationManager>();
            var requirement = await manager.NewAsync();

            requirement.Name = "Nobody";
            requirement.CertificationId = safeguarding.ItemId;

            return (await manager.ValidateAsync(requirement)).Errors.SelectMany(error => error.MemberNames).ToArray();
        }, commit: false);

        // Assert
        Assert.Equal([nameof(RequiredCertification.Roles)], errors);
    }

    [Fact]
    public async Task DeletingARequirement_ForgetsTheDaysPeopleCameUnderIt()
    {
        // Arrange
        var people = new People().InRole("Coach", "ana");
        await using var harness = await CreateAsync(people);
        var safeguarding = await harness.AddCertificationAsync("Safeguarding");
        var requirement = await AddRequirementAsync(harness, "New coaches have 30 days", safeguarding.ItemId, r =>
        {
            r.Roles = ["Coach"];
            r.DueRule = RequiredCertificationDueRule.DaysAfterCovered;
            r.DueDays = 30;
        });

        await harness.RunAsync(services => services.GetRequiredService<DefaultCertificationComplianceService>().RecordCoverageAsync(requirement, SkillsTestHarness.Today));
        var before = await CoverageCountAsync(harness, requirement.ItemId);

        // Act
        await harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IRequiredCertificationManager>();

            await manager.DeleteAsync(await manager.FindByIdAsync(requirement.ItemId));
        });

        // Assert
        Assert.Equal(1, before);
        Assert.Equal(0, await CoverageCountAsync(harness, requirement.ItemId));
    }

    [Fact]
    public async Task TheRecipeStep_ImportsARequirementByCertificationName_AndRefusesOneWithoutPeople()
    {
        // Arrange
        var people = new People();
        await using var harness = await CreateAsync(people);
        var safeguarding = await harness.AddCertificationAsync("Safeguarding");
        var context = new RecipeExecutionContext
        {
            Name = SkillsConstants.RecipeStepName,
            Step = JsonNode.Parse("""
                {
                  "name": "Skills",
                  "RequiredCertifications": [
                    { "name": "Coaches hold safeguarding", "certificationName": "Safeguarding", "roles": [ "Coach" ], "dueRule": "DaysAfterCovered", "dueDays": 14 },
                    { "name": "Nobody", "certificationName": "Safeguarding" }
                  ]
                }
                """).AsObject(),
        };

        // Act
        await harness.RunAsync(services => ActivatorUtilities.CreateInstance<SkillsRecipeStep>(services).ExecuteAsync(context));
        var imported = await harness.RunAsync(services => services.GetRequiredService<IRequiredCertificationManager>().FindByNameAsync("Coaches hold safeguarding"), commit: false);

        // Assert
        Assert.Equal(safeguarding.ItemId, imported.CertificationId);
        Assert.Equal(["Coach"], imported.Roles);
        Assert.Equal(RequiredCertificationDueRule.DaysAfterCovered, imported.DueRule);
        Assert.Equal(14, imported.DueDays);
        Assert.Equal(30, imported.ExpiringDays);
        Assert.True(imported.Enabled);
        Assert.Contains(context.Errors, error => error.Contains("'Nobody'", StringComparison.Ordinal));
    }

    [Fact]
    public void Evaluate_UsesTheCertificateThatLastsLongest_WhenARenewalOverlapsTheOldOne()
    {
        // Arrange
        var requirement = new RequiredCertification { ItemId = "r", CertificationId = "c", ExpiringDays = 30 };
        var today = SkillsTestHarness.Today;
        CertificationRecord[] records =
        [
            new() { ItemId = "old", CertificationId = "c", Status = CertificationStatus.Valid, ExpiresOn = today.AddDays(5) },
            new() { ItemId = "renewal", CertificationId = "c", Status = CertificationStatus.Valid, IssuedOn = today, ExpiresOn = today.AddYears(1) },
            new() { ItemId = "other", CertificationId = "x", Status = CertificationStatus.Valid },
        ];

        // Act
        var standing = DefaultCertificationComplianceService.Evaluate(requirement, null, "ana", records, today, today);

        // Assert
        Assert.Equal(CertificationComplianceState.Met, standing.State);
        Assert.Equal("renewal", standing.ValidRecord.ItemId);
        Assert.Null(standing.DueOn);
    }

    internal static Task<SkillsTestHarness> CreateAsync(People people, Action<IServiceCollection> configure = null)
    {
        return SkillsTestHarness.CreateAsync(services =>
        {
            services.AddSingleton<ILocalClock>(provider => new UtcLocalClock(provider.GetRequiredService<IClock>()));
            services.AddSingleton(people.Users());
            services.AddSingleton<IUserAudienceService>(people);
            configure?.Invoke(services);
        });
    }

    internal static Task<RequiredCertification> AddRequirementAsync(SkillsTestHarness harness, string name, string certificationId, Action<RequiredCertification> configure)
    {
        return harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IRequiredCertificationManager>();
            var requirement = await manager.NewAsync();

            requirement.Name = name;
            requirement.CertificationId = certificationId;
            configure(requirement);

            var validation = await manager.ValidateAsync(requirement);

            Assert.True(validation.Succeeded, string.Join("; ", validation.Errors.Select(error => error.ErrorMessage)));

            await manager.CreateAsync(requirement);

            return requirement;
        });
    }

    private static Task<CertificationCompliance> CheckAsync(SkillsTestHarness harness, string userId)
        => harness.RunAsync(services => services.GetRequiredService<ICertificationComplianceService>().CheckAsync(userId), commit: false);

    private static Task<int> CoverageCountAsync(SkillsTestHarness harness, string requirementId)
        => harness.RunAsync(async services => (await services.GetRequiredService<RequiredCertificationCoverageStore>().ListByRequirementAsync(requirementId)).Count, commit: false);

    /// <summary>
    /// The users of the test: their roles and the members of each audience.
    /// </summary>
    internal sealed class People : IUserAudienceService
    {
        public Dictionary<string, List<string>> Roles { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, List<string>> Audiences { get; } = new(StringComparer.OrdinalIgnoreCase);

        public People InRole(string role, params string[] userIds)
        {
            if (!Roles.TryGetValue(role, out var members))
            {
                Roles[role] = members = [];
            }

            members.AddRange(userIds);

            return this;
        }

        public People InAudience(string audience, params string[] userIds)
        {
            Audiences[audience] = [.. userIds];

            return this;
        }

        public UserManager<IUser> Users()
        {
            var users = new Mock<UserManager<IUser>>(new Mock<IUserStore<IUser>>().Object, null, null, null, null, null, null, null, null);

            users.Setup(manager => manager.FindByIdAsync(It.IsAny<string>())).ReturnsAsync((string id) => Mock.Of<IUser>(user => user.UserName == id));
            users.Setup(manager => manager.GetUserIdAsync(It.IsAny<IUser>())).ReturnsAsync((IUser user) => user.UserName);
            users.Setup(manager => manager.GetRolesAsync(It.IsAny<IUser>()))
                .ReturnsAsync((IUser user) => Roles.Where(role => role.Value.Contains(user.UserName)).Select(role => role.Key).ToList());
            users.Setup(manager => manager.GetUsersInRoleAsync(It.IsAny<string>()))
                .ReturnsAsync((string role) => Roles.TryGetValue(role, out var members) ? members.Select(id => Mock.Of<IUser>(user => user.UserName == id)).ToList() : []);

            return users.Object;
        }

        public Task<IReadOnlyList<UserAudienceSummary>> ListAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<UserAudienceSummary>>(Audiences.Keys.Select(name => new UserAudienceSummary(name, name, true)).ToArray());

        public Task<UserAudienceDefinition> FindDefinitionAsync(string name, CancellationToken cancellationToken = default)
            => Task.FromResult<UserAudienceDefinition>(null);

        public Task<IReadOnlyList<string>> SaveDefinitionAsync(UserAudienceDefinition definition, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<string>>([]);

        public Task<bool> DeleteDefinitionAsync(string name, CancellationToken cancellationToken = default)
            => Task.FromResult(false);

        public Task<(int Count, IReadOnlyList<string> UserIds)> GetMembersAsync(string name, int skip, int take, CancellationToken cancellationToken = default)
        {
            var members = Audiences.TryGetValue(name, out var list) ? list : [];

            return Task.FromResult<(int, IReadOnlyList<string>)>((members.Count, members.Skip(skip).Take(take).ToArray()));
        }

        public Task<bool> IsMemberAsync(string name, string userId, CancellationToken cancellationToken = default)
            => Task.FromResult(Audiences.TryGetValue(name, out var list) && list.Contains(userId));
    }

    private sealed class MovableClock : IClock
    {
        public MovableClock(DateTime utcNow)
        {
            UtcNow = utcNow;
        }

        public DateTime UtcNow { get; set; }

        public ITimeZone[] GetTimeZones() => [];

        public ITimeZone GetTimeZone(string timeZoneId) => null;

        public ITimeZone GetSystemTimeZone() => null;

        public DateTimeOffset ConvertToTimeZone(DateTimeOffset dateTimeOffset, ITimeZone timeZone) => dateTimeOffset;
    }

    private sealed class UtcLocalClock : ILocalClock
    {
        private readonly IClock _clock;

        public UtcLocalClock(IClock clock)
        {
            _clock = clock;
        }

        public Task<DateTimeOffset> GetLocalNowAsync() => Task.FromResult(new DateTimeOffset(_clock.UtcNow, TimeSpan.Zero));

        public Task<ITimeZone> GetLocalTimeZoneAsync() => Task.FromResult<ITimeZone>(null);

        public Task<DateTimeOffset> ConvertToLocalAsync(DateTimeOffset dateTimeOffset) => Task.FromResult(dateTimeOffset);

        public Task<DateTime> ConvertToUtcAsync(DateTime dateTime) => Task.FromResult(DateTime.SpecifyKind(dateTime, DateTimeKind.Utc));
    }
}
