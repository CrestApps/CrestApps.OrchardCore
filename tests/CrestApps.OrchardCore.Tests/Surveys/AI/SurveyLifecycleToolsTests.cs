using System.Text.Json;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.AI.Tools;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;

namespace CrestApps.OrchardCore.Tests.Surveys.AI;

/// <summary>
/// The survey lifecycle tools follow the survey list's and designer's actions: getSurvey reads a survey without secrets,
/// setSurveyStatus needs Publish and follows the status moves, deleteSurvey refuses a survey another item owns or one with
/// responses, duplicateSurvey needs Manage and the right to create surveys and checks a given name, and discardSurveyDraft
/// restores the published version.
/// </summary>
public sealed class SurveyLifecycleToolsTests : IAsyncLifetime
{
    private SurveyAuthoringToolContext _context;

    public async ValueTask InitializeAsync()
        => _context = await SurveyAuthoringToolContext.CreateAsync();

    public async ValueTask DisposeAsync()
        => await _context.DisposeAsync();

    [Fact]
    public async Task GetSurvey_ReturnsTheSurveyAndItsCollectors_WithoutTokensOrPasswords()
    {
        // Arrange
        var survey = await _context.CreateSurveyAsync();
        await _context.Session.SaveAsync(new SurveyCollector
        {
            ItemId = "collector-1",
            SurveyId = survey.ItemId,
            Name = "Front desk",
            Token = "TOKEN-CANARY-123",
            PasswordHash = "HASH-CANARY-456",
            Status = CollectorStatus.Open,
        }, false, SurveysConstants.CollectionName, TestContext.Current.CancellationToken);
        await _context.Session.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _context.InvokeAsync(new GetSurveyTool(), $$"""{ "survey": "{{survey.Name}}" }""");

        // Assert
        Assert.DoesNotContain("CANARY", result, StringComparison.Ordinal);
        using var document = JsonDocument.Parse(result);
        var root = document.RootElement;
        Assert.Equal("Draft", root.GetProperty("status").GetString());
        Assert.Equal(0, root.GetProperty("responses").GetInt32());
        var collector = Assert.Single(root.GetProperty("collectors").EnumerateArray());
        Assert.Equal("Front desk", collector.GetProperty("name").GetString());
        Assert.True(collector.GetProperty("hasPassword").GetBoolean());
        Assert.Equal(2, root.GetProperty("logic").GetProperty("pages").GetArrayLength());
    }

