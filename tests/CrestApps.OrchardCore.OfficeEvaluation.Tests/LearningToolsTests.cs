using System.Text.Json.Nodes;
using CrestApps.OrchardCore.OfficeEvaluation.Running;
using CrestApps.OrchardCore.Testing;

namespace CrestApps.OrchardCore.OfficeEvaluation.Tests;

/// <summary>
/// Training, as the people manager, a store manager and a clerk of the reference company do it through the tools.
/// </summary>
public sealed class LearningToolsTests : IClassFixture<OfficeSiteFixture>
{
    private const string PeopleManager = "hannah.okafor";
    private const string StoreManager = "marisol.vega";
    private const string BillingClerk = "bella.tran";

    private readonly OfficeSite _site;

    public LearningToolsTests(OfficeSiteFixture fixture)
    {
        Assert.SkipWhen(TestDatabase.IsSqlServer, "A task starts from a snapshot, which needs SQLite.");

        _site = fixture.Site;
    }

    [Fact]
    public async Task EnrollingATeam_LeavesWhoIsEnrolledAlready_AndSaysSo()
    {
        // Arrange
        var hannah = new PersonaToolCaller(_site, PeopleManager);
        var one = await CallAsync(hannah, "enrollLearners", new JsonObject { ["course"] = "Fair job interviews", ["people"] = new JsonArray("Bella Tran") });

        // Act
        var team = await CallAsync(hannah, "enrollLearners", new JsonObject { ["course"] = "Fair job interviews", ["team"] = "Finance", ["due"] = "2027-01-15" });
        var lifting = await CallAsync(hannah, "enrollLearners", new JsonObject { ["course"] = "lifting without getting hurt", ["people"] = new JsonArray("samir.patel", "ruben.castillo@example.com", "Nobody Here") });
        var listed = await CallAsync(hannah, "listEnrollments", new JsonObject { ["course"] = "Fair job interviews", ["person"] = "victor.lindqvist" });

        // Assert
        Assert.Equal(["bella.tran"], UserNames(one, "enrolled"));
        Assert.Equal("Bella Tran", one["enrolled"][0]["person"].GetValue<string>());
        Assert.Equal(["victor.lindqvist"], UserNames(team, "enrolled"));
        Assert.Equal("2027-01-15T23:59:59-06:00", team["enrolled"][0]["due"].GetValue<string>());
        Assert.Equal(["bella.tran"], UserNames(team, "skipped"));
        Assert.Contains("enrolled already", team["skipped"][0]["reason"].GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains("1 left as they are", team["message"].GetValue<string>(), StringComparison.Ordinal);

        Assert.Empty(UserNames(lifting, "enrolled"));
        Assert.Equal(["ruben.castillo", "samir.patel"], UserNames(lifting, "skipped"));
        Assert.Contains("completed the course before", lifting["skipped"].AsArray().Single(person => person["userName"].GetValue<string>() == "samir.patel")["reason"].GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal("Nobody Here", lifting["failed"][0]["person"].GetValue<string>());

        Assert.Equal(1, listed["total"].GetValue<int>());
        Assert.Equal("Active", listed["enrollments"][0]["status"].GetValue<string>());
    }

    [Fact]
    public async Task AnEnrollment_IsExtended_AndWithdrawnWithAReason()
    {
        // Arrange
        var hannah = new PersonaToolCaller(_site, PeopleManager);
        var enrolled = await CallAsync(hannah, "enrollLearners", new JsonObject { ["course"] = "Taking card payments", ["people"] = new JsonArray("paul.novak") });
        var number = enrolled["enrolled"][0]["enrollment"].GetValue<string>();

        // Act
        var extended = await CallAsync(hannah, "extendEnrollment", new JsonObject { ["enrollment"] = number, ["due"] = "2027-02-01", ["reason"] = "Busy month" });
        var unexplained = await hannah.CallAsync("setEnrollmentStatus", new JsonObject { ["enrollment"] = number, ["status"] = "Withdrawn" });
        await CallAsync(hannah, "setEnrollmentStatus", new JsonObject { ["enrollment"] = number, ["status"] = "Withdrawn", ["reason"] = "Enrolled by mistake" });
        var listed = await CallAsync(hannah, "listEnrollments", new JsonObject { ["number"] = number });

        // Assert
        Assert.Contains("2027-02-01T23:59:59", extended.ToJsonString(), StringComparison.Ordinal);
        Assert.Contains("reason", unexplained, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("Withdrawn", listed["enrollments"][0]["status"].GetValue<string>());
    }

    [Fact]
    public async Task ARuleMadeInTheChat_DoesWhatItsPreviewShows()
    {
        // Arrange: Samir completed the course and Ruben is on it.
        var hannah = new PersonaToolCaller(_site, PeopleManager);
        var saved = await CallAsync(hannah, "saveRecord", new JsonObject
        {
            ["kind"] = "learningRequirement",
            ["values"] = new JsonObject
            {
                ["Name"] = "Lifting for everyone who carries",
                ["Enabled"] = true,
                ["TargetKind"] = "Course",
                ["TargetId"] = "Lifting without getting hurt",
                ["UserNames"] = "samir.patel, ruben.castillo, paul.novak",
                ["DueRule"] = "FixedDate",
                ["DueDate"] = "2027-01-29",
            },
        });

        // Act
        var preview = await CallAsync(hannah, "previewRequiredLearning", new JsonObject { ["rule"] = "Lifting for everyone who carries" });
        var untouched = await CallAsync(hannah, "listRequiredLearningPeople", new JsonObject { ["rule"] = "Lifting for everyone who carries" });
        var withoutToken = await hannah.CallAsync("runRequiredLearning", new JsonObject { ["rule"] = "Lifting for everyone who carries" });
        var run = await CallAsync(hannah, "runRequiredLearning", new JsonObject { ["rule"] = "Lifting for everyone who carries", ["previewToken"] = preview["previewToken"].GetValue<string>() });
        var people = await CallAsync(hannah, "listRequiredLearningPeople", new JsonObject { ["rule"] = "Lifting for everyone who carries" });
        var again = await CallAsync(hannah, "previewRequiredLearning", new JsonObject { ["rule"] = "Lifting for everyone who carries" });

        // Assert
        Assert.DoesNotContain("TargetId", saved["errors"]?.ToJsonString() ?? string.Empty, StringComparison.Ordinal);
        Assert.Equal(3, preview["newlyRequiredCount"].GetValue<int>());
        Assert.Equal(
            ["paul.novak: is enrolled and told", "ruben.castillo: is enrolled already and is told that it is required", "samir.patel: completed it before, so is only marked completed"],
            preview["newlyRequired"].AsArray().Select(person => $"{UserNameIn(person["person"].GetValue<string>())}: {person["what"].GetValue<string>()}").Order(StringComparer.Ordinal));
        Assert.Equal(0, untouched["total"].GetValue<int>());
        Assert.StartsWith("The rule was not run", withoutToken, StringComparison.Ordinal);

        Assert.Equal((3, 3, 0), (run["covered"].GetValue<int>(), run["newlyRequired"].GetValue<int>(), run["noLongerRequired"].GetValue<int>()));
        Assert.Equal(
            preview["newlyRequired"].AsArray().Select(person => (person["person"].GetValue<string>(), person["due"].GetValue<string>())).Order(),
            people["people"].AsArray().Select(person => (person["person"].GetValue<string>(), person["due"].GetValue<string>())).Order());
        Assert.Equal("Completed", people["people"].AsArray().Single(person => person["person"].GetValue<string>().Contains("samir", StringComparison.Ordinal))["state"].GetValue<string>());
        Assert.Equal(0, again["newlyRequiredCount"].GetValue<int>());
        Assert.Null(again["previewToken"]);
    }

    [Fact]
    public async Task AManager_SeesOnlyTheirOwnReports_AndALearnerOnlyTheirOwnRecord()
    {
        // Arrange
        var hannah = new PersonaToolCaller(_site, PeopleManager);
        var marisol = new PersonaToolCaller(_site, StoreManager);
        var bella = new PersonaToolCaller(_site, BillingClerk);

        // Act
        var ofHannah = await CallAsync(hannah, "getTeamRequiredLearning", []);
        var ofMarisol = await CallAsync(marisol, "getTeamRequiredLearning", []);
        var own = await CallAsync(bella, "getLearnerRecord", []);

        // Assert: only Paul, of those with an account, reports to Hannah, and nobody to Marisol.
        Assert.Equal(["Paul Novak"], ofHannah["people"].AsArray().Select(person => person["person"].GetValue<string>()));
        Assert.Equal(0, ofMarisol["reports"].GetValue<int>());
        Assert.Contains("Handling bank details", own.ToJsonString(), StringComparison.Ordinal);

        Assert.False(await bella.IsPermittedAsync("getTeamRequiredLearning", []));
        Assert.False(await bella.IsPermittedAsync("getLearnerRecord", new JsonObject { ["person"] = "Victor Lindqvist" }));
        Assert.True(await bella.IsPermittedAsync("getLearnerRecord", new JsonObject { ["person"] = "Bella Tran" }));
        Assert.False(await bella.IsPermittedAsync("listEnrollments", []));
        Assert.False(await marisol.IsPermittedAsync("enrollLearners", new JsonObject { ["course"] = "Fire safety", ["people"] = new JsonArray("me") }));
        Assert.False(await marisol.IsPermittedAsync("listRequiredLearningPeople", []));
    }

    [Fact]
    public async Task WhoIsLate_IsListedAcrossTheRules()
    {
        // Arrange
        var hannah = new PersonaToolCaller(_site, PeopleManager);

        // Act
        var late = await CallAsync(hannah, "listRequiredLearningPeople", new JsonObject { ["state"] = "Overdue", ["pageSize"] = 2 });
        var all = new List<JsonNode>();

        for (var page = 1; page == 1 || all.Count < late["total"].GetValue<int>(); page++)
        {
            var shown = (await CallAsync(hannah, "listRequiredLearningPeople", new JsonObject { ["state"] = "Overdue", ["pageSize"] = 2, ["page"] = page }))["people"].AsArray();

            Assert.NotEmpty(shown);
            all.AddRange(shown);
        }

        var exempt = await CallAsync(hannah, "listRequiredLearningPeople", new JsonObject { ["person"] = "Marisol Vega", ["state"] = "Exempt" });

        // Assert: nobody twice, and Ruben never started the fire safety course that was due in November.
        Assert.Equal(all.Count, all.Select(person => person["person"] + "|" + person["ruleId"]).Distinct(StringComparer.Ordinal).Count());
        Assert.Contains(all, person => person["person"].GetValue<string>().Contains("ruben", StringComparison.OrdinalIgnoreCase) && person["training"].GetValue<string>() == "Fire safety");
        Assert.Contains("fire department", Assert.Single(exempt["people"].AsArray())["exemptBecause"].GetValue<string>(), StringComparison.Ordinal);
    }

    private static IEnumerable<string> UserNames(JsonNode answer, string list)
        => answer[list].AsArray().Select(person => person["userName"].GetValue<string>()).Order(StringComparer.Ordinal);

    // "Paul Novak (paul.novak)" or "paul.novak".
    private static string UserNameIn(string person)
        => person.Contains('(', StringComparison.Ordinal) ? person.Split('(')[1].TrimEnd(')') : person;

    private static async Task<JsonNode> CallAsync(PersonaToolCaller caller, string tool, JsonObject arguments)
    {
        Assert.True(await caller.IsPermittedAsync(tool, arguments), $"{tool} is not permitted.");

        var result = await caller.CallAsync(tool, arguments);

        Assert.True(result.StartsWith('{'), $"{tool}: {result}");

        return JsonNode.Parse(result);
    }
}
