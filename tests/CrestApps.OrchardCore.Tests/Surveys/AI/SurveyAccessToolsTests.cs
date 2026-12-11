using System.Text.Json;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.AI.Tools;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;

namespace CrestApps.OrchardCore.Tests.Surveys.AI;

/// <summary>
/// saveSurveyAccess replays the access and settings page through its display drivers: it shows the fields, saves only
/// when every editor accepts the values (local times converted, audit recorded), puts the survey back when one refuses,
/// and never shows or takes a secret. resetSurveyAnonymitySecret resets only an unreadable secret and never shows it.
/// </summary>
public sealed class SurveyAccessToolsTests : IAsyncLifetime
{
    private SurveyAuthoringToolContext _context;

    public async ValueTask InitializeAsync()
        => _context = await SurveyAuthoringToolContext.CreateAsync();

    public async ValueTask DisposeAsync()
        => await _context.DisposeAsync();

    [Fact]
    public async Task SaveSurveyAccess_WithoutFields_ShowsThePageFieldsWithoutTheSecret()
    {
        // Arrange
        var survey = await _context.CreateSurveyAsync();

        // Act
        var result = await _context.InvokeAsync(new SaveSurveyAccessTool(), $$"""{ "survey": "{{survey.Name}}" }""");

        // Assert
        using var document = JsonDocument.Parse(result);
        var fields = document.RootElement.GetProperty("values").GetProperty("fields");
        Assert.Equal("Pub", fields.GetProperty("Title").GetString());
        Assert.True(fields.TryGetProperty("Anonymity", out _));
        Assert.True(fields.TryGetProperty("LimitPerDay", out _));
        Assert.DoesNotContain("AnonymitySecret", result, StringComparison.Ordinal);
        Assert.DoesNotContain(survey.AnonymitySecret, result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SaveSurveyAccess_SavesTheLimitsAndTheLocalOpeningTime_AndRecordsTheChange()
    {
        // Arrange
        var survey = await _context.CreateSurveyAsync();

        // Act: 17:00 in New York on 31 December is 22:00 UTC.
        var result = await _context.InvokeAsync(new SaveSurveyAccessTool(), $$"""
            { "survey": "{{survey.Name}}", "fields": { "LimitPerDay": 3, "Statement": "I agree.", "Opens": "2026-12-31T17:00:00" } }
            """);

        // Assert
        Assert.Contains("have been saved", result, StringComparison.Ordinal);
        var saved = await _context.ReloadAsync(survey.ItemId);
        Assert.Equal(3, saved.Access.Limits.PerDay);
        Assert.Equal("I agree.", saved.Access.Statement);
        Assert.Equal(new DateTime(2026, 12, 31, 22, 0, 0, DateTimeKind.Utc), saved.Access.OpensUtc);
        Assert.Equal("Pub", saved.Title);
        var (eventName, entry) = Assert.Single(_context.Audit);
        Assert.Equal(SurveyAuditEvents.AccessChanged, eventName);
        Assert.Equal("kim", entry.ActorId);
    }

    [Fact]
    public async Task SaveSurveyAccess_ARefusedValue_SavesNothingAndPutsTheSurveyBack()
    {
        // Arrange
        var survey = await _context.CreateSurveyAsync();

        // Act: the survey closes before it opens.
        var result = await _context.InvokeAsync(new SaveSurveyAccessTool(), $$"""
            { "survey": "{{survey.Name}}", "fields": { "Opens": "2026-12-31T17:00:00", "Closes": "2026-12-30T17:00:00", "Statement": "Changed" } }
            """);

        // Assert
        Assert.StartsWith("Nothing was saved: Closes: The survey must close after it opens.", result, StringComparison.Ordinal);
        Assert.Null(survey.Access.OpensUtc);
        Assert.Null(survey.Access.Statement);
        Assert.Null((await _context.ReloadAsync(survey.ItemId)).Access.OpensUtc);
        Assert.Empty(_context.Audit);
    }

    [Fact]
    public async Task SaveSurveyAccess_ASecretOrReadOnlyField_IsRefused()
    {
        // Arrange
        var survey = await _context.CreateSurveyAsync();

        // Act
        var secret = await _context.InvokeAsync(new SaveSurveyAccessTool(), $$"""{ "survey": "{{survey.Name}}", "fields": { "AnonymitySecret": "x" } }""");
        var readOnly = await _context.InvokeAsync(new SaveSurveyAccessTool(), $$"""{ "survey": "{{survey.Name}}", "fields": { "AnonymityLocked": false } }""");

        // Assert
        Assert.Contains("'AnonymitySecret' is a secret", secret, StringComparison.Ordinal);
        Assert.Contains("'AnonymityLocked' is read-only", readOnly, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SaveSurveyAccess_WithoutManage_IsRefused()
    {
        // Arrange
        var survey = await _context.CreateSurveyAsync();
        _context.Allow = (_, operation) => operation != SurveyOperation.Manage;

        // Act
        var result = await _context.InvokeAsync(new SaveSurveyAccessTool(), $$"""{ "survey": "{{survey.Name}}", "fields": { "LimitPerDay": 3 } }""");

        // Assert
        Assert.StartsWith("Nothing was saved: the user isn't allowed", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ResetSurveyAnonymitySecret_KeepsAReadableSecret()
    {
        // Arrange: a secret stored before secrets were protected can be read.
        var survey = await _context.CreateSurveyAsync();
        survey.AnonymitySecret = "plain-readable-secret";
        await _context.Session.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _context.InvokeAsync(new ResetSurveyAnonymitySecretTool(), $$"""{ "survey": "{{survey.Name}}" }""");

        // Assert
        Assert.Equal("Nothing was reset: the anonymity secret of 'pub' can be read, so it was kept.", result);
        Assert.Equal("plain-readable-secret", (await _context.ReloadAsync(survey.ItemId)).AnonymitySecret);
        Assert.Empty(_context.Audit);
    }

    [Fact]
    public async Task ResetSurveyAnonymitySecret_ResetsAnUnreadableSecret_WithoutShowingIt()
    {
        // Arrange: a protected secret this server's keys can't read.
        var survey = await _context.CreateSurveyAsync();
        var unreadable = SurveyAnonymitySecretProtection.Prefix + "not-readable-here";
        survey.AnonymitySecret = unreadable;
        await _context.Session.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _context.InvokeAsync(new ResetSurveyAnonymitySecretTool(), $$"""{ "survey": "{{survey.Name}}" }""");

        // Assert
        Assert.Contains("was reset", result, StringComparison.Ordinal);
        var saved = await _context.ReloadAsync(survey.ItemId);
        Assert.NotEqual(unreadable, saved.AnonymitySecret);
        Assert.DoesNotContain(saved.AnonymitySecret, result, StringComparison.Ordinal);
        Assert.Equal(SurveyAuditEvents.AccessChanged, Assert.Single(_context.Audit).Event);
    }
}
