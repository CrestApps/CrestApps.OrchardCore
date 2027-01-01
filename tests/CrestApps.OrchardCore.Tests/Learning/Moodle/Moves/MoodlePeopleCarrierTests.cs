using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.People;
using CrestApps.OrchardCore.Users;
using CrestApps.OrchardCore.Users.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement.Metadata.Builders;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Entities;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle.Moves;

public sealed class MoodlePeopleCarrierTests
{
    [Fact]
    public async Task ANewPersonGetsAUserWithoutPasswordOrRoles()
    {
        await using var harness = await MoodlePeopleTestServices.CreateAsync();
        var source = new StubRecordSource().AddPerson("3", "ada", "Ada@Lab.test", ("firstname", "Ada"), ("middlename", "K."), ("lastname", "Lindqvist"), ("lang", "pt_br"), ("timezone", "Europe/Stockholm"));

        Assert.Equal(["3:Created"], await harness.CarryAsync(MoodleTables.Users, source));

        var user = Assert.Single(await harness.ListUsersAsync());
        var name = user.GetOrCreate<UserFullNamePart>();

        Assert.Equal(("ada", "Ada@Lab.test", true, true), (user.UserName, user.Email, user.EmailConfirmed, user.IsEnabled));
        Assert.Equal(("Ada", "K.", "Lindqvist"), (name.FirstName, name.MiddleName, name.LastName));
        Assert.Equal("pt-BR", (string)user.Properties["UserLocalizationSettings"]["Culture"]);
        Assert.Equal("Europe/Stockholm", (string)user.Properties["UserTimeZone"]["TimeZoneId"]);
        Assert.Null(user.PasswordHash);
        Assert.Empty(user.RoleNames);
    }

    [Theory]
    [InlineData("de_wp", "de")]
    [InlineData("EN", "en")]
    [InlineData("nl", null)]
    public async Task ALanguageTheSiteDoesNotHaveIsLeftOut(string language, string expected)
    {
        await using var harness = await MoodlePeopleTestServices.CreateAsync();

        await harness.CarryAsync(MoodleTables.Users, new StubRecordSource().AddPerson("3", "ada", "ada@lab.test", ("lang", language)));

        var user = Assert.Single(await harness.ListUsersAsync());

        Assert.Equal(expected, (string)user.Properties["UserLocalizationSettings"]?["Culture"]);
        Assert.Null(user.Properties["UserTimeZone"]);
    }

    [Fact]
    public async Task SomebodyWhoCanNotBeAUserIsLeftOutWithTheReason()
    {
        await using var harness = await MoodlePeopleTestServices.CreateAsync();
        var source = new StubRecordSource()
            .AddPerson("1", "guest", "root@localhost")
            .AddPerson("2", "gone@lab.test.17", "2c42e5cf1cdbafea04ed267018ef1511", ("deleted", "1"))
            .AddPerson("3", "nomail", "")
            .AddPerson("4", "badmail", "not an email")
            .AddPerson("5", "suspended", "suspended@lab.test", ("suspended", "1"));

        Assert.Equal(
            [
                "1:NotCarried:SystemAccount",
                "2:NotCarried:DeletedInMoodle",
                "3:NotCarried:NoEmail",
                "4:NotCarried:NoEmail",
                "5:Created",
            ],
            await harness.CarryAsync(MoodleTables.Users, source));
        Assert.False(Assert.Single(await harness.ListUsersAsync()).IsEnabled);
    }

