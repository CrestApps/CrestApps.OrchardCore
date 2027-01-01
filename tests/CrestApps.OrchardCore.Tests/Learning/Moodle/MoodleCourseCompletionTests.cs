using CrestApps.OrchardCore.Learning;
using CrestApps.OrchardCore.Learning.Assessments.ContentTransfer.Moodle;
using CrestApps.OrchardCore.Learning.Assessments.Core.Moodle;
using CrestApps.OrchardCore.Learning.Core.Moodle;
using CrestApps.OrchardCore.Learning.Models;
using Microsoft.Extensions.Localization;
using Moq;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle;

/// <summary>
/// The completion criteria of a Moodle course: read where Moodle writes them, at the root of the backup, mapped onto the
/// course's rules, and reported when the backup leaves them out.
/// </summary>
public sealed class MoodleCourseCompletionTests
{
    [Theory]
    [InlineData("completion.xml")]
    [InlineData("course/completion.xml")]
    public async Task TheReader_ReadsTheCriteria_AtTheRoot_OrInTheCourseFolder(string path)
    {
        // Arrange
        var builder = Course();
        builder.CompletionPath = path;

        // Act
        var backup = await ReadAsync(builder);

        // Assert
        Assert.Equal(
            [MoodleCompletionCriterion.Activity, MoodleCompletionCriterion.Grade, MoodleCompletionCriterion.Role],
            backup.Course.CompletionCriteria.Select(criterion => criterion.Type));
        Assert.False(backup.Course.CompletionCriteriaMissing);
    }

    [Fact]
    public async Task TheReader_TakesTheFileAtTheRoot_WhenTheCourseFolderHasOneToo()
    {
        // Arrange
        var builder = Course().RawEntry("course/completion.xml", "<course_completion></course_completion>"u8.ToArray());

        // Act
        var backup = await ReadAsync(builder);

        // Assert
        Assert.Equal(3, backup.Course.CompletionCriteria.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ABackupWithoutTheFile_IsReported_OnlyWhenCompletionIsOn(bool enableCompletion)
    {
        // Arrange
        var builder = Course();
        builder.CompletionPath = null;
        builder.EnableCompletion = enableCompletion;

        // Act
        var backup = await ReadAsync(builder);
        var rows = MoodleCourseRows.Write(backup, "token", Localizer());

        // Assert
        Assert.Equal(enableCompletion, backup.Course.CompletionCriteriaMissing);
        Assert.Equal(enableCompletion ? 1 : 0, rows.Count(row => row[5]?.Contains("completion.xml", StringComparison.Ordinal) == true));
    }

    [Fact]
    public async Task TheCriteria_BecomeTheRulesOfTheCourse()
    {
        // Arrange
        var backup = await ReadAsync(Course());
        var part = new CoursePart();

        // Act
        MoodleCourseCompletion.Apply(part, backup.Course, isNew: true);

        // Assert
        Assert.False(part.NeverCompletes);
        Assert.Equal("70", Assert.Single(part.CompletionCriteria, rule => rule.Name == LearningRuleNames.MinimumGrade).Get("Grade"));
        Assert.Equal(LearningConstants.CourseStaffRoles.Instructor, Assert.Single(part.CompletionCriteria, rule => rule.Name == LearningRuleNames.StaffApproval).Get("Role"));
        Assert.True(MoodleCompletion.IsRequired(backup, backup.FindActivity("3")));
        Assert.False(MoodleCompletion.IsRequired(backup, backup.FindActivity("4")));
    }

    [Fact]
    public void UnknownCriteria_LeaveANewCourseOpen_AndKeepTheRulesOfACourseImportedBefore()
    {
        // Arrange
        var moodle = new MoodleCourse
        {
            EnableCompletion = true,
            CompletionCriteriaMissing = true,
        };
        var added = new CoursePart();
        var existing = new CoursePart
        {
            CompletionCriteria = [new LearningRuleSettings { Name = LearningRuleNames.MinimumGrade }],
        };

        // Act
        MoodleCourseCompletion.Apply(added, moodle, isNew: true);
        MoodleCourseCompletion.Apply(existing, moodle, isNew: false);

        // Assert
        Assert.True(added.NeverCompletes);
        Assert.False(existing.NeverCompletes);
        Assert.Single(existing.CompletionCriteria);
    }

    private static MoodleBackupBuilder Course()
        => new MoodleBackupBuilder(92, "Completion course")
            .Section(1, 0, null)
            .Section(2, 1, "Only section")
            .ActivityCriterion(3, "page")
            .GradeCriterion(70)
            .RoleCriterion(3, "editingteacher")
            .Page(2, 3, "Read me", "<p>Text.</p>")
            .Page(2, 4, "More to read", "<p>Text.</p>");

    private static async Task<MoodleBackup> ReadAsync(MoodleBackupBuilder builder)
    {
        using var folder = new TempFolder();
        var result = await MoodleBackupReader.ExtractAndReadAsync(new MemoryStream(builder.BuildZip()), folder.Path, new MoodleBackupLimits(), TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded, result.Error + " " + result.ErrorDetail);

        return result.Backup;
    }

    private static IStringLocalizer Localizer()
    {
        var localizer = new Mock<IStringLocalizer>();
        localizer.Setup(value => value[It.IsAny<string>()]).Returns((string name) => new LocalizedString(name, name));
        localizer.Setup(value => value[It.IsAny<string>(), It.IsAny<object[]>()]).Returns((string name, object[] arguments) => new LocalizedString(name, string.Format(System.Globalization.CultureInfo.InvariantCulture, name, arguments)));

        return localizer.Object;
    }
}
