using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Cohorts;
using CrestApps.OrchardCore.Users;
using CrestApps.OrchardCore.Users.Core.Cohorts;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle.Moves;

public sealed class MoodleCohortCarrierTests
{
    [Fact]
    public async Task ACohortComesWithItsPeople()
    {
        var observer = new RecordingCohortObserver();

        await using var harness = await CreateAsync(observer);
        var source = Cohorts().AddPerson("1", "guest", "root@localhost").Add(MoodleTables.CohortMembers, "3", ("cohortid", "7"), ("userid", "1"));

        await harness.CarryAsync(MoodleTables.Users, source);

        using (QuietWork.Begin())
        {
            Assert.Equal(["7:Created"], await harness.CarryAsync(MoodleTables.Cohorts, source));
            Assert.Equal(["1:Created", "2:Created", "3:NotCarried:PersonNotBrought"], await harness.CarryAsync(MoodleTables.CohortMembers, source));
            Assert.Equal(["7:Unchanged"], await harness.CarryAsync(MoodleTables.Cohorts, source));
            Assert.Equal(["1:Unchanged", "2:Unchanged", "3:NotCarried:PersonNotBrought"], await harness.CarryAsync(MoodleTables.CohortMembers, source));
        }

        Assert.Equal(("warehouse-27", "Warehouse 2027", "Starters."), Assert.Single((await ListAsync(harness)).Select(cohort => (cohort.CohortId, cohort.Name, cohort.Description))));
        Assert.Equal(["ada", "bo"], await ListMembersAsync(harness, "warehouse-27"));
        Assert.Empty(observer.Events);
    }

    [Theory]
    [InlineData(MoodleCohortAnswers.Match, "7:Matched", 1)]
    [InlineData(MoodleCohortAnswers.New, "7:Created", 2)]
    public async Task ACohortWithANameTheSiteHasDoesWhatTheAnswerSays(string answer, string expected, int count)
    {
        await using var harness = await CreateAsync();

        await harness.RunAsync(services => services.GetRequiredService<ICohortService>().CreateAsync("warehouse 2027", "Ours"));

        var source = Cohorts();
        var questions = await harness.RunAsync(services => services.GetServices<IMoodleMappingSection>().Single(section => section.Name == "cohorts").GetQuestionsAsync(source, TestContext.Current.CancellationToken));

        Assert.Equal([(MoodleCohortAnswers.SameName, 1L)], questions.Select(question => (question.Key, question.Count ?? 0)));
        Assert.Equal([expected], await harness.CarryAsync(MoodleTables.Cohorts, source, new Dictionary<string, string> { [MoodleCohortAnswers.SameName] = answer }));

        // A second run changes nothing of the one that was here.
        source.Add(MoodleTables.Cohorts, "7", ("name", "Warehouse 2027"), ("description", "Changed"));
        await harness.CarryAsync(MoodleTables.Cohorts, source, new Dictionary<string, string> { [MoodleCohortAnswers.SameName] = answer });

        var cohorts = await ListAsync(harness);

        Assert.Equal(count, cohorts.Count);
        Assert.Contains(cohorts, cohort => cohort.Name == "warehouse 2027" && cohort.Description == "Ours");
    }

    [Fact]
    public async Task SomebodyTakenOutHereStaysOut()
    {
        await using var harness = await CreateAsync();
        var source = Cohorts();

        await harness.CarryAsync(MoodleTables.Users, source);
        await harness.CarryAsync(MoodleTables.Cohorts, source);
        await harness.CarryAsync(MoodleTables.CohortMembers, source);

        var ada = (await harness.ListUsersAsync()).Single(user => user.UserName == "ada").UserId;

        await harness.RunAsync(services => services.GetRequiredService<ICohortService>().RemoveMembersAsync("warehouse-27", [ada], "admin"));

        Assert.Equal(["1:Conflict:DeletedHere", "2:Unchanged"], await harness.CarryAsync(MoodleTables.CohortMembers, source));
        Assert.Equal(["bo"], await ListMembersAsync(harness, "warehouse-27"));
    }

