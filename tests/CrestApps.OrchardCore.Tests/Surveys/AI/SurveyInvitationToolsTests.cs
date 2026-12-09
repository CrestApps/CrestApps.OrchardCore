using System.Text.Json;
using CrestApps.Core;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.AI.Tools;
using CrestApps.OrchardCore.Surveys.Core.Invitations;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Users.Core;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Surveys.AI;

/// <summary>
/// The invitation tools (saveSurveyInvitationSettings, inviteToSurvey, sendSurveyInvitations, sendSurveyReminders,
/// listSurveyInvitations) need Manage invitations on the survey, go through the Core invitation list manager the
/// invitations pages use, send only when asked, skip opted-out addresses and never return a personal link or token.
/// </summary>
public sealed class SurveyInvitationToolsTests : IAsyncLifetime
{
    private SurveyDistributionToolHarness _harness;

    public async ValueTask InitializeAsync()
        => _harness = await SurveyDistributionToolHarness.StartAsync();

    public async ValueTask DisposeAsync()
        => await _harness.DisposeAsync();

    [Fact]
    public async Task SaveSurveyInvitationSettings_CreatesAnInvitationList()
    {
        // Arrange
        var survey = await _harness.PublishAsync();
        _harness.Operations.Add(SurveyOperation.ManageInvitations);

        // Act
        var result = await _harness.InvokeAsync(new SaveSurveyInvitationSettingsTool(),
            ("survey", survey.Name),
            ("name", "Customers"),
            ("subject", "Tell us about {{ Model.Survey.Title }}"),
            ("expiresAfterDays", 14),
            ("reminderCount", 2),
            ("reminderEveryDays", 5));

        // Assert
        using var document = JsonDocument.Parse(result);
        var id = document.RootElement.GetProperty("invitationList").GetProperty("id").GetString();
        var list = await FindCollectorAsync(id);
        var settings = SurveyInvitationService.Settings(list);

        Assert.Equal(SurveyCollectorKinds.Invitation, list.Kind);
        Assert.Equal("Customers", list.Name);
        Assert.Equal(SurveyDistributionToolHarness.UserId, list.OwnerId);
        Assert.Equal("Tell us about {{ Model.Survey.Title }}", settings.Subject);
        Assert.Equal(14, settings.ExpiresAfterDays);
        Assert.Equal(2, settings.ReminderCount);
        Assert.Equal(5, settings.ReminderEveryDays);
    }

    [Fact]
    public async Task SaveSurveyInvitationSettings_ChangesOnlyTheValuesGiven()
    {
        // Arrange
        var survey = await _harness.PublishAsync();
        var list = await AddListAsync(survey, collector => collector.Put(new SurveyInvitationSettings { Subject = "Hello", ReminderCount = 3, ReminderEveryDays = 7 }));
        _harness.Operations.Add(SurveyOperation.ManageInvitations);

        // Act
        await _harness.InvokeAsync(new SaveSurveyInvitationSettingsTool(), ("collectorId", list.ItemId), ("reminderCount", 1));

        // Assert
        var settings = SurveyInvitationService.Settings(await FindCollectorAsync(list.ItemId));
        Assert.Equal("Hello", settings.Subject);
        Assert.Equal(1, settings.ReminderCount);
        Assert.Equal(7, settings.ReminderEveryDays);
    }

    [Fact]
    public async Task SaveSurveyInvitationSettings_WithoutManageInvitations_Refuses()
    {
        // Arrange: managing the survey isn't enough.
        var survey = await _harness.PublishAsync();
        _harness.Operations.Add(SurveyOperation.Manage);

        // Act
        var result = await _harness.InvokeAsync(new SaveSurveyInvitationSettingsTool(), ("survey", survey.Name), ("name", "Customers"));

        // Assert
        Assert.StartsWith("Nothing was saved", result, StringComparison.Ordinal);
        Assert.DoesNotContain(await ListCollectorsAsync(survey), collector => collector.Kind == SurveyCollectorKinds.Invitation);
    }

    [Fact]
    public async Task InviteToSurvey_WhenNotSignedIn_Refuses()
    {
        // Arrange
        var survey = await _harness.PublishAsync();
        var list = await AddListAsync(survey);
        _harness.Operations.Add(SurveyOperation.ManageInvitations);

        // Act
        var result = await _harness.InvokeAsAsync(new InviteToSurveyTool(), SurveyDistributionToolHarness.Anonymous(), ("collectorId", list.ItemId), ("emails", new[] { "a@example.com" }));

        // Assert
        Assert.Equal("This tool works only for a signed-in person.", result);
        Assert.Empty(await ListInvitationsAsync(list));
    }

