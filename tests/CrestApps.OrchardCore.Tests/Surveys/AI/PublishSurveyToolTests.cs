using System.Text.Json;
using CrestApps.OrchardCore.Surveys.AI.Tools;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;

namespace CrestApps.OrchardCore.Tests.Surveys.AI;

/// <summary>
/// previewSurveyPublish shows the problems and changes and issues a token bound to the caller and the draft as previewed;
/// publishSurvey takes it once, refuses a draft changed since, and needs confirmDestructive exactly when the Publish page
/// does: destructive changes to a survey that has a published version.
/// </summary>
public sealed class PublishSurveyToolTests : IAsyncLifetime
{
    private SurveyAuthoringToolContext _context;

    public async ValueTask InitializeAsync()
        => _context = await SurveyAuthoringToolContext.CreateAsync();

    public async ValueTask DisposeAsync()
        => await _context.DisposeAsync();

    [Fact]
    public async Task Preview_WithoutPublish_IsRefusedAndIssuesNoToken()
    {
        // Arrange
        var survey = await _context.CreateSurveyAsync();
        _context.Allow = (_, operation) => operation == SurveyOperation.Manage;

        // Act
        var result = await _context.InvokeAsync(new PreviewSurveyPublishTool(), $$"""{ "survey": "{{survey.Name}}" }""");

        // Assert
        Assert.StartsWith("Nothing was previewed: the user isn't allowed", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PreviewThenPublish_PublishesVersionOne_AndTheTokenWorksOnce()
    {
        // Arrange
        var survey = await _context.CreateSurveyAsync();
        var token = await PreviewTokenAsync(survey, expectConfirm: false);

        // Act
        var published = await _context.InvokeAsync(new PublishSurveyTool(), $$"""{ "survey": "{{survey.Name}}", "previewToken": "{{token}}", "notes": "First" }""");
        var again = await _context.InvokeAsync(new PublishSurveyTool(), $$"""{ "survey": "{{survey.Name}}", "previewToken": "{{token}}" }""");

        // Assert
        Assert.Contains("Version 1 of", published, StringComparison.Ordinal);
        var saved = await _context.ReloadAsync(survey.ItemId);
        Assert.Equal(1, saved.PublishedVersionNumber);
        Assert.Equal(SurveyStatus.Open, saved.Status);
        Assert.StartsWith("Nothing was published: the previewToken is not one previewSurveyPublish issued", again, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Publish_WithoutAToken_IsRefused()
    {
        // Arrange
        var survey = await _context.CreateSurveyAsync();

        // Act
        var result = await _context.InvokeAsync(new PublishSurveyTool(), $$"""{ "survey": "{{survey.Name}}" }""");

        // Assert
        Assert.StartsWith("Nothing was published: call previewSurveyPublish first", result, StringComparison.Ordinal);
        Assert.Equal(0, (await _context.ReloadAsync(survey.ItemId)).PublishedVersionNumber);
    }

    [Fact]
    public async Task Publish_AfterTheDraftChangedSinceThePreview_IsRefused()
    {
        // Arrange
        var survey = await _context.CreateSurveyAsync();
        var token = await PreviewTokenAsync(survey, expectConfirm: false);
        _context.Harness.Now = _context.Harness.Now.AddMinutes(1);
        await _context.Authoring.Manager.SaveDraftAsync(survey, SurveyDefinitionCloner.Clone(survey.Draft), cancellationToken: TestContext.Current.CancellationToken);
        await _context.Session.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _context.InvokeAsync(new PublishSurveyTool(), $$"""{ "survey": "{{survey.Name}}", "previewToken": "{{token}}" }""");

        // Assert
        Assert.StartsWith("Nothing was published: the draft or the published version changed since the preview", result, StringComparison.Ordinal);
        Assert.Equal(0, (await _context.ReloadAsync(survey.ItemId)).PublishedVersionNumber);
    }

    [Fact]
    public async Task Publish_DestructiveChangesToAPublishedSurvey_NeedConfirmDestructive_WithoutUsingTheToken()
    {
        // Arrange: version 1 is published, then a question is removed from the draft.
        var survey = await _context.CreateSurveyAsync();
        await _context.InvokeAsync(new PublishSurveyTool(), $$"""{ "survey": "{{survey.Name}}", "previewToken": "{{await PreviewTokenAsync(survey, expectConfirm: false)}}" }""");
        await _context.InvokeAsync(new EditSurveyDraftTool(), $$"""{ "survey": "{{survey.Name}}", "changes": [{ "command": "delete", "question": "comment" }] }""");
        var token = await PreviewTokenAsync(survey, expectConfirm: true);

        // Act
        var unconfirmed = await _context.InvokeAsync(new PublishSurveyTool(), $$"""{ "survey": "{{survey.Name}}", "previewToken": "{{token}}" }""");
        var confirmed = await _context.InvokeAsync(new PublishSurveyTool(), $$"""{ "survey": "{{survey.Name}}", "previewToken": "{{token}}", "confirmDestructive": true }""");

        // Assert
        Assert.StartsWith("Nothing was published: some changes affect answers already given", unconfirmed, StringComparison.Ordinal);
        Assert.Contains("Version 2 of", confirmed, StringComparison.Ordinal);
        Assert.Equal(2, (await _context.ReloadAsync(survey.ItemId)).PublishedVersionNumber);
    }

    private async Task<string> PreviewTokenAsync(Survey survey, bool expectConfirm)
    {
        var preview = await _context.InvokeAsync(new PreviewSurveyPublishTool(), $$"""{ "survey": "{{survey.Name}}" }""");
        using var document = JsonDocument.Parse(preview);

        Assert.True(document.RootElement.GetProperty("canPublish").GetBoolean(), preview);
        Assert.Equal(expectConfirm, document.RootElement.GetProperty("confirmDestructive").GetBoolean());

        return document.RootElement.GetProperty("previewToken").GetString();
    }
}
