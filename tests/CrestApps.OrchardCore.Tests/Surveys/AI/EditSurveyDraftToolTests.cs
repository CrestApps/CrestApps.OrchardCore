using System.Text.Json;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.AI.Tools;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Tests.Surveys.TestSupport;

namespace CrestApps.OrchardCore.Tests.Surveys.AI;

/// <summary>
/// editSurveyDraft replays the designer: outline commands, the question editor's display drivers (text, code, logic,
/// choices, scoring and answer key), the page editor and the survey-wide settings, on a copy of the draft saved once
/// when every change passed, with the designer's checks.
/// </summary>
public sealed class EditSurveyDraftToolTests : IAsyncLifetime
{
    private SurveyAuthoringToolContext _context;

    public async ValueTask InitializeAsync()
        => _context = await SurveyAuthoringToolContext.CreateAsync();

    public async ValueTask DisposeAsync()
        => await _context.DisposeAsync();

    [Fact]
    public async Task EditSurveyDraft_NotSignedIn_IsRefused()
    {
        // Arrange
        var survey = await _context.CreateSurveyAsync();
        _context.SignedIn = false;

        // Act
        var result = await _context.InvokeAsync(new EditSurveyDraftTool(), $$"""{ "survey": "{{survey.Name}}", "show": "outline" }""");

        // Assert
        Assert.Equal("This tool works only for a signed-in person.", result);
    }

    [Fact]
    public async Task EditSurveyDraft_WithoutManage_IsRefusedAndSavesNothing()
    {
        // Arrange
        var survey = await _context.CreateSurveyAsync();
        var stamp = survey.DraftModifiedUtc;
        _context.Allow = (_, operation) => operation != SurveyOperation.Manage;

        // Act
        var result = await _context.InvokeAsync(new EditSurveyDraftTool(), $$"""{ "survey": "{{survey.Name}}", "changes": [{ "command": "addPage" }] }""");

        // Assert
        Assert.StartsWith("Nothing was saved: the user isn't allowed", result, StringComparison.Ordinal);
        Assert.Equal(stamp, (await _context.ReloadAsync(survey.ItemId)).DraftModifiedUtc);
    }

    [Fact]
    public async Task EditSurveyDraft_ShowQuestion_ReturnsTheEditorFieldsAndRuleSources_WithoutSaving()
    {
        // Arrange
        var survey = await _context.CreateSurveyAsync();
        var stamp = survey.DraftModifiedUtc;

        // Act
        var result = await _context.InvokeAsync(new EditSurveyDraftTool(), $$"""{ "survey": "{{survey.Name}}", "show": "comment" }""");

        // Assert: the common driver's fields without the prefix, its [BindNever] rule sources read-only.
        using var document = JsonDocument.Parse(result);
        var values = document.RootElement.GetProperty("values");
        Assert.Equal("Comment", values.GetProperty("fields").GetProperty("Title").GetString());
        Assert.Equal("comment", values.GetProperty("fields").GetProperty("Name").GetString());
        Assert.False(values.GetProperty("fields").TryGetProperty("Sources", out _));
        Assert.Equal(JsonValueKind.Array, values.GetProperty("readOnly").GetProperty("Sources").ValueKind);
        Assert.Equal(stamp, (await _context.ReloadAsync(survey.ItemId)).DraftModifiedUtc);
    }

