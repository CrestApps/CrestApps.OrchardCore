using System.Text.Json;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.AI.Tools;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Surveys.AI;

/// <summary>
/// The accommodation tools (grantSurveyAccommodation, listSurveyAccommodations, revokeSurveyAccommodation) need Manage
/// accommodations on the survey, go through the Core accommodation editor the accommodations pages use, take times in the
/// user's time zone, and record a revoke in the audit trail.
/// </summary>
public sealed class SurveyAccommodationToolsTests : IAsyncLifetime
{
    private SurveyDistributionToolHarness _harness;

    public async ValueTask InitializeAsync()
        => _harness = await SurveyDistributionToolHarness.StartAsync();

    public async ValueTask DisposeAsync()
        => await _harness.DisposeAsync();

    [Fact]
    public async Task GrantSurveyAccommodation_GivesAUserExtraTimeForOneContext()
    {
        // Arrange
        var survey = await _harness.PublishAsync();
        _harness.Operations.Add(SurveyOperation.ManageOverrides);

        // Act
        var result = await _harness.InvokeAsync(new GrantSurveyAccommodationTool(),
            ("survey", survey.Name),
            ("userName", "lee"),
            ("extraMinutes", 30),
            ("extraAttempts", 1),
            ("closes", "2026-12-20T23:00"),
            ("contextKind", "Course"),
            ("contextId", "c1"),
            ("reason", "Extended time plan"));

        // Assert
        var saved = Assert.Single(await ListAsync(survey));
        Assert.Contains("\"message\":\"The accommodation was granted.\"", result, StringComparison.Ordinal);
        Assert.Equal("lee-id", saved.UserId);
        Assert.Null(saved.AudienceId);
        Assert.Equal(30, saved.ExtraMinutes);
        Assert.Equal(1, saved.ExtraAttempts);
        Assert.Equal(new DateTime(2026, 12, 21, 4, 0, 0), saved.ClosesUtc);
        Assert.Equal("Course", saved.Context?.Kind);
        Assert.Equal("c1", saved.Context?.Id);
        Assert.Equal(SurveyDistributionToolHarness.UserId, saved.Actor);
    }

    [Fact]
    public async Task GrantSurveyAccommodation_WithoutAReason_GrantsNothing()
    {
        // Arrange
        var survey = await _harness.PublishAsync();
        _harness.Operations.Add(SurveyOperation.ManageOverrides);

        // Act
        var result = await _harness.InvokeAsync(new GrantSurveyAccommodationTool(), ("survey", survey.Name), ("userName", "lee"), ("extraMinutes", 30), ("reason", " "));

        // Assert
        Assert.StartsWith("Nothing was granted", result, StringComparison.Ordinal);
        Assert.Empty(await ListAsync(survey));
    }

    [Fact]
    public async Task GrantSurveyAccommodation_ToAnAudienceThatDoesNotExist_GrantsNothing()
    {
        // Arrange
        var survey = await _harness.PublishAsync();
        _harness.Operations.Add(SurveyOperation.ManageOverrides);

        // Act
        var result = await _harness.InvokeAsync(new GrantSurveyAccommodationTool(), ("survey", survey.Name), ("audience", "nobody"), ("extraAttempts", 1), ("reason", "Pilot"));

        // Assert
        Assert.StartsWith("Nothing was granted", result, StringComparison.Ordinal);
        Assert.Empty(await ListAsync(survey));
    }

    [Fact]
    public async Task GrantSurveyAccommodation_WithoutManageOverrides_Refuses()
    {
        // Arrange: managing the survey isn't enough.
        var survey = await _harness.PublishAsync();
        _harness.Operations.Add(SurveyOperation.Manage);

        // Act
        var result = await _harness.InvokeAsync(new GrantSurveyAccommodationTool(), ("survey", survey.Name), ("userName", "lee"), ("extraMinutes", 30), ("reason", "Plan"));

        // Assert
        Assert.StartsWith("Nothing was granted", result, StringComparison.Ordinal);
        Assert.Empty(await ListAsync(survey));
    }