    [Fact]
    public async Task APersonWithAUserHereKeepsItAsItIs()
    {
        await using var harness = await MoodlePeopleTestServices.CreateAsync();

        await harness.AddUserAsync("here", "a.lindqvist", "ADA@lab.test", true, "Editor");

        var before = Assert.Single(await harness.ListUsersAsync());
        var source = new StubRecordSource().AddPerson("3", "ada", "ada@lab.test", ("suspended", "1"), ("timezone", "Europe/Stockholm"));

        Assert.Equal(["3:Matched"], await harness.CarryAsync(MoodleTables.Users, source));

        // A change in Moodle changes nothing either.
        source.AddPerson("3", "ada", "ada@lab.test", ("firstname", "Renamed"));
        Assert.Equal(["3:Unchanged"], await harness.CarryAsync(MoodleTables.Users, source));

        var after = Assert.Single(await harness.ListUsersAsync());

        Assert.Equal(before.PasswordHash, after.PasswordHash);
        Assert.Equal(["Editor"], after.RoleNames);
        Assert.Equal(("a.lindqvist", "ADA@lab.test", true), (after.UserName, after.Email, after.IsEnabled));
        Assert.Equal(before.Properties.ToJsonString(), after.Properties.ToJsonString());
    }

    [Theory]
    [InlineData(null, "3:NotCarried:ExistsHereUnconfirmed")]
    [InlineData(MoodlePeopleAnswers.Confirmed, "3:NotCarried:ExistsHereUnconfirmed")]
    [InlineData(MoodlePeopleAnswers.Match, "3:Matched")]
    [InlineData(MoodlePeopleAnswers.Skip, "3:NotCarried:ExistsHere")]
    public async Task AUserWhoNeverProvedTheEmailGetsNobodysRecordsUnlessChosen(string answer, string expected)
    {
        await using var harness = await MoodlePeopleTestServices.CreateAsync();

        await harness.AddUserAsync("squatter", "squatter", "ada@lab.test", isConfirmed: false);

        Assert.Equal([expected], await harness.CarryAsync(MoodleTables.Users, new StubRecordSource().AddPerson("3", "ada", "ada@lab.test"), Answer((MoodlePeopleAnswers.Existing, answer))));
    }

    [Fact]
    public async Task AccountsWithOneEmailNeedAnAnswer()
    {
        var source = new StubRecordSource()
            .AddPerson("3", "gus", "shared@lab.test")
            .AddPerson("4", "hana", "Shared@lab.test");
        var question = MoodlePeople.GetSharedEmailQuestion("shared@lab.test");

        await AssertAsync(null, 0, "3:NotCarried:Unanswered", "4:NotCarried:Unanswered");
        await AssertAsync(MoodlePeopleAnswers.None, 0, "3:NotCarried:SharedEmail", "4:NotCarried:SharedEmail");
        await AssertAsync("only:4", 1, "3:NotCarried:SharedEmail", "4:Created");
        await AssertAsync(MoodlePeopleAnswers.Merge, 1, "3:Created", "4:Matched:SamePerson");

        async Task AssertAsync(string answer, int users, params string[] expected)
        {
            await using var harness = await MoodlePeopleTestServices.CreateAsync();

            Assert.Equal(expected, await harness.CarryAsync(MoodleTables.Users, source, Answer((question, answer))));
            Assert.Equal(users, (await harness.ListUsersAsync()).Count);
        }
    }

    [Fact]
    public async Task OnePersonWithTwoAccountsIsOneUserAlsoInSeparateBatches()
    {
        await using var harness = await MoodlePeopleTestServices.CreateAsync();
        var answers = Answer((MoodlePeople.GetSharedEmailQuestion("shared@lab.test"), MoodlePeopleAnswers.Merge));
        var source = new StubRecordSource()
            .AddPerson("3", "gus", "shared@lab.test")
            .AddPerson("4", "hana", "Shared@lab.test");

        Assert.Equal(["3:Created"], await harness.CarryAsync(MoodleTables.Users, source, answers, only: ["3"]));
        Assert.Equal(["4:Matched:SamePerson"], await harness.CarryAsync(MoodleTables.Users, source, answers, only: ["4"]));

        var targets = await harness.FindTargetsAsync(source, MoodleTables.Users, "3", "4");

        Assert.Equal(2, targets.Count);
        Assert.Single(targets.Values.Distinct());
    }

