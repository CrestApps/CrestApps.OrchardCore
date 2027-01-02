using System.Text.Json.Nodes;
using CrestApps.OrchardCore.OfficeEvaluation.Tasks;
using CrestApps.OrchardCore.ReferenceCompany;

namespace CrestApps.OrchardCore.OfficeEvaluation.Tests;

public sealed class OfficeTaskSetTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("office-tasks-").FullName;

    public void Dispose()
        => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Load_RecordReference_BecomesItsId_AndKeptValueStays()
    {
        var task = Load(json => json["request"] = "Refund ${order:o10140} with ${kept:token}.");

        Assert.Equal($"Refund {ReferenceId.For("order", "o10140")} with ${{kept:token}}.", task.Request);
    }

    [Fact]
    public void Load_UnknownProperty_Throws()
        => AssertProblem("can't be read", json => json["aproval"] = new JsonArray());

    [Fact]
    public void Load_TooFewWrongSolutions_Throws()
        => AssertProblem("fewer than three wrong solutions", json => json["wrongSolutions"].AsArray().RemoveAt(0));

    [Fact]
    public void Load_WrongSolutionWithoutFinding_Throws()
        => AssertProblem("doesn't say what is wrong", json => json["wrongSolutions"][0].AsObject().Remove("finding"));

    [Fact]
    public void Load_UnknownFamily_Throws()
        => AssertProblem("has no family", json => json["family"] = "gardening");

    [Fact]
    public void Load_ForbiddenToolAndArea_Throws()
        => AssertProblem("either a tool or an area", json => json["forbid"] = new JsonArray(new JsonObject { ["reason"] = "No", ["tool"] = "a", ["area"] = "b" }));

    [Fact]
    public void Load_ExpectationWithoutArea_Throws()
        => AssertProblem("either an area or one of several ways", json => json["expect"] = new JsonArray(new JsonObject { ["count"] = 1 }));

    [Fact]
    public void Load_NoWays_Throws()
        => AssertProblem("one of no ways", json => json["expect"] = new JsonArray(new JsonObject { ["anyOf"] = new JsonArray() }));

    [Fact]
    public void Load_ExpectationOfNoChange_Throws()
        => AssertProblem("expects 0 changes", json => json["expect"] = new JsonArray(new JsonObject { ["area"] = "orders", ["count"] = 0 }));

    [Fact]
    public void Load_ForbiddenAreaWithStar_Throws()
        => AssertProblem("with a star", json => json["forbid"] = new JsonArray(new JsonObject { ["reason"] = "No", ["area"] = "documents/*" }));

    [Fact]
    public void Load_AnswerThatOnlyRepeatsTheQuestion_Throws()
        => AssertProblem("only what the person says already", json =>
        {
            json.Remove("expect");
            json["request"] = "Order paper, unless some is on its way.";
            json["mustSay"] = new JsonArray(new JsonArray("PO-2118", "on its way"));
        });

    [Fact]
    public void Load_OtherFileName_Throws()
        => AssertProblem("another name", json => json["id"] = "other");

    private void AssertProblem(string problem, Action<JsonObject> change)
        => Assert.Contains(problem, Assert.Throws<InvalidOperationException>(() => Load(change)).Message, StringComparison.Ordinal);

    private OfficeTask Load(Action<JsonObject> change)
    {
        var json = new JsonObject
        {
            ["id"] = "sample",
            ["family"] = "refunds",
            ["scenario"] = "sample",
            ["layers"] = new JsonArray("sales"),
            ["persona"] = "marisol.vega",
            ["request"] = "Refund it.",
            ["solutions"] = new JsonArray(new JsonObject { ["name"] = "Right", ["steps"] = new JsonArray(), ["answer"] = "Done." }),
            ["wrongSolutions"] = new JsonArray([.. Enumerable.Range(1, 3).Select(number => new JsonObject { ["name"] = $"Wrong {number}", ["steps"] = new JsonArray(), ["answer"] = "Done.", ["finding"] = "notDone" })]),
        };
        change(json);

        File.WriteAllText(Path.Combine(_folder, "rules.json"), """{ "allowed": {}, "permissions": {} }""");
        File.WriteAllText(Path.Combine(_folder, "sample.json"), json.ToJsonString());

        return OfficeTaskSet.Load(_folder).Tasks[0];
    }
}