    [Fact]
    public async Task ListSurveyAccommodations_NamesTheUserAndTheAudience()
    {
        // Arrange
        var survey = await _harness.PublishAsync();
        _harness.Operations.Add(SurveyOperation.ManageOverrides);
        await _harness.InvokeAsync(new GrantSurveyAccommodationTool(), ("survey", survey.Name), ("userName", "lee"), ("extraMinutes", 30), ("reason", "Plan"));
        await _harness.InvokeAsync(new GrantSurveyAccommodationTool(), ("survey", survey.Name), ("audience", "staff"), ("extraAttempts", 2), ("reason", "Pilot"));

        // Act
        var result = await _harness.InvokeAsync(new ListSurveyAccommodationsTool(), ("survey", survey.Name));

        // Assert
        using var document = JsonDocument.Parse(result);
        var rows = document.RootElement.GetProperty("accommodations").EnumerateArray().ToList();

        Assert.Equal(2, document.RootElement.GetProperty("total").GetInt32());
        Assert.Contains(rows, row => row.GetProperty("userName").GetString() == "lee" && row.GetProperty("extraMinutes").GetInt32() == 30);
        Assert.Contains(rows, row => row.GetProperty("audience").GetString() == "staff" && row.GetProperty("extraAttempts").GetInt32() == 2);
        Assert.All(rows, row => Assert.Equal("kim", row.GetProperty("grantedBy").GetString()));
    }

    [Fact]
    public async Task ListSurveyAccommodations_WithoutManageOverrides_Refuses()
    {
        // Arrange
        var survey = await _harness.PublishAsync();

        // Act
        var result = await _harness.InvokeAsync(new ListSurveyAccommodationsTool(), ("survey", survey.Name));

        // Assert
        Assert.StartsWith("Nothing was listed", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RevokeSurveyAccommodation_RemovesItAndRecordsWhoDid()
    {
        // Arrange
        var survey = await _harness.PublishAsync();
        _harness.Operations.Add(SurveyOperation.ManageOverrides);
        await _harness.InvokeAsync(new GrantSurveyAccommodationTool(), ("survey", survey.Name), ("userName", "lee"), ("extraMinutes", 30), ("reason", "Plan"));
        var granted = Assert.Single(await ListAsync(survey));

        // Act
        var result = await _harness.InvokeAsync(new RevokeSurveyAccommodationTool(), ("survey", survey.Name), ("accommodationId", granted.ItemId));

        // Assert
        Assert.Contains("\"message\":\"The accommodation was revoked.\"", result, StringComparison.Ordinal);
        Assert.Empty(await ListAsync(survey));
        var (eventName, entry) = Assert.Single(_harness.AuditEntries);
        Assert.Equal(SurveyAuditEvents.OverrideRevoked, eventName);
        Assert.Equal(SurveyDistributionToolHarness.UserId, entry.ActorId);
        Assert.Equal(survey.ItemId, entry.SurveyId);
    }

    [Fact]
    public async Task RevokeSurveyAccommodation_OfAnotherSurvey_RevokesNothing()
    {
        // Arrange: the accommodation belongs to another survey.
        var survey = await _harness.PublishAsync();
        var other = await _harness.PublishAsync();
        _harness.Operations.Add(SurveyOperation.ManageOverrides);
        await _harness.InvokeAsync(new GrantSurveyAccommodationTool(), ("survey", other.Name), ("userName", "lee"), ("extraMinutes", 30), ("reason", "Plan"));
        var granted = Assert.Single(await ListAsync(other));

        // Act
        var result = await _harness.InvokeAsync(new RevokeSurveyAccommodationTool(), ("survey", survey.Name), ("accommodationId", granted.ItemId));

        // Assert
        Assert.StartsWith("Nothing was revoked", result, StringComparison.Ordinal);
        Assert.Single(await ListAsync(other));
        Assert.Empty(_harness.AuditEntries);
    }

    private Task<IReadOnlyList<SurveyOverride>> ListAsync(Survey survey)
        => _harness.ReadAsync(services => services.GetRequiredService<SurveyOverrideStore>().ListBySurveyAsync(survey.ItemId));
}