    [Fact]
    public async Task InviteToSurvey_AddsUsersAndAddresses_AndSendsNothingUnlessAsked()
    {
        // Arrange
        var survey = await _harness.PublishAsync();
        var list = await AddListAsync(survey);
        _harness.Operations.Add(SurveyOperation.ManageInvitations);

        // Act
        var result = await _harness.InvokeAsync(new InviteToSurveyTool(), ("survey", survey.Name), ("userNames", new[] { "lee" }), ("emails", new[] { "Ana Diaz, ana@example.com" }));

        // Assert
        using var document = JsonDocument.Parse(result);
        var invitations = await ListInvitationsAsync(list);

        Assert.Equal(2, document.RootElement.GetProperty("invited").GetInt32());
        Assert.Equal(0, document.RootElement.GetProperty("sentNow").GetInt32());
        Assert.Empty(_harness.Sender.Sent);
        Assert.All(invitations, invitation => Assert.Equal(SurveyInvitationStatus.Pending, invitation.Status));
        Assert.Contains(invitations, invitation => invitation.UserId == "lee-id");
        Assert.Contains(invitations, invitation => invitation.Email == "ana@example.com" && invitation.DisplayName == "Ana Diaz");
        Assert.DoesNotContain("/s/", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InviteToSurvey_SendNow_SkipsAddressesThatOptedOut()
    {
        // Arrange
        var survey = await _harness.PublishAsync();
        var list = await AddListAsync(survey);
        _harness.Operations.Add(SurveyOperation.ManageInvitations);

        // Act
        var result = await _harness.InvokeAsync(new InviteToSurveyTool(), ("collectorId", list.ItemId), ("emails", new[] { "bo@example.com", "optout@example.com" }), ("sendNow", true));

        // Assert
        using var document = JsonDocument.Parse(result);
        var invitations = await ListInvitationsAsync(list);

        Assert.Equal(1, document.RootElement.GetProperty("sentNow").GetInt32());
        Assert.Equal(1, document.RootElement.GetProperty("optedOut").GetInt32());
        Assert.Equal(["bo@example.com"], _harness.Sender.Sent.Select(sent => sent.Email));
        Assert.Equal(SurveyInvitationStatus.OptedOut, invitations.Single(invitation => invitation.Email == "optout@example.com").Status);
        Assert.Equal(SurveyInvitationStatus.Sent, invitations.Single(invitation => invitation.Email == "bo@example.com").Status);
        Assert.DoesNotContain("/s/", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InviteToSurvey_WithAnUnknownUserName_InvitesNobody()
    {
        // Arrange
        var survey = await _harness.PublishAsync();
        var list = await AddListAsync(survey);
        _harness.Operations.Add(SurveyOperation.ManageInvitations);

        // Act
        var result = await _harness.InvokeAsync(new InviteToSurveyTool(), ("collectorId", list.ItemId), ("userNames", new[] { "nobody" }), ("emails", new[] { "bo@example.com" }));

        // Assert
        Assert.StartsWith("Nobody was invited", result, StringComparison.Ordinal);
        Assert.Contains("nobody", result, StringComparison.Ordinal);
        Assert.Empty(await ListInvitationsAsync(list));
    }

    [Fact]
    public async Task InviteToSurvey_AnAudienceTheSurveyIsNotFor_NeedsManageUserAudiences()
    {
        // Arrange: the survey is open to everyone, so "staff" isn't one of its own audiences.
        var survey = await _harness.PublishAsync();
        var list = await AddListAsync(survey);
        _harness.Operations.Add(SurveyOperation.ManageInvitations);

        // Act
        var refused = await _harness.InvokeAsync(new InviteToSurveyTool(), ("collectorId", list.ItemId), ("audience", "staff"));
        _harness.Permissions.Add(UserPermissions.ManageUserAudiences.Name);
        var invited = await _harness.InvokeAsync(new InviteToSurveyTool(), ("collectorId", list.ItemId), ("audience", "staff"));

        // Assert
        Assert.StartsWith("Nobody was invited", refused, StringComparison.Ordinal);
        Assert.Contains("\"invited\":2", invited, StringComparison.Ordinal);
        Assert.Equal(["ana-id", "lee-id"], (await ListInvitationsAsync(list)).Select(invitation => invitation.UserId).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task SendSurveyInvitations_SendsTheInvitationsNotSentYet()
    {
        // Arrange: two people added without sending.
        var survey = await _harness.PublishAsync();
        var list = await AddListAsync(survey);
        _harness.Operations.Add(SurveyOperation.ManageInvitations);
        await _harness.InvokeAsync(new InviteToSurveyTool(), ("collectorId", list.ItemId), ("emails", new[] { "bo@example.com", "cy@example.com" }));

        // Act
        var result = await _harness.InvokeAsync(new SendSurveyInvitationsTool(), ("collectorId", list.ItemId));

        // Assert
        using var document = JsonDocument.Parse(result);
        Assert.Equal(2, document.RootElement.GetProperty("sent").GetInt32());
        Assert.Equal(2, _harness.Sender.Sent.Count(sent => !sent.IsReminder));
        Assert.All(await ListInvitationsAsync(list), invitation => Assert.Equal(SurveyInvitationStatus.Sent, invitation.Status));
    }

    [Fact]
    public async Task SendSurveyInvitations_OfAWebLink_Refuses()
    {
        // Arrange
        var survey = await _harness.PublishAsync();
        var link = await _harness.AddCollectorAsync(survey, SurveyCollectorKinds.WebLink);
        _harness.Operations.Add(SurveyOperation.ManageInvitations);

        // Act
        var result = await _harness.InvokeAsync(new SendSurveyInvitationsTool(), ("collectorId", link.ItemId));

        // Assert
        Assert.StartsWith("Nothing was sent", result, StringComparison.Ordinal);
        Assert.Empty(_harness.Sender.Sent);
    }

    [Fact]
    public async Task SendSurveyReminders_RemindsThoseWhoHaveNotCompleted()
    {
        // Arrange: one person invited and e-mailed.
        var survey = await _harness.PublishAsync();
        var list = await AddListAsync(survey);
        _harness.Operations.Add(SurveyOperation.ManageInvitations);
        await _harness.InvokeAsync(new InviteToSurveyTool(), ("collectorId", list.ItemId), ("emails", new[] { "bo@example.com" }), ("sendNow", true));

        // Act
        var result = await _harness.InvokeAsync(new SendSurveyRemindersTool(), ("collectorId", list.ItemId));

        // Assert
        using var document = JsonDocument.Parse(result);
        Assert.Equal(1, document.RootElement.GetProperty("sent").GetInt32());
        Assert.Single(_harness.Sender.Sent, sent => sent.IsReminder && sent.Email == "bo@example.com");
    }

    [Fact]
    public async Task ListSurveyInvitations_ShowsWhereEachStands_WithoutLinksOrTokens()
    {
        // Arrange
        var survey = await _harness.PublishAsync();
        var list = await AddListAsync(survey);
        _harness.Operations.Add(SurveyOperation.ManageInvitations);
        await _harness.InvokeAsync(new InviteToSurveyTool(), ("collectorId", list.ItemId), ("emails", new[] { "bo@example.com", "optout@example.com" }), ("sendNow", true));
        await _harness.InvokeAsync(new InviteToSurveyTool(), ("collectorId", list.ItemId), ("userNames", new[] { "lee" }));

        // Act
        var result = await _harness.InvokeAsync(new ListSurveyInvitationsTool(), ("collectorId", list.ItemId));
        var optedOut = await _harness.InvokeAsync(new ListSurveyInvitationsTool(), ("collectorId", list.ItemId), ("status", new[] { "optedOut" }));

        // Assert
        using var document = JsonDocument.Parse(result);
        var rows = document.RootElement.GetProperty("invitations").EnumerateArray().ToList();
        var invitations = await ListInvitationsAsync(list);

        Assert.Equal(3, document.RootElement.GetProperty("total").GetInt32());
        Assert.Equal("sent", rows.Single(row => row.GetProperty("email").GetString() == "bo@example.com").GetProperty("status").GetString());
        Assert.Equal("notSent", rows.Single(row => row.GetProperty("name").GetString() == "lee").GetProperty("status").GetString());
        Assert.StartsWith("2026-", rows.Single(row => row.GetProperty("email").GetString() == "bo@example.com").GetProperty("sent").GetString(), StringComparison.Ordinal);
        Assert.All(invitations.Where(invitation => invitation.TokenHash is not null), invitation => Assert.DoesNotContain(invitation.TokenHash, result, StringComparison.Ordinal));
        Assert.DoesNotContain("/s/", result, StringComparison.Ordinal);
        Assert.DoesNotContain("responseId", result, StringComparison.OrdinalIgnoreCase);
        using var optedOutDocument = JsonDocument.Parse(optedOut);
        Assert.Single(optedOutDocument.RootElement.GetProperty("invitations").EnumerateArray());
    }

    [Fact]
    public async Task ListSurveyInvitations_WithoutManageInvitations_Refuses()
    {
        // Arrange
        var survey = await _harness.PublishAsync();
        var list = await AddListAsync(survey);
        _harness.Operations.Add(SurveyOperation.Manage);

        // Act
        var result = await _harness.InvokeAsync(new ListSurveyInvitationsTool(), ("collectorId", list.ItemId));

        // Assert
        Assert.StartsWith("Nothing was listed", result, StringComparison.Ordinal);
    }

    private Task<SurveyCollector> AddListAsync(Survey survey, Action<SurveyCollector> configure = null)
        => _harness.AddCollectorAsync(survey, SurveyCollectorKinds.Invitation, configure);

    private Task<SurveyCollector> FindCollectorAsync(string collectorId)
        => _harness.ReadAsync(services => services.GetRequiredService<SurveyCollectorStore>().FindByIdAsync(collectorId).AsTask());

    private Task<IReadOnlyList<SurveyCollector>> ListCollectorsAsync(Survey survey)
        => _harness.ReadAsync(services => services.GetRequiredService<SurveyCollectorStore>().ListBySurveyAsync(survey.ItemId));

    private Task<IReadOnlyList<SurveyInvitation>> ListInvitationsAsync(SurveyCollector list)
        => _harness.ReadAsync(services => services.GetRequiredService<SurveyInvitationStore>().ListByCollectorAsync(list.ItemId, null, 100));
}
