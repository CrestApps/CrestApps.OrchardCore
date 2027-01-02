using CrestApps.OrchardCore.Learning.Certifications;
using CrestApps.OrchardCore.Learning.Certifications.Core.Services;
using CrestApps.OrchardCore.Learning.Certifications.Models;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Learning.Certifications;

/// <summary>
/// Completions carried from another system issue nothing here, unless a certification path chooses to count them.
/// </summary>
public sealed class ImportedCompletionsTests
{
    [Fact]
    public async Task AThousandCarriedCompletions_IssueNothing_AlsoAfterTwoWeeksOfUpkeep_AndALaterRealOneDoes()
    {
        // Arrange
        await using var h = await CertificationHarness.CreateAsync();
        var path = await h.AddPathAsync(configure: OnlyTheCourse);

        // Act
        await ImportAsync(h, 1_000);

        for (var day = 0; day < 14; day += 7)
        {
            await UpkeepAsync(h);
            h.Clock.UtcNow = h.Clock.UtcNow.AddDays(7);
        }

        await UpkeepAsync(h);
        var carried = await h.RecordsAsync("person1");
        await h.CompleteCourseAsync("person1", "safety");

        // Assert
        Assert.Empty(carried);
        Assert.Null(await h.ProgressAsync(path.ItemId, "person2"));
        Assert.Single(await h.RecordsAsync("person1"));
        Assert.Empty(await h.RecordsAsync("person2"));
    }

    [Fact]
    public async Task APathThatCountsCarriedCompletions_IssuesForThem_HoweverOldTheyAre()
    {
        // Arrange
        await using var h = await CertificationHarness.CreateAsync();
        var path = await h.AddPathAsync(configure: OnlyTheCourse);
        await ImportAsync(h, 2);
        await UpkeepAsync(h);
        h.Clock.UtcNow = h.Clock.UtcNow.AddDays(3);
        await UpkeepAsync(h);

        // Act: a person turns it on days after the move.
        await h.RunAsync(async services =>
        {
            var paths = services.GetRequiredService<CrestApps.OrchardCore.Learning.Certifications.Services.ICertificationPathService>();
            var stored = await paths.FindByIdAsync(path.ItemId);

            stored.CountImportedCompletions = true;

            return await paths.SaveAsync(stored);
        });
        await UpkeepAsync(h);

        // Assert
        Assert.Single(await h.RecordsAsync("person0"));
        Assert.Single(await h.RecordsAsync("person1"));
    }

    private static void OnlyTheCourse(CertificationPath path)
        => path.InitialRequirements = [new CertificationRequirement { Kind = CertificationsConstants.RequirementKinds.CourseCompleted, TargetId = "safety" }];

    private static Task UpkeepAsync(CertificationHarness h)
        => h.RunAsync(async services =>
        {
            await services.GetRequiredService<LearningUpkeep>().RunAsync();
            await services.GetRequiredService<CertificationUpkeep>().RunAsync();
        });

    private static Task ImportAsync(CertificationHarness h, int people)
        => h.RunAsync(async services =>
        {
            var importer = services.GetRequiredService<ILearnerRecordImporter>();

            for (var person = 0; person < people; person++)
            {
                var completed = h.Clock.UtcNow.AddDays(-person);

                await importer.ImportAsync(new LearnerRecordImport
                {
                    Enrollment = new Enrollment
                    {
                        UserId = "person" + person,
                        CourseId = "safety",
                        ImportedFrom = "Moodle/lab",
                        Status = EnrollmentStatus.Completed,
                        CreatedUtc = completed.AddDays(-1),
                        CompletedUtc = completed.AddDays(-400),
                        Grade = 90,
                    },
                });
            }
        });
}
