using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Agent.Forms;

namespace CrestApps.OrchardCore.Tests.Agent.Forms;

/// <summary>
/// The fields a form tool call describes, and the workflow behind the form.
/// </summary>
public sealed class FormWorkflowBuilderTests
{
    [Fact]
    public void Fields_GetANameLiquidCanRead_AndText()
    {
        // Act
        var error = FormFieldDefinition.TryRead(JsonNode.Parse("""[{ "label": "Your name", "required": true }, { "label": "Topic", "type": "SELECT", "options": ["Booking", " ", "Other"] }]""").AsArray(), out var fields);

        // Assert
        Assert.Null(error);
        Assert.Equal(["Yourname", "Topic"], fields.Select(field => field.Name));
        Assert.Equal(["text", "select"], fields.Select(field => field.Type));
        Assert.Equal([true, false], fields.Select(field => field.Required));
        Assert.Equal(["Booking", "Other"], fields[1].Options);
    }

    [Theory]
    [InlineData("[]", "at least one field")]
    [InlineData("""[{ "name": "a" }]""", "needs a label")]
    [InlineData("""[{ "label": "CV", "type": "file" }]""", "the type 'file'")]
    [InlineData("""[{ "label": "Topic", "type": "select" }]""", "needs options")]
    [InlineData("""[{ "label": "!!!" }]""", "a name of letters and digits")]
    [InlineData("""[{ "label": "Name" }, { "label": "name" }]""", "two fields have the name")]
    [InlineData("""[{ "label": "Name", "name": "First" }, { "label": "Name", "name": "Last" }]""", "two fields have the label")]
    public void AFieldThatCannotWork_IsRefused(string fields, string expected)
    {
        // Act
        var error = FormFieldDefinition.TryRead(JsonNode.Parse(fields).AsArray(), out _);

        // Assert
        Assert.Contains(expected, error, StringComparison.Ordinal);
    }

    [Fact]
    public void TheWorkflow_ChecksRequiredFields_KeepsADraft_AndGivesAnswersBack()
    {
        // Act
        var workflow = Build("Message", email: null, thankYouPath: null);

        // Assert
        Assert.Equal(["start", "checkName", "validate", "store", "thank", "back"], Follow(workflow, ["Done", "Valid"]));
        Assert.Equal("keep", Next(workflow, "validate", "Invalid"));
        Assert.Equal("back", Next(workflow, "keep", "Done"));
        Assert.Equal("sorry", Next(workflow, "store", "Failed"));
        Assert.Equal("keep", Next(workflow, "sorry", "Done"));
        Assert.False(Activity(workflow, "store")["Properties"]["Publish"].GetValue<bool>());
        Assert.True(Activity(workflow, "start")["Properties"]["ValidateAntiforgeryToken"].GetValue<bool>());
        Assert.True(workflow["DeleteFinishedWorkflows"].GetValue<bool>());
        AssertEveryTransitionHasItsActivities(workflow);
    }

    [Theory]
    [InlineData("Message", "thank")]
    [InlineData(null, "sorry")]
    public void AnEmailThatFails_IsOnlyTheVisitorsProblem_WhenNothingElseKeepsTheMessage(string submissionType, string expected)
    {
        // Act
        var workflow = Build(submissionType, "owner@example.com", "/thanks");

        // Assert
        Assert.Equal(expected, Next(workflow, "email", "Failed"));
        Assert.Equal("""{{ "~/thanks" | href }}""", Activity(workflow, "thank")["Properties"]["Location"]["Expression"].GetValue<string>());
        AssertEveryTransitionHasItsActivities(workflow);
    }

    private static JsonObject Build(string submissionType, string email, string thankYouPath)
    {
        Assert.Null(FormFieldDefinition.TryRead(JsonNode.Parse("""[{ "label": "Name", "required": true }, { "label": "Message", "type": "textarea" }]""").AsArray(), out var fields));

        return FormWorkflowBuilder.Build("w1", "Contact", fields, submissionType, email, "Thanks!", thankYouPath);
    }

    private static List<string> Follow(JsonObject workflow, string[] outcomes)
    {
        var path = new List<string>();

        for (var alias = FormWorkflowBuilder.StartAlias; alias is not null && !path.Contains(alias); alias = outcomes.Select(outcome => Next(workflow, alias, outcome)).FirstOrDefault(next => next is not null))
        {
            path.Add(alias);
        }

        return path;
    }

    private static string Next(JsonObject workflow, string alias, string outcome)
        => workflow["Transitions"].AsArray()
            .SingleOrDefault(transition => transition["SourceActivityId"].GetValue<string>() == $"w1-{alias}" && transition["SourceOutcomeName"].GetValue<string>() == outcome)?
            ["DestinationActivityId"].GetValue<string>()["w1-".Length..];

    private static JsonNode Activity(JsonObject workflow, string alias)
        => workflow["Activities"].AsArray().Single(activity => activity["ActivityId"].GetValue<string>() == $"w1-{alias}");

    private static void AssertEveryTransitionHasItsActivities(JsonObject workflow)
    {
        var ids = workflow["Activities"].AsArray().Select(activity => activity["ActivityId"].GetValue<string>()).ToArray();

        Assert.Equal(ids.Length, ids.Distinct().Count());
        Assert.All(workflow["Transitions"].AsArray(), transition =>
        {
            Assert.Contains(transition["SourceActivityId"].GetValue<string>(), ids);
            Assert.Contains(transition["DestinationActivityId"].GetValue<string>(), ids);
        });
    }
}