    [Fact]
    public async Task EditSurveyDraft_AddAndEditInOneCall_SavesTheDraftOnce()
    {
        // Arrange
        var survey = await _context.CreateSurveyAsync();
        var color = SurveyDefinitions.Questions(survey.Draft).Single(item => item.Question.Name == "color").Question;

        // Act: a question added to page_2 and edited through '#1', and a rule given as JSON on another question.
        var result = await _context.InvokeAsync(new EditSurveyDraftTool(), $$"""
            {
              "survey": "{{survey.Name}}",
              "changes": [
                { "command": "addQuestion", "page": "page_2", "controlType": "{{AuthoringSurveyHarness.TextControl}}" },
                { "command": "editQuestion", "question": "#1", "fields": { "Title": "  Your name  ", "Name": "full_name", "Required": true } },
                { "command": "editQuestion", "question": "why", "fields": { "VisibilityMode": "ShowWhen", "VisibilityRule": { "match": "All", "conditions": [{ "source": "{{color.Id}}", "operator": "Is", "values": ["{{color.Choices[0].Id}}"] }] } } }
              ]
            }
            """);

        // Assert
        Assert.Contains("has been saved", result, StringComparison.Ordinal);
        var saved = await _context.ReloadAsync(survey.ItemId);
        var added = SurveyDefinitions.Questions(saved.Draft).Single(item => item.Question.Name == "full_name");
        Assert.Equal(1, added.PageIndex);
        Assert.Equal("Your name", added.Question.Title);
        Assert.True(added.Question.Required);
        var why = SurveyDefinitions.Questions(saved.Draft).Single(item => item.Question.Name == "why").Question;
        Assert.Equal(VisibilityMode.ShowWhen, why.Visibility.Mode);
        Assert.Equal(color.Id, Assert.Single(why.Visibility.Rule.Conditions).Source);
        Assert.True(saved.HasUnpublishedChanges);
    }

    [Fact]
    public async Task EditSurveyDraft_ScoringTurnedOnThenAnswerKey_InOneCall_SetsTheKey()
    {
        // Arrange: scoring is off, so the scoring editor of a question shows only once the settings step turned it on.
        var survey = await _context.CreateSurveyAsync();
        var color = SurveyDefinitions.Questions(survey.Draft).Single(item => item.Question.Name == "color").Question;
        var red = color.Choices[0].Id;
        var blue = color.Choices[1].Id;

        // Act
        var result = await _context.InvokeAsync(new EditSurveyDraftTool(), $$"""
            {
              "survey": "{{survey.Name}}",
              "changes": [
                { "command": "editSettings", "fields": { "Scoring": { "Enabled": true } } },
                { "command": "editQuestion", "question": "color", "fields": { "Points": 2, "KeyChoices": [{ "Id": "{{red}}", "Correct": true }, { "Id": "{{blue}}", "Correct": false }] } }
              ]
            }
            """);

        // Assert
        Assert.Contains("has been saved", result, StringComparison.Ordinal);
        var saved = await _context.ReloadAsync(survey.ItemId);
        Assert.True(saved.Draft.Scoring.Enabled);
        var key = SurveyDefinitions.Questions(saved.Draft).Single(item => item.Question.Name == "color").Question.Scoring;
        Assert.Equal([red], key.CorrectChoiceIds);
        Assert.Equal(2, key.Points);
    }

    [Fact]
    public async Task EditSurveyDraft_AFailingChange_SavesNoneAndNamesTheStepAndField()
    {
        // Arrange
        var survey = await _context.CreateSurveyAsync();
        var stamp = survey.DraftModifiedUtc;

        // Act: the first change is fine, the second gives a code that is not one.
        var result = await _context.InvokeAsync(new EditSurveyDraftTool(), $$"""
            {
              "survey": "{{survey.Name}}",
              "changes": [
                { "command": "editQuestion", "question": "comment", "fields": { "Title": "Changed" } },
                { "command": "editQuestion", "question": "why", "fields": { "Name": "1 bad" } }
              ]
            }
            """);

        // Assert
        Assert.StartsWith("Nothing was saved: change 2 (editQuestion) was refused: Name:", result, StringComparison.Ordinal);
        var saved = await _context.ReloadAsync(survey.ItemId);
        Assert.Equal(stamp, saved.DraftModifiedUtc);
        Assert.Equal("Comment", SurveyDefinitions.Questions(saved.Draft).Single(item => item.Question.Name == "comment").Question.Title);
    }