    [Fact]
    public async Task TheNameIsTheOneOfMoodleOrTheEmailAndGetsANumberWhenTaken()
    {
        await using var harness = await MoodlePeopleTestServices.CreateAsync();

        await harness.AddUserAsync("boss", "admin", "boss@lab.test");
        await harness.CarryAsync(MoodleTables.Users, new StubRecordSource().AddPerson("2", "admin", "admin@lab.test").AddPerson("3", "ad min", "other@lab.test"));
        await harness.CarryAsync(MoodleTables.Users, new StubRecordSource().AddPerson("4", "zoe", "zoe@lab.test"), Answer((MoodlePeopleAnswers.UserName, MoodlePeopleAnswers.Email)));

        Assert.Equal(["ad-min", "admin", "admin-2", "zoe@lab.test"], (await harness.ListUsersAsync()).Select(user => user.UserName));
    }

    [Fact]
    public async Task ASecondRunTakesOverWhatChangedInMoodleUnlessSomebodyChangedItHere()
    {
        await using var harness = await MoodlePeopleTestServices.CreateAsync();
        var source = new StubRecordSource().AddPerson("3", "ada", "ada@lab.test").AddPerson("4", "bo", "bo@lab.test").AddPerson("5", "cy", "cy@lab.test");

        await harness.CarryAsync(MoodleTables.Users, source);
        Assert.Equal(["3:Unchanged", "4:Unchanged", "5:Unchanged"], await harness.CarryAsync(MoodleTables.Users, source));

        await harness.ChangeUserAsync("bo", user => user.IsEnabled = false);
        source.AddPerson("3", "ada", "ada.new@lab.test", ("lastname", "Married"));
        source.AddPerson("4", "bo", "bo@lab.test", ("lastname", "Married"));
        source.AddPerson("5", "cy", "bo@lab.test");

        // The email of the fifth is now that of the fourth, in Moodle too: a question about it comes first.
        Assert.Equal(["3:Updated", "4:NotCarried:Unanswered", "5:NotCarried:Unanswered"], await harness.CarryAsync(MoodleTables.Users, source));

        source.AddPerson("5", "cy", "cy@lab.test");
        Assert.Equal(["3:Unchanged", "4:Conflict:ChangedHere", "5:Unchanged"], await harness.CarryAsync(MoodleTables.Users, source));

        var users = await harness.ListUsersAsync();

        Assert.Equal("ada.new@lab.test", users[0].Email);
        Assert.Equal("Married", users[0].GetOrCreate<UserFullNamePart>().LastName);
        Assert.Equal("Person", users[1].GetOrCreate<UserFullNamePart>().LastName);
    }

    [Fact]
    public async Task ABatchThatStoppedHalfwayIsDoneAgainWithoutASecondUser()
    {
        await using var harness = await MoodlePeopleTestServices.CreateAsync();
        var source = new StubRecordSource().AddPerson("3", "ada", "ada@lab.test");

        await harness.CarryAsync(MoodleTables.Users, source);

        // The user was made, but the ledger of another site key knows nothing of it: the mark on the user does.
        await harness.ForgetLedgerAsync();

        Assert.Equal(["3:Created"], await harness.CarryAsync(MoodleTables.Users, source));
        Assert.Single(await harness.ListUsersAsync());
    }

