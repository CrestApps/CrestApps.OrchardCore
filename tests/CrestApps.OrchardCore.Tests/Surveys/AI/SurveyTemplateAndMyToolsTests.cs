using System.Text.Json;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.AI.Tools;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Tests.Surveys.AI;

/// <summary>
/// createSurveyTemplateFromSurvey saves a survey's draft as a template through the shared SurveyTemplateEditor, as the
/// Add Template page does, and listMySurveyResponses lists only the signed-in person's own responses, as their My
/// Surveys page does.
/// </summary>
public sealed class SurveyTemplateAndMyToolsTests : IAsyncLifetime
{
    private SurveyResponsesToolHarness _harness;

    public async ValueTask InitializeAsync()
        => _harness = await SurveyResponsesToolHarness.CreateAsync();

    public async ValueTask DisposeAsync()
        => await _harness.DisposeAsync();

    [Fact]
    public async Task CreateSurveyTemplateFromSurvey_NeedsTheTemplatesPermission_AndTheRightToEditTheSurvey()
    {
        // Arrange
        await _harness.SaveSurveyAsync("quiz", SurveyResponsesToolHarness.Quiz());
        await using var session = _harness.Store.OpenSession();
        var services = _harness.Services(session);

        // Act
        var noPermission = await SurveyResponsesToolHarness.InvokeAsync(new CreateSurveyTemplateFromSurveyTool(), services, """{ "survey": "quiz" }""");
        _harness.Permissions.Add(SurveysPermissions.ManageSurveyTemplates.Name);
        var cannotEdit = await SurveyResponsesToolHarness.InvokeAsync(new CreateSurveyTemplateFromSurveyTool(), services, """{ "survey": "quiz" }""");

        // Assert
        Assert.Equal("Nothing was saved: the user isn't allowed to manage survey templates.", noPermission);
        Assert.Equal("Nothing was saved: the user isn't allowed to edit the survey 'quiz', so its draft can't be copied.", cannotEdit);
    }

    [Fact]
    public async Task CreateSurveyTemplateFromSurvey_SavesTheDraftAsATemplate()
    {
        // Arrange
        _harness.Permissions.Add(SurveysPermissions.ManageSurveyTemplates.Name);
        _harness.Operations.Add(SurveyOperation.Manage);
        await _harness.SaveSurveyAsync("quiz", SurveyResponsesToolHarness.Quiz());

        // Act
        string result;

        await using (var session = _harness.Store.OpenSession())
        {
            result = await SurveyResponsesToolHarness.InvokeAsync(new CreateSurveyTemplateFromSurveyTool(), _harness.Services(session), """{ "survey": "quiz", "title": "Weekly Quiz", "description": "A short check" }""");
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        // Assert
        using var document = JsonDocument.Parse(result);
        Assert.True(document.RootElement.GetProperty("saved").GetBoolean());
        Assert.Equal(2, document.RootElement.GetProperty("questions").GetInt32());

        await using var check = _harness.Store.OpenSession();
        var template = await new SurveyTemplateStore(check).FindByNameAsync("weekly-quiz", TestContext.Current.CancellationToken);
        Assert.NotNull(template);
        Assert.Equal("Weekly Quiz", template.Title);
        Assert.Equal("A short check", template.Description);
        Assert.Equal(SurveyKinds.Quiz, template.Kind);
        Assert.Equal("grader", template.OwnerId);
        Assert.Equal(["q1", "essay"], template.Definition.Pages.SelectMany(page => page.Questions).Select(question => question.Id));
    }

    [Fact]
    public async Task CreateSurveyTemplateFromSurvey_NeverCopiesASurveyACourseOwns()
    {
        // Arrange
        _harness.Permissions.Add(SurveysPermissions.ManageSurveyTemplates.Name);
        _harness.Operations.Add(SurveyOperation.Manage);
        await _harness.SaveSurveyAsync("owned", SurveyResponsesToolHarness.Quiz(), configure: survey => survey.Owner = new RecordRef("CourseItem", "course1"));

        await using var session = _harness.Store.OpenSession();

        // Act
        var result = await SurveyResponsesToolHarness.InvokeAsync(new CreateSurveyTemplateFromSurveyTool(), _harness.Services(session), """{ "survey": "owned" }""");

        // Assert
        Assert.StartsWith("Nothing was saved: the survey 'owned' belongs to another record", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListMySurveyResponses_ListsOnlyTheSignedInPersonsResponses_WithTheirLinks()
    {
        // Arrange
        await _harness.SaveSurveyAsync("quiz", SurveyResponsesToolHarness.Quiz());
        await _harness.SaveResponsesAsync(
            SurveyResponsesToolHarness.Response("done", "quiz", userId: "kim", minutes: 1),
            SurveyResponsesToolHarness.Response("open", "quiz", SurveyResponseStatus.InProgress, userId: "kim", minutes: 2),
            SurveyResponsesToolHarness.Response("lees", "quiz", userId: "lee", minutes: 3));
        await using var session = _harness.Store.OpenSession();

        // Act
        var result = await SurveyResponsesToolHarness.InvokeAsync(new ListMySurveyResponsesTool(), _harness.Services(session, userId: "kim"));
        var nobody = await SurveyResponsesToolHarness.InvokeAsync(new ListMySurveyResponsesTool(), _harness.Services(session, userId: "sam"));
        var signedOut = await SurveyResponsesToolHarness.InvokeAsync(new ListMySurveyResponsesTool(), _harness.Services(session, signedIn: false));

        // Assert
        using var document = JsonDocument.Parse(result);
        var rows = document.RootElement.GetProperty("responses").EnumerateArray().ToList();
        Assert.Equal(["R-open", "R-done"], rows.Select(row => row.GetProperty("number").GetString()));
        Assert.Equal("~/s/r/open", rows[0].GetProperty("continueUrl").GetString());
        Assert.Equal("~/s/r/done/review", rows[1].GetProperty("reviewUrl").GetString());
        Assert.DoesNotContain("lees", result, StringComparison.Ordinal);
        Assert.Equal("You have not responded to any survey yet.", nobody);
        Assert.Equal("This tool works only for a signed-in person.", signedOut);
    }
}