    [Fact]
    public async Task AGroupOfACourseBecomesACohortNamedAfterBothWhenWanted()
    {
        await using var harness = await CreateAsync();
        var source = new StubRecordSource { Courses = [new MoodleSourceCourse("5", "FORK-1", "Forklift", null, default)] }
            .AddPerson("3", "ada", "ada@lab.test")
            .Add(MoodleTables.Groups, "9", ("courseid", "5"), ("name", "Night shift"))
            .Add(MoodleTables.GroupMembers, "1", ("groupid", "9"), ("userid", "3"));

        await harness.CarryAsync(MoodleTables.Users, source);

        Assert.Equal(["9:NotCarried:ChosenNot"], await harness.CarryAsync(MoodleTables.Groups, source));
        Assert.Equal(["1:NotCarried:ParentNotBrought"], await harness.CarryAsync(MoodleTables.GroupMembers, source));

        var answers = new Dictionary<string, string> { [MoodleCohortAnswers.Groups] = MoodleCohortAnswers.Cohort };

        Assert.Equal(["9:Created"], await harness.CarryAsync(MoodleTables.Groups, source, answers));
        Assert.Equal(["1:Created"], await harness.CarryAsync(MoodleTables.GroupMembers, source, answers));

        var cohort = Assert.Single(await ListAsync(harness));

        Assert.Equal("FORK-1: Night shift", cohort.Name);
        Assert.Equal(["ada"], await ListMembersAsync(harness, cohort.CohortId));
    }

    [Fact]
    public async Task WithoutCohortsTheReasonNamesTheFeature()
    {
        await using var harness = await MoodlePeopleTestServices.CreateAsync();
        var source = Cohorts();

        Assert.Equal(["7:NotCarried:FeatureOff"], await harness.CarryAsync(MoodleTables.Cohorts, source));
        Assert.Equal(["1:NotCarried:ParentNotBrought", "2:NotCarried:ParentNotBrought"], await harness.CarryAsync(MoodleTables.CohortMembers, source));
    }

    private static StubRecordSource Cohorts()
        => new StubRecordSource()
            .AddPerson("3", "ada", "ada@lab.test")
            .AddPerson("4", "bo", "bo@lab.test")
            .Add(MoodleTables.Cohorts, "7", ("name", "Warehouse 2027"), ("idnumber", "warehouse-27"), ("description", "<p>Starters.</p>"))
            .Add(MoodleTables.CohortMembers, "1", ("cohortid", "7"), ("userid", "3"))
            .Add(MoodleTables.CohortMembers, "2", ("cohortid", "7"), ("userid", "4"));

    private static Task<MoodleMoveHarness> CreateAsync(ICohortMembershipObserver observer = null)
        => MoodlePeopleTestServices.CreateAsync(
            services =>
            {
                services.AddScoped<ICohortService, DefaultCohortService>();

                if (observer is not null)
                {
                    services.AddSingleton(observer);
                }
            },
            createSchema: schema => CohortsIndexSchema.CreateAsync(schema),
            indexProviders: [new CohortIndexProvider(), new CohortMemberIndexProvider()],
            collections: [UsersConstants.CohortsCollectionName]);

    private static Task<IReadOnlyList<Cohort>> ListAsync(MoodleMoveHarness harness)
        => harness.RunAsync(services => services.GetRequiredService<ICohortService>().ListAsync());

    private static async Task<IReadOnlyList<string>> ListMembersAsync(MoodleMoveHarness harness, string cohortId)
    {
        var ids = await harness.RunAsync(services => services.GetRequiredService<ICohortService>().ListMemberIdsAsync(cohortId));

        return [.. (await harness.ListUsersAsync()).Where(user => ids.Contains(user.UserId)).Select(user => user.UserName)];
    }

    private sealed class RecordingCohortObserver : ICohortMembershipObserver
    {
        public List<string> Events { get; } = [];

        public Task MembersAddedAsync(Cohort cohort, IReadOnlyList<string> userIds, string actor, CancellationToken cancellationToken = default)
        {
            Events.Add("added");

            return Task.CompletedTask;
        }

        public Task MembersRemovedAsync(Cohort cohort, IReadOnlyList<string> userIds, string actor, CancellationToken cancellationToken = default)
        {
            Events.Add("removed");

            return Task.CompletedTask;
        }
    }
}