    [Fact]
    public async Task EditSurveyDraft_ACodeAnotherQuestionUses_IsRefused()
    {
        // Arrange
        var survey = await _context.CreateSurveyAsync();

        // Act
        var result = await _context.InvokeAsync(new EditSurveyDraftTool(), $$"""{ "survey": "{{survey.Name}}", "changes": [{ "command": "editQuestion", "question": "comment", "fields": { "Name": "color" } }] }""");

        // Assert
        Assert.Contains("Another question or variable uses the code color.", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditSurveyDraft_AFieldTheEditorHasNot_IsRefusedWithTheFields()
    {
        // Arrange
        var survey = await _context.CreateSurveyAsync();

        // Act: a read-only field and an unknown one.
        var sources = await _context.InvokeAsync(new EditSurveyDraftTool(), $$"""{ "survey": "{{survey.Name}}", "changes": [{ "command": "editQuestion", "question": "comment", "fields": { "Sources": "[]" } }] }""");
        var unknown = await _context.InvokeAsync(new EditSurveyDraftTool(), $$"""{ "survey": "{{survey.Name}}", "changes": [{ "command": "editQuestion", "question": "comment", "fields": { "Colour": "red" } }] }""");

        // Assert
        Assert.Contains("'Sources' is read-only", sources, StringComparison.Ordinal);
        Assert.Contains("'Colour' is not a field of this editor. The fields are:", unknown, StringComparison.Ordinal);
        Assert.Contains("Title", unknown, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditSurveyDraft_EditPage_SetsTheBranchAndCode_AndRefusesATakenCode()
    {
        // Arrange
        var survey = await _context.CreateSurveyAsync();
        var page2 = survey.Draft.Pages[1].Id;
        var ending = survey.Draft.Endings[0].Id;

        // Act
        var taken = await _context.InvokeAsync(new EditSurveyDraftTool(), $$"""{ "survey": "{{survey.Name}}", "changes": [{ "command": "editPage", "page": "page_1", "fields": { "Name": "page_2" } }] }""");
        var result = await _context.InvokeAsync(new EditSurveyDraftTool(), $$"""
            {
              "survey": "{{survey.Name}}",
              "changes": [
                { "command": "editPage", "page": "page_1", "fields": { "Title": "Start", "TimeLimitSeconds": 90, "Branches": [{ "Rule": { "match": "All", "conditions": [{ "source": "{{survey.Draft.Pages[0].Questions[1].Id}}", "operator": "IsEmpty" }] }, "TargetId": "ending:{{ending}}" }] } }
              ]
            }
            """);

        // Assert
        Assert.Contains("Name: Another page uses this code.", taken, StringComparison.Ordinal);
        Assert.Contains("has been saved", result, StringComparison.Ordinal);
        var saved = await _context.ReloadAsync(survey.ItemId);
        var page = saved.Draft.Pages[0];
        Assert.Equal("Start", page.Title);
        Assert.Equal("page_1", page.Name);
        Assert.Equal(90, page.TimeLimitSeconds);
        var branch = Assert.Single(page.Branches);
        Assert.Equal(BranchTargetKind.Ending, branch.TargetKind);
        Assert.Equal(ending, branch.TargetId);
        Assert.NotNull(branch.Rule);
        Assert.Equal(page2, saved.Draft.Pages[1].Id);
    }

    [Fact]
    public async Task EditSurveyDraft_AStaleDraftVersion_IsRefused()
    {
        // Arrange: the draft changed after the version the model read.
        var survey = await _context.CreateSurveyAsync();
        var read = SurveyDraftStamp.From(survey.DraftModifiedUtc);
        _context.Harness.Now = _context.Harness.Now.AddMinutes(5);
        await _context.Authoring.Manager.SaveDraftAsync(survey, SurveyDefinitionCloner.Clone(survey.Draft), cancellationToken: TestContext.Current.CancellationToken);
        await _context.Session.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _context.InvokeAsync(new EditSurveyDraftTool(), $$"""{ "survey": "{{survey.Name}}", "draftVersion": {{read}}, "changes": [{ "command": "addPage" }] }""");

        // Assert
        Assert.StartsWith("Nothing was saved: someone else changed the draft", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditSurveyDraft_UnknownQuestionType_ListsTheTypes()
    {
        // Arrange
        var survey = await _context.CreateSurveyAsync();

        // Act
        var result = await _context.InvokeAsync(new EditSurveyDraftTool(), $$"""{ "survey": "{{survey.Name}}", "changes": [{ "command": "addQuestion", "controlType": "Nope" }] }""");

        // Assert
        Assert.StartsWith("Nothing was saved: change 1 (addQuestion) was refused:", result, StringComparison.Ordinal);
        Assert.Contains(AuthoringSurveyHarness.ChoiceControl, result, StringComparison.Ordinal);
    }
}
