using System.Globalization;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Grades;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle.Moves;

/// <summary>
/// The grade book of a Moodle course as weights and categories here. Each case has a course grade worked out by hand with
/// Moodle's own rule, so the plan is compared with Moodle and not with itself.
/// </summary>
public sealed class MoodleGradePlannerTests
{
    private const string Course = "20";

    // The scores of the learner: 80 and 50 of 100, and 9 of 10.
    public static TheoryData<int, string, string, string> Methods { get; } = new()
    {
        // The mean of 80, 50 and 90.
        { MoodleGradeMethods.Mean, "73.33", "", "0" },

        // The sum of 139 of 210 points.
        { MoodleGradeMethods.Natural, "66.19", "", "0" },
        { MoodleGradeMethods.SimpleWeightedMean, "66.19", "", "0" },

        // The weights 3, 1 and 0: (3 * 80 + 50) / 4.
        { MoodleGradeMethods.WeightedMean, "72.5", "", "0" },

        // What has no counterpart becomes the mean, which is told with how far off it is.
        { MoodleGradeMethods.Median, "80", MoodleReasons.GradeMedian, "6.67" },
        { MoodleGradeMethods.Lowest, "50", MoodleReasons.GradeLowest, "23.33" },
        { MoodleGradeMethods.Highest, "90", MoodleReasons.GradeHighest, "16.67" },
        { MoodleGradeMethods.Mode, "90", MoodleReasons.GradeMode, "16.67" },
    };