    [Fact]
    public async Task GetSurvey_OfAnAnonymousSurveyBelowItsMinimum_HidesTheCount()
    {
        // Arrange
        var survey = await _context.CreateSurveyAsync();
        survey.Access.Anonymity = AnonymityMode.Anonymous;
        await _context.Session.SaveAsync(survey, false, SurveysConstants.CollectionName, TestContext.Current.CancellationToken);
        await _context.Session.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _context.InvokeAsync(new GetSurveyTool(), $$"""{ "survey": "{{survey.Name}}" }""");

        // Assert
        using var document = JsonDocument.Parse(result);
        Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("responses").ValueKind);
        Assert.DoesNotContain(survey.AnonymitySecret, result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSurvey_WithoutManage_IsRefused()
    {
        // Arrange
        var survey = await _context.CreateSurveyAsync();
        _context.Allow = (_, operation) => operation == SurveyOperation.ViewResponses;

        // Act
        var result = await _context.InvokeAsync(new GetSurveyTool(), $$"""{ "survey": "{{survey.Name}}" }""");

        // Assert
        Assert.StartsWith("Nothing was read: the user isn't allowed", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SetSurveyStatus_NeedsPublish_AndFollowsTheStatusMoves()
    {
        // Arrange: an open survey.
        var survey = await _context.CreateSurveyAsync();
        survey.Status = SurveyStatus.Open;
        await _context.Session.SaveAsync(survey, false, SurveysConstants.CollectionName, TestContext.Current.CancellationToken);
        await _context.Session.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        _context.Allow = (_, operation) => operation == SurveyOperation.Manage;
        var withoutPublish = await _context.InvokeAsync(new SetSurveyStatusTool(), $$"""{ "survey": "{{survey.Name}}", "status": "Closed" }""");
        _context.Allow = (_, _) => true;
        var archiveOpen = await _context.InvokeAsync(new SetSurveyStatusTool(), $$"""{ "survey": "{{survey.Name}}", "status": "Archived" }""");
        var close = await _context.InvokeAsync(new SetSurveyStatusTool(), $$"""{ "survey": "{{survey.Name}}", "status": "Closed" }""");
        var archive = await _context.InvokeAsync(new SetSurveyStatusTool(), $$"""{ "survey": "{{survey.Name}}", "status": "Archived" }""");
        var unarchive = await _context.InvokeAsync(new SetSurveyStatusTool(), $$"""{ "survey": "{{survey.Name}}", "status": "Unarchive" }""");

        // Assert
        Assert.StartsWith("Nothing was changed: the user isn't allowed", withoutPublish, StringComparison.Ordinal);
        Assert.StartsWith("Nothing was changed:", archiveOpen, StringComparison.Ordinal);
        Assert.Contains("can only move to Closed", archiveOpen, StringComparison.Ordinal);
        Assert.Contains("is closed", close, StringComparison.Ordinal);
        Assert.Contains("is archived", archive, StringComparison.Ordinal);
        Assert.Contains("\"status\":\"Closed\"", unarchive, StringComparison.Ordinal);
        Assert.Equal(SurveyStatus.Closed, (await _context.ReloadAsync(survey.ItemId)).Status);
    }

    [Fact]
    public async Task DeleteSurvey_RefusesAnOwnedSurvey_AndDeletesAFreeOne()
    {
        // Arrange
        var owned = await _context.CreateSurveyAsync("Owned");
        owned.Owner = new RecordRef("CourseQuiz", "course-1");
        await _context.Session.SaveAsync(owned, false, SurveysConstants.CollectionName, TestContext.Current.CancellationToken);
        var free = await _context.CreateSurveyAsync("Free");
        await _context.Session.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var refused = await _context.InvokeAsync(new DeleteSurveyTool(), $$"""{ "survey": "{{owned.Name}}" }""");
        var deleted = await _context.InvokeAsync(new DeleteSurveyTool(), $$"""{ "survey": "{{free.Name}}" }""");

        // Assert
        Assert.StartsWith("Nothing was deleted: 'owned' belongs to another item", refused, StringComparison.Ordinal);
        Assert.Contains("has been deleted", deleted, StringComparison.Ordinal);
        Assert.NotNull(await _context.ReloadAsync(owned.ItemId));
        Assert.Null(await _context.ReloadAsync(free.ItemId));
    }

    [Fact]
    public async Task DuplicateSurvey_NeedsTheRightToCreateSurveys_AndChecksTheName()
    {
        // Arrange
        var survey = await _context.CreateSurveyAsync();
        var other = await _context.CreateSurveyAsync("Taken");

        // Act
        _context.AllowPermission = permission => permission.Name != SurveysPermissions.ManageOwnSurveys.Name;
        var withoutCreate = await _context.InvokeAsync(new DuplicateSurveyTool(), $$"""{ "survey": "{{survey.Name}}" }""");
        _context.AllowPermission = _ => true;
        var badName = await _context.InvokeAsync(new DuplicateSurveyTool(), $$"""{ "survey": "{{survey.Name}}", "name": "Not Valid" }""");
        var takenName = await _context.InvokeAsync(new DuplicateSurveyTool(), $$"""{ "survey": "{{survey.Name}}", "name": "{{other.Name}}" }""");
        var copied = await _context.InvokeAsync(new DuplicateSurveyTool(), $$"""{ "survey": "{{survey.Name}}", "name": "pub-second" }""");

        // Assert
        Assert.Equal("Nothing was copied: the user isn't allowed to create surveys.", withoutCreate);
        Assert.Contains("lowercase letters, digits and dashes", badName, StringComparison.Ordinal);
        Assert.Contains("another survey uses the technical name", takenName, StringComparison.Ordinal);
        using var document = JsonDocument.Parse(copied);
        Assert.Equal("pub-second", document.RootElement.GetProperty("name").GetString());
        var copy = await _context.ReloadAsync(document.RootElement.GetProperty("id").GetString());
        Assert.Equal(SurveyStatus.Draft, copy.Status);
        Assert.Equal(2, copy.Draft.Pages.Count);
    }

    [Fact]
    public async Task DiscardSurveyDraft_RefusesANeverPublishedSurvey_AndRestoresThePublishedVersion()
    {
        // Arrange
        var survey = await _context.CreateSurveyAsync();
        var never = await _context.InvokeAsync(new DiscardSurveyDraftTool(), $$"""{ "survey": "{{survey.Name}}" }""");
        await _context.Authoring.Publisher.PublishAsync(survey.ItemId, "first", "kim", TestContext.Current.CancellationToken);
        await _context.Session.SaveChangesAsync(TestContext.Current.CancellationToken);
        await _context.InvokeAsync(new EditSurveyDraftTool(), $$"""{ "survey": "{{survey.Name}}", "changes": [{ "command": "addPage" }] }""");

        // Act
        var discarded = await _context.InvokeAsync(new DiscardSurveyDraftTool(), $$"""{ "survey": "{{survey.Name}}" }""");

        // Assert
        Assert.StartsWith("Nothing was discarded: 'pub' has never been published", never, StringComparison.Ordinal);
        Assert.Contains("replaced with the published version", discarded, StringComparison.Ordinal);
        var saved = await _context.ReloadAsync(survey.ItemId);
        Assert.Equal(2, saved.Draft.Pages.Count);
        Assert.False(saved.HasUnpublishedChanges);
    }
}