    [Fact]
    public async Task AProfileFieldGoesWhereItsAnswerSays()
    {
        var part = new ContentPartDefinitionBuilder()
            .Named("WorkProfile")
            .WithField("StaffId", field => field.OfType("TextField"))
            .WithField("Hired", field => field.OfType("DateField"))
            .Build();
        var type = new ContentTypeDefinition(
            "WorkProfile",
            "Work profile",
            [new ContentTypePartDefinition("WorkProfile", part, [])],
            new JsonObject { [nameof(ContentTypeSettings)] = new JsonObject { ["Stereotype"] = "CustomUserSettings" } });

        await using var harness = await MoodlePeopleTestServices.CreateAsync(types: [type]);
        var source = new StubRecordSource()
            .AddPerson("3", "ada", "ada@lab.test", ("phone1", "+46 8 123"), ("city", "Labtown"))
            .Add(MoodleTables.UserInfoData, "1", ("userid", "3"), ("shortname", "staffid"), ("datatype", "text"), ("data", "W-001"))
            .Add(MoodleTables.UserInfoData, "2", ("userid", "3"), ("shortname", "hired"), ("datatype", "datetime"), ("data", "1701172800"));
        var questions = await harness.RunAsync(async services => await services.GetServices<IMoodleMappingSection>().Single(section => section.Name == "profile").GetQuestionsAsync(source, TestContext.Current.CancellationToken));

        Assert.Equal(
            [("column:city", "none"), ("column:phone1", "phone"), ("field:hired", "WorkProfile.WorkProfile.Hired"), ("field:staffid", "WorkProfile.WorkProfile.StaffId")],
            questions.Select(question => (question.Key, question.Suggestion)));

        await harness.CarryAsync(MoodleTables.Users, source, questions.ToDictionary(question => question.Key, question => question.Suggestion));

        var user = Assert.Single(await harness.ListUsersAsync());

        Assert.Equal("+46 8 123", user.PhoneNumber);
        Assert.Equal("W-001", (string)user.Properties["WorkProfile"]["WorkProfile"]["StaffId"]["Text"]);
        Assert.Equal(new DateTime(2023, 11, 28, 0, 0, 0, DateTimeKind.Utc), user.Properties["WorkProfile"]["WorkProfile"]["Hired"]["Value"].GetValue<DateTime>());
        Assert.DoesNotContain("Labtown", user.Properties.ToJsonString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ThePictureComesAlongInItsLargestSize()
    {
        var pictures = new Dictionary<string, string>();
        var writer = new Mock<IUserAvatarWriter>();

        writer
            .Setup(avatars => avatars.SetAvatarAsync(It.IsAny<IUser>(), It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .Returns(async (IUser user, Stream content, CancellationToken cancellationToken) =>
            {
                using var reader = new StreamReader(content);

                pictures[user.UserName] = await reader.ReadToEndAsync(cancellationToken);

                return true;
            });

        await using var harness = await MoodlePeopleTestServices.CreateAsync(services => services.AddSingleton(writer.Object));
        var source = new StubRecordSource().AddPerson("3", "ada", "ada@lab.test").AddPerson("4", "bo", "bo@lab.test");

        source.Add(MoodleTables.Files, "1", ("contextid", "c3"), ("component", "user"), ("filearea", "icon"), ("filename", "f1.png"), ("contenthash", source.AddFile("small"u8.ToArray())));
        source.Add(MoodleTables.Files, "2", ("contextid", "c3"), ("component", "user"), ("filearea", "icon"), ("filename", "f3.png"), ("contenthash", source.AddFile("large"u8.ToArray())));
        source.Add(MoodleTables.Files, "3", ("contextid", "c4"), ("component", "user"), ("filearea", "private"), ("filename", "f3.png"), ("contenthash", source.AddFile("private"u8.ToArray())));
        await harness.CarryAsync(MoodleTables.Users, source);

        Assert.Equal(new Dictionary<string, string> { ["ada"] = "large" }, pictures);
    }

    [Fact]
    public async Task ADryRunSaysTheSameAndMakesNobody()
    {
        await using var harness = await MoodlePeopleTestServices.CreateAsync();
        var source = new StubRecordSource().AddPerson("1", "guest", "root@localhost").AddPerson("3", "ada", "ada@lab.test");
        var dry = await harness.CarryAsync(MoodleTables.Users, source, isDryRun: true);

        Assert.Empty(await harness.ListUsersAsync());
        Assert.Equal(dry, await harness.CarryAsync(MoodleTables.Users, source));
    }

    private static Dictionary<string, string> Answer(params (string Key, string Value)[] answers)
        => answers.Where(answer => answer.Value is not null).ToDictionary(answer => answer.Key, answer => answer.Value);
}