    [Theory]
    [MemberData(nameof(Methods))]
    public async Task EachMethodOfMoodle_GivesTheSameGrade_OrTellsTheDifference(int method, string moodleGrade, string gap, string difference)
    {
        // Arrange
        var source = CreateSource(method)
            .Add(MoodleTables.Grades, "9", ("itemid", "1"), ("userid", "5"), ("finalgrade", moodleGrade), ("rawgrademin", "0"), ("rawgrademax", "100"));
        AddItem(source, "2", "A", "100", "80", ("aggregationcoef", method == MoodleGradeMethods.WeightedMean ? "3" : "0"));
        AddItem(source, "3", "B", "100", "50", ("aggregationcoef", method == MoodleGradeMethods.WeightedMean ? "1" : "0"));
        AddItem(source, "4", "C", "10", "9");

        // Act
        var (plan, result) = await PlanAsync(source);

        // Assert
        Assert.Equal(gap, string.Join(',', plan.Gaps.Select(reason => reason.Code)));
        Assert.Equal(difference == "0" ? 0 : 1, result.People);
        Assert.Equal(difference, result.Largest.ToString("0.##", CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task GroupsWithinGroups_KeepTheirShareOfTheGrade()
    {
        // Arrange: two thirds for the exams, which are half theory (two tests) and half one practical.
        var source = CreateSource(MoodleGradeMethods.WeightedMean);
        AddGroup(source, "31", "30", "Exams", MoodleGradeMethods.Mean, "2");
        AddGroup(source, "32", "31", "Theory", MoodleGradeMethods.Mean, "0");
        AddItem(source, "2", "Homework", "100", "40", ("aggregationcoef", "1"));
        AddItem(source, "3", "Practical", "100", "90", ("categoryid", "31"));
        AddItem(source, "4", "Test 1", "100", "70", ("categoryid", "32"));
        AddItem(source, "5", "Test 2", "100", "50", ("categoryid", "32"));

        // (2 * (90 + 60) / 2 + 40) / 3
        source.Add(MoodleTables.Grades, "9", ("itemid", "1"), ("userid", "5"), ("finalgrade", "63.33333"), ("rawgrademin", "0"), ("rawgrademax", "100"));

        // Act
        var (plan, result) = await PlanAsync(source);

        // Assert
        var group = Assert.Single(plan.Categories);
        Assert.Equal(("Exams", 2m), (group.Name, group.Weight));
        Assert.Equal([1m, 50m, 25m, 25m], plan.Items.OrderBy(item => item.Key, StringComparer.Ordinal).Select(item => item.Value.Weight));
        Assert.Empty(plan.Gaps);
        Assert.Equal(0, result.People);
    }

    [Fact]
    public async Task LowestGradesAreLeftOut_WhereAGroupCanDoThat()
    {
        // Arrange: the lowest of three tests is dropped, and only the best of two essays kept.
        var source = CreateSource(MoodleGradeMethods.Mean);
        AddGroup(source, "31", "30", "Tests", MoodleGradeMethods.Mean, "0", ("droplow", "1"));
        AddGroup(source, "32", "30", "Essays", MoodleGradeMethods.Mean, "0", ("keephigh", "1"));
        AddItem(source, "2", "Test 1", "100", "10", ("categoryid", "31"));
        AddItem(source, "3", "Test 2", "100", "60", ("categoryid", "31"));
        AddItem(source, "4", "Test 3", "100", "80", ("categoryid", "31"));
        AddItem(source, "5", "Essay 1", "100", "30", ("categoryid", "32"));
        AddItem(source, "6", "Essay 2", "100", "90", ("categoryid", "32"));
        source.Add(MoodleTables.Grades, "9", ("itemid", "1"), ("userid", "5"), ("finalgrade", "80"), ("rawgrademin", "0"), ("rawgrademax", "100"));

        // Act
        var (plan, result) = await PlanAsync(source);

        // Assert
        Assert.Equal([1, 1], plan.Categories.Select(category => category.DropLowest));
        Assert.Equal(0, result.People);

        // Arrange: the course itself leaves out its lowest group, which a course here can't.
        source.Add(MoodleTables.GradeCategories, "30", ("courseid", Course), ("aggregation", "0"), ("droplow", "1"));

        // Act
        (plan, _) = await PlanAsync(source.Reopen());

        // Assert
        Assert.Equal(MoodleReasons.GradeDropped, Assert.Single(plan.Gaps).Code);
    }

    [Fact]
    public async Task ExtraCreditAndFormulas_AreTold_AndTakeNothingAway()
    {
        // Arrange
        var source = CreateSource(MoodleGradeMethods.Natural);
        AddItem(source, "2", "Test", "100", "80");
        AddItem(source, "3", "Bonus", "10", "5", ("aggregationcoef", "1"));
        AddItem(source, "4", "Formula", "100", "60", ("calculation", "=##gi2##"));

        // Act
        var (plan, _) = await PlanAsync(source);

        // Assert
        Assert.Equal(["GradeExtraCredit Bonus", "GradeFormula Formula"], plan.Gaps.Select(reason => $"{reason.Code} {reason.Values[0]}"));
        Assert.Equal(0, plan.Items["3"].Weight);
        Assert.Equal(1, plan.Items["2"].Weight);
    }

    [Fact]
    public async Task ScoresThatAreMissing_AndGradesSetByHand_AreCountedApart()
    {
        // Arrange: person 5 has one of two scores, and person 6 has a grade a teacher chose.
        var source = CreateSource(MoodleGradeMethods.Mean);
        AddItem(source, "2", "A", "100", "80");
        AddItem(source, "3", "B", "100", null);
        source
            .Add(MoodleTables.Grades, "20", ("itemid", "2"), ("userid", "6"), ("finalgrade", "50"))
            .Add(MoodleTables.Grades, "21", ("itemid", "3"), ("userid", "6"), ("finalgrade", "50"))
            .Add(MoodleTables.Grades, "9", ("itemid", "1"), ("userid", "5"), ("finalgrade", "80"), ("rawgrademin", "0"), ("rawgrademax", "100"))
            .Add(MoodleTables.Grades, "10", ("itemid", "1"), ("userid", "6"), ("finalgrade", "65"), ("rawgrademin", "0"), ("rawgrademax", "100"), ("overridden", "1735732800"));

        // Act
        var (_, result) = await PlanAsync(source);

        // Assert
        Assert.Equal(new MoodleGradeDifference(2, 40, Overridden: 1, Missing: 1), result);
    }

    [Theory]
    [InlineData("3", "1", "3", "100.00")]
    [InlineData("2", "1", "3", "50.00")]
    [InlineData("7.57143", "0", "10", "75.71")]
    [InlineData(null, "0", "10", null)]
    [InlineData("5", "0", "0", null)]
    public void AGradeIsThePercentageMoodleShows(string points, string minimum, string maximum, string percent)
        => Assert.Equal(percent, MoodleGradeItem.ToPercent(Number(points), Number(minimum).Value, Number(maximum).Value)?.ToString("0.00", CultureInfo.InvariantCulture));

    private static decimal? Number(string value)
        => value is null ? null : decimal.Parse(value, CultureInfo.InvariantCulture);

    private static StubRecordSource CreateSource(int method)
        => new StubRecordSource()
            .Add(MoodleTables.GradeCategories, "30", ("courseid", Course), ("aggregation", method.ToString(CultureInfo.InvariantCulture)))
            .Add(MoodleTables.GradeItems, "1", ("courseid", Course), ("itemtype", "course"), ("iteminstance", "30"), ("gradetype", "1"), ("grademax", "100"));

    private static void AddGroup(StubRecordSource source, string id, string parent, string name, int method, string weight, params (string, string)[] values)
        => source
            .Add(MoodleTables.GradeCategories, id, [("courseid", Course), ("parent", parent), ("fullname", name), ("aggregation", method.ToString(CultureInfo.InvariantCulture)), .. values])
            .Add(MoodleTables.GradeItems, "1" + id, ("courseid", Course), ("itemtype", "category"), ("iteminstance", id), ("gradetype", "1"), ("grademax", "100"), ("aggregationcoef", weight));

    // Adds an activity with the score of person 5.
    private static void AddItem(StubRecordSource source, string id, string name, string maximum, string score, params (string Column, string Value)[] values)
    {
        source.Add(MoodleTables.GradeItems, id,
        [
            ("courseid", Course),
            ("itemtype", "mod"),
            ("itemname", name),
            ("gradetype", "1"),
            ("grademax", maximum),
            .. values.Any(value => value.Column == "categoryid") ? Array.Empty<(string, string)>() : [("categoryid", "30")],
            .. values,
        ]);

        if (score is not null)
        {
            source.Add(MoodleTables.Grades, "5" + id, ("itemid", id), ("userid", "5"), ("finalgrade", score));
        }
    }

    private static async Task<(MoodleGradePlan Plan, MoodleGradeDifference Difference)> PlanAsync(StubRecordSource source)
    {
        var books = await MoodleGradeBooks.GetAsync(source);
        var plan = MoodleGradePlanner.Plan(books.GetCategories(Course), books.GetItems(Course));

        return (plan, (await MoodleGradeComparer.GetAsync(source)).Compare(Course, plan, plan.Items.Keys.ToHashSet()));
    }
}
