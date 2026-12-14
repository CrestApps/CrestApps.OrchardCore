using System.Reflection;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Learning.Core;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Drivers;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Learning.ViewModels;
using CrestApps.OrchardCore.Skills;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Modules;
using LearningSkillsStartup = CrestApps.OrchardCore.Learning.SkillsStartup;

namespace CrestApps.OrchardCore.Tests.Learning;

/// <summary>
/// A course can require a Skills certification or skill. Until these were answered, a course with such a prerequisite
/// could never be enrolled in or bought, because a prerequisite whose kind no evaluator knows is not met.
/// </summary>
public sealed class SkillsCoursePrerequisitesTests
{
    // 23:30 on 2026-12-02 in a site time zone that is already 2026-12-03 in UTC: the site's day is the 2nd.
    private static readonly DateTimeOffset _localNow = new(2026, 12, 2, 23, 30, 0, TimeSpan.FromHours(-8));
    private static readonly DateOnly _localToday = new(2026, 12, 2);

    [Fact]
    public async Task MeetsAsync_WithAValidCertificateOfTheRequiredCertification_IsMet()
    {
        // Arrange
        var certificates = new Mock<ICertificationRecordService>();
        certificates
            .Setup(service => service.IsValidOnAsync(SkillSubject.User("user1"), "cert1", _localToday, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        await using var provider = CreateProvider(certificates.Object, Mock.Of<ISkillAssignmentService>());

        // Act
        var met = await MeetsAsync(provider, "user1", Certification("cert1"));

        // Assert
        Assert.True(met);
    }

    [Fact]
    public async Task MeetsAsync_WithoutAValidCertificate_IsNotMet()
    {
        // Arrange: the certificate is pending, expired or revoked, so Skills says it is not valid today.
        var certificates = new Mock<ICertificationRecordService>();
        certificates
            .Setup(service => service.IsValidOnAsync(It.IsAny<SkillSubject>(), It.IsAny<string>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        await using var provider = CreateProvider(certificates.Object, Mock.Of<ISkillAssignmentService>());

        // Act
        var met = await MeetsAsync(provider, "user1", Certification("cert1"));

        // Assert
        Assert.False(met);
    }

    [Fact]
    public async Task MeetsAsync_WithTheRequiredSkillAtAnyLevel_IsMet()
    {
        // Arrange
        var skills = new Mock<ISkillAssignmentService>();
        skills
            .Setup(service => service.HoldsAsync(SkillSubject.User("user1"), "skill1", SkillProficiency.Minimum, _localToday, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        await using var provider = CreateProvider(Mock.Of<ICertificationRecordService>(), skills.Object);

        // Act
        var met = await MeetsAsync(provider, "user1", Skill("skill1"));

        // Assert
        Assert.True(met);
    }

    [Fact]
    public async Task MeetsAsync_WithoutTheRequiredSkill_IsNotMet()
    {
        // Arrange
        var skills = new Mock<ISkillAssignmentService>();
        skills
            .Setup(service => service.HoldsAsync(It.IsAny<SkillSubject>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        await using var provider = CreateProvider(Mock.Of<ICertificationRecordService>(), skills.Object);

        // Act
        var met = await MeetsAsync(provider, "user1", Skill("skill1"));

        // Assert
        Assert.False(met);
    }

    [Fact]
    public async Task MeetsAsync_WithoutAUser_IsNotMet_AndAsksSkillsNothing()
    {
        // Arrange
        var certificates = new Mock<ICertificationRecordService>(MockBehavior.Strict);
        var skills = new Mock<ISkillAssignmentService>(MockBehavior.Strict);
        await using var provider = CreateProvider(certificates.Object, skills.Object);

        // Act
        var certificationMet = await MeetsAsync(provider, null, Certification("cert1"));
        var skillMet = await MeetsAsync(provider, string.Empty, Skill("skill1"));

        // Assert
        Assert.False(certificationMet);
        Assert.False(skillMet);
    }

    [Fact]
    public void AddLearningSkillsPrerequisites_RegistersOneEvaluatorPerKind_AndIsIdempotent()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        services.AddLearningSkillsPrerequisites();
        services.AddLearningSkillsPrerequisites();

        // Assert
        var evaluators = services.Where(descriptor => descriptor.ServiceType == typeof(ICoursePrerequisiteEvaluator)).Select(descriptor => descriptor.ImplementationType).ToArray();
        Assert.Equal([typeof(CertificationCoursePrerequisiteEvaluator), typeof(SkillCoursePrerequisiteEvaluator)], evaluators);
    }

    [Fact]
    public void SkillsStartup_RunsWhileSkillsIsOn_AndRegistersTheEvaluatorsAndTheEditorCard()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        new LearningSkillsStartup().ConfigureServices(services);

        // Assert
        var requires = typeof(LearningSkillsStartup).GetCustomAttribute<RequireFeaturesAttribute>();
        Assert.NotNull(requires);
        Assert.Contains(SkillsConstants.Features.Skills, requires.RequiredFeatureNames);
        Assert.Contains(services, descriptor => descriptor.ServiceType == typeof(ICoursePrerequisiteEvaluator) && descriptor.ImplementationType == typeof(CertificationCoursePrerequisiteEvaluator));
        Assert.Contains(services, descriptor => descriptor.ServiceType == typeof(ICoursePrerequisiteEvaluator) && descriptor.ImplementationType == typeof(SkillCoursePrerequisiteEvaluator));
        Assert.Contains(services, descriptor => descriptor.ImplementationType == typeof(CourseSkillPrerequisitesDisplayDriver));
    }

    [Fact]
    public async Task EditorCard_UpdateAsync_ReplacesCertificationAndSkillPrerequisites_AndKeepsTheOtherKinds()
    {
        // Arrange
        var driver = CreateDriver();
        var part = new CoursePart
        {
            Prerequisites =
            [
                new CoursePrerequisite { Kind = CoursePrerequisiteKinds.Course, Id = "basics" },
                new CoursePrerequisite { Kind = CoursePrerequisiteKinds.Certification, Id = "old-cert" },
                new CoursePrerequisite { Kind = CoursePrerequisiteKinds.Skill, Id = "old-skill" },
                new CoursePrerequisite { Kind = "Badge", Id = "badge1" },
            ],
        };
        var posted = new CourseSkillPrerequisitesViewModel
        {
            Rendered = true,
            PrerequisiteCertificationIds = ["cert1", "cert1", " "],
            PrerequisiteSkillIds = ["skill1"],
        };

        // Act
        await driver.UpdateAsync(part, Context(posted));

        // Assert
        Assert.Equal(
            [
                (CoursePrerequisiteKinds.Course, "basics"),
                ("Badge", "badge1"),
                (CoursePrerequisiteKinds.Certification, "cert1"),
                (CoursePrerequisiteKinds.Skill, "skill1"),
            ],
            part.Prerequisites.Select(prerequisite => (prerequisite.Kind, prerequisite.Id)));
    }

    [Fact]
    public async Task EditorCard_UpdateAsync_WhenTheCardWasNotOnTheForm_LeavesThePrerequisitesAsTheyAre()
    {
        // Arrange: a recipe gave the course a certification prerequisite, and the post does not carry the card.
        var driver = CreateDriver();
        var part = new CoursePart
        {
            Prerequisites = [new CoursePrerequisite { Kind = CoursePrerequisiteKinds.Certification, Id = "cert1" }],
        };

        // Act
        await driver.UpdateAsync(part, Context(new CourseSkillPrerequisitesViewModel()));

        // Assert
        var prerequisite = Assert.Single(part.Prerequisites);
        Assert.Equal((CoursePrerequisiteKinds.Certification, "cert1"), (prerequisite.Kind, prerequisite.Id));
    }

    private static CoursePart Certification(string id)
        => new() { Prerequisites = [new CoursePrerequisite { Kind = CoursePrerequisiteKinds.Certification, Id = id }] };

    private static CoursePart Skill(string id)
        => new() { Prerequisites = [new CoursePrerequisite { Kind = CoursePrerequisiteKinds.Skill, Id = id }] };

    private static ServiceProvider CreateProvider(ICertificationRecordService certificates, ISkillAssignmentService skills)
    {
        var clock = new Mock<ILocalClock>();
        clock.Setup(localClock => localClock.GetLocalNowAsync()).ReturnsAsync(_localNow);

        var services = new ServiceCollection();
        services.AddSingleton(certificates);
        services.AddSingleton(skills);
        services.AddSingleton(clock.Object);
        services.AddSingleton(Mock.Of<IEnrollmentStore>());
        services.AddScoped<ICoursePrerequisiteEvaluator, CompletedCoursePrerequisiteEvaluator>();
        services.AddLearningSkillsPrerequisites();

        return services.BuildServiceProvider();
    }

    private static async Task<bool> MeetsAsync(ServiceProvider provider, string userId, CoursePart part)
    {
        await using var scope = provider.CreateAsyncScope();

        return await CoursePrerequisites.MeetsAsync(scope.ServiceProvider.GetServices<ICoursePrerequisiteEvaluator>(), userId, part, TestContext.Current.CancellationToken);
    }

    private static CourseSkillPrerequisitesDisplayDriver CreateDriver()
        => new(Mock.Of<ICertificationManager>(), Mock.Of<ISkillManager>(), new PassThroughStringLocalizer<CourseSkillPrerequisitesDisplayDriver>());

    private static UpdatePartEditorContext Context(CourseSkillPrerequisitesViewModel posted)
        => new(new ContentTypePartDefinition(nameof(CoursePart), new ContentPartDefinition(nameof(CoursePart)), new JsonObject()), PostedFormUpdateModel.CreateContext(posted));
}
