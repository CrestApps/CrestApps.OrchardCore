using System.Text.Json;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.AI.Tools;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Surveys.AI;

/// <summary>
/// The collector tools (listSurveyCollectors, saveSurveyCollector, setSurveyCollectorStatus, getSurveyCollectorQrCode)
/// check the survey the way the collectors pages do, write through the Core collector editor, take and give times in the
/// user's time zone, and never show a password or an invitation list's token.
/// </summary>
public sealed class SurveyCollectorToolsTests : IAsyncLifetime
{
    private SurveyDistributionToolHarness _harness;

    public async ValueTask InitializeAsync()
        => _harness = await SurveyDistributionToolHarness.StartAsync();

    public async ValueTask DisposeAsync()
        => await _harness.DisposeAsync();

    [Fact]
    public async Task ListSurveyCollectors_WhenNotSignedIn_Refuses()
    {
        // Arrange
        var survey = await _harness.PublishAsync();
        _harness.Operations.Add(SurveyOperation.Manage);

        // Act
        var result = await _harness.InvokeAsAsync(new ListSurveyCollectorsTool(), SurveyDistributionToolHarness.Anonymous(), ("survey", survey.Name));

        // Assert
        Assert.Equal("This tool works only for a signed-in person.", result);
    }

    [Fact]
    public async Task ListSurveyCollectors_WithoutManage_Refuses()
    {
        // Arrange
        var survey = await _harness.PublishAsync();
        _harness.Operations.Add(SurveyOperation.ViewResponses);

        // Act
        var result = await _harness.InvokeAsync(new ListSurveyCollectorsTool(), ("survey", survey.Name));

        // Assert
        Assert.StartsWith("Nothing was listed", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListSurveyCollectors_GivesTheWebLinkButNeverAnInvitationListsTokenOrPassword()
    {
        // Arrange: the default web link, and an invitation list with a password.
        var survey = await _harness.PublishAsync();
        var list = await _harness.AddCollectorAsync(survey, SurveyCollectorKinds.Invitation, collector =>
        {
            collector.Token = "invitationtoken123";
            SurveyCollectorManager.SetPassword(collector, "s3cret!");
        });
        _harness.Operations.Add(SurveyOperation.Manage);

        // Act
        var result = await _harness.InvokeAsync(new ListSurveyCollectorsTool(), ("survey", survey.Name));

        // Assert
        using var document = JsonDocument.Parse(result);
        var collectors = document.RootElement.GetProperty("collectors").EnumerateArray().ToList();
        var webLink = Assert.Single(collectors, item => item.GetProperty("kind").GetString() == "webLink");
        var invitations = Assert.Single(collectors, item => item.GetProperty("kind").GetString() == "invitationList");

        Assert.Contains("/s/tok", webLink.GetProperty("link").GetString(), StringComparison.Ordinal);
        Assert.Equal(JsonValueKind.Null, invitations.GetProperty("link").ValueKind);
        Assert.True(invitations.GetProperty("hasPassword").GetBoolean());
        Assert.DoesNotContain("invitationtoken123", result, StringComparison.Ordinal);
        Assert.DoesNotContain(list.PasswordHash, result, StringComparison.Ordinal);
        Assert.DoesNotContain("s3cret", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListSurveyCollectors_CountsCompletedResponses_ButNotBelowAnAnonymousSurveysMinimum()
    {
        // Arrange: two completed responses through each survey's default link; one survey is anonymous with a minimum
        // group size of five.
        var identified = await _harness.PublishAsync();
        var anonymous = await _harness.PublishAsync(survey => survey.Access = new SurveyAccessSettings { Anonymity = AnonymityMode.Anonymous, MinimumGroupSize = 5 });
        await AddCompletedResponsesAsync(identified, 2);
        await AddCompletedResponsesAsync(anonymous, 2);
        _harness.Operations.Add(SurveyOperation.Manage);

        // Act
        var identifiedResult = await _harness.InvokeAsync(new ListSurveyCollectorsTool(), ("survey", identified.Name));
        var anonymousResult = await _harness.InvokeAsync(new ListSurveyCollectorsTool(), ("survey", anonymous.Name));

        // Assert
        Assert.Equal(2, CollectorsOf(identifiedResult).Single().GetProperty("completedResponses").GetInt32());
        Assert.Equal(JsonValueKind.Null, CollectorsOf(anonymousResult).Single().GetProperty("completedResponses").ValueKind);
    }

    [Fact]
    public async Task SaveSurveyCollector_CreatesAKioskWithItsWindowInTheUsersTimeZone()
    {
        // Arrange
        var survey = await _harness.PublishAsync();
        _harness.Operations.Add(SurveyOperation.Manage);

        // Act: 9:00 and 17:00 on 10 December in New York (UTC-5).
        var result = await _harness.InvokeAsync(new SaveSurveyCollectorTool(),
            ("survey", survey.Name),
            ("kind", "kiosk"),
            ("name", "Lobby kiosk"),
            ("opens", "2026-12-10T09:00"),
            ("closes", "2026-12-10T17:00"),
            ("maxResponses", 50),
            ("variables", new Dictionary<string, string> { ["site"] = "lobby" }),
            ("kioskResetSeconds", 20));

        // Assert
        using var document = JsonDocument.Parse(result);
        var id = document.RootElement.GetProperty("collector").GetProperty("id").GetString();
        var saved = await FindCollectorAsync(id);

        Assert.Equal(SurveyCollectorKinds.Kiosk, saved.Kind);
        Assert.Equal("Lobby kiosk", saved.Name);
        Assert.Equal(new DateTime(2026, 12, 10, 14, 0, 0), saved.OpensUtc);
        Assert.Equal(new DateTime(2026, 12, 10, 22, 0, 0), saved.ClosesUtc);
        Assert.Equal(50, saved.MaxResponses);
        Assert.Equal("lobby", saved.Variables["site"]);
        Assert.Equal(20, saved.KioskResetSeconds);
        Assert.Equal("2026-12-10T09:00:00-05:00", document.RootElement.GetProperty("collector").GetProperty("opens").GetString());
    }

    [Fact]
    public async Task SaveSurveyCollector_ChangesOnlyTheValuesGiven_AndCanRemoveAPassword()
    {
        // Arrange: a web link with a window, a limit, variables and a password.
        var survey = await _harness.PublishAsync();
        var link = await _harness.AddCollectorAsync(survey, SurveyCollectorKinds.WebLink, collector =>
        {
            collector.Name = "Newsletter";
            collector.OpensUtc = new DateTime(2026, 12, 10, 14, 0, 0, DateTimeKind.Utc);
            collector.MaxResponses = 10;
            collector.Variables = new Dictionary<string, string> { ["source"] = "news" };
            SurveyCollectorManager.SetPassword(collector, "s3cret!");
        });
        _harness.Operations.Add(SurveyOperation.Manage);

        // Act
        var result = await _harness.InvokeAsync(new SaveSurveyCollectorTool(), ("collectorId", link.ItemId), ("name", "Spring newsletter"), ("removePassword", true));

        // Assert
        var saved = await FindCollectorAsync(link.ItemId);
        Assert.Contains("\"message\":\"The collector was saved.\"", result, StringComparison.Ordinal);
        Assert.Equal("Spring newsletter", saved.Name);
        Assert.Equal(new DateTime(2026, 12, 10, 14, 0, 0), saved.OpensUtc);
        Assert.Equal(10, saved.MaxResponses);
        Assert.Equal("news", saved.Variables["source"]);
        Assert.Null(saved.PasswordHash);
    }

    [Fact]
    public async Task SaveSurveyCollector_RefusesAClosingTimeBeforeTheOpening()
    {
        // Arrange
        var survey = await _harness.PublishAsync();
        _harness.Operations.Add(SurveyOperation.Manage);

        // Act
        var result = await _harness.InvokeAsync(new SaveSurveyCollectorTool(), ("survey", survey.Name), ("opens", "2026-12-10T17:00"), ("closes", "2026-12-10T09:00"));

        // Assert
        Assert.StartsWith("Nothing was saved", result, StringComparison.Ordinal);
        Assert.Single(await ListCollectorsAsync(survey));
    }

    [Fact]
    public async Task SaveSurveyCollector_DoesNotCreateAnInvitationList()
    {
        // Arrange
        var survey = await _harness.PublishAsync();
        _harness.Operations.Add(SurveyOperation.Manage);

        // Act
        var result = await _harness.InvokeAsync(new SaveSurveyCollectorTool(), ("survey", survey.Name), ("kind", "invitationList"));

        // Assert
        Assert.StartsWith("Nothing was saved", result, StringComparison.Ordinal);
        Assert.Single(await ListCollectorsAsync(survey));
    }

    [Fact]
    public async Task SaveSurveyCollector_OfAnInvitationList_WithoutManageInvitations_Refuses()
    {
        // Arrange: the user manages the survey but not its invitations.
        var survey = await _harness.PublishAsync();
        var list = await _harness.AddCollectorAsync(survey, SurveyCollectorKinds.Invitation);
        _harness.Operations.Add(SurveyOperation.Manage);

        // Act
        var result = await _harness.InvokeAsync(new SaveSurveyCollectorTool(), ("collectorId", list.ItemId), ("name", "Renamed"));

        // Assert
        Assert.StartsWith("Nothing was saved", result, StringComparison.Ordinal);
        Assert.Equal(SurveyCollectorKinds.Invitation, (await FindCollectorAsync(list.ItemId)).Name);
    }

    [Fact]
    public async Task SetSurveyCollectorStatus_ClosesOneCollector_AndLeavesTheSurveyOpen()
    {
        // Arrange
        var survey = await _harness.PublishAsync();
        var link = await _harness.AddCollectorAsync(survey, SurveyCollectorKinds.WebLink);
        _harness.Operations.Add(SurveyOperation.Manage);

        // Act
        var result = await _harness.InvokeAsync(new SetSurveyCollectorStatusTool(), ("collectorId", link.ItemId), ("status", "closed"));

        // Assert
        Assert.Contains("\"status\":\"closed\"", result, StringComparison.Ordinal);
        Assert.Equal(CollectorStatus.Closed, (await FindCollectorAsync(link.ItemId)).Status);
        Assert.Equal(SurveyStatus.Open, (await _harness.ReadAsync(services => services.GetRequiredService<SurveyStore>().FindByIdAsync(survey.ItemId).AsTask())).Status);
    }

    [Fact]
    public async Task SetSurveyCollectorStatus_WithoutManage_Refuses()
    {
        // Arrange
        var survey = await _harness.PublishAsync();
        var link = await _harness.AddCollectorAsync(survey, SurveyCollectorKinds.WebLink);

        // Act
        var result = await _harness.InvokeAsync(new SetSurveyCollectorStatusTool(), ("collectorId", link.ItemId), ("status", "closed"));

        // Assert
        Assert.StartsWith("Nothing was changed", result, StringComparison.Ordinal);
        Assert.Equal(CollectorStatus.Open, (await FindCollectorAsync(link.ItemId)).Status);
    }

    [Fact]
    public async Task GetSurveyCollectorQrCode_GivesTheAdminAddressOfTheImage()
    {
        // Arrange
        var survey = await _harness.PublishAsync();
        var link = await _harness.AddCollectorAsync(survey, SurveyCollectorKinds.WebLink);
        _harness.Operations.Add(SurveyOperation.Manage);

        // Act
        var result = await _harness.InvokeAsync(new GetSurveyCollectorQrCodeTool(), ("collectorId", link.ItemId));

        // Assert
        using var document = JsonDocument.Parse(result);
        Assert.Equal($"~/Admin/surveys/collectors/{link.ItemId}/qr.svg", document.RootElement.GetProperty("qrCode").GetString());
    }

    [Fact]
    public async Task GetSurveyCollectorQrCode_OfAnInvitationList_Refuses()
    {
        // Arrange
        var survey = await _harness.PublishAsync();
        var list = await _harness.AddCollectorAsync(survey, SurveyCollectorKinds.Invitation);
        _harness.Operations.Add(SurveyOperation.Manage);
        _harness.Operations.Add(SurveyOperation.ManageInvitations);

        // Act
        var result = await _harness.InvokeAsync(new GetSurveyCollectorQrCodeTool(), ("collectorId", list.ItemId));

        // Assert
        Assert.StartsWith("No QR code was made", result, StringComparison.Ordinal);
        Assert.DoesNotContain(list.Token, result, StringComparison.Ordinal);
    }

    private static List<JsonElement> CollectorsOf(string result)
    {
        using var document = JsonDocument.Parse(result);

        return document.RootElement.GetProperty("collectors").EnumerateArray().Select(item => item.Clone()).ToList();
    }

    private Task<SurveyCollector> FindCollectorAsync(string collectorId)
        => _harness.ReadAsync(services => services.GetRequiredService<SurveyCollectorStore>().FindByIdAsync(collectorId).AsTask());

    private Task<IReadOnlyList<SurveyCollector>> ListCollectorsAsync(Survey survey)
        => _harness.ReadAsync(services => services.GetRequiredService<SurveyCollectorStore>().ListBySurveyAsync(survey.ItemId));

    private Task<bool> AddCompletedResponsesAsync(Survey survey, int count)
        => _harness.ReadAsync(async services =>
        {
            var collector = Assert.Single(await services.GetRequiredService<SurveyCollectorStore>().ListBySurveyAsync(survey.ItemId));

            for (var index = 0; index < count; index++)
            {
                await services.GetRequiredService<SurveyResponseStore>().CreateAsync(new SurveyResponse
                {
                    SurveyId = survey.ItemId,
                    SurveyVersionId = survey.PublishedVersionId,
                    VersionNumber = 1,
                    CollectorId = collector.ItemId,
                    Status = SurveyResponseStatus.Completed,
                    StartedUtc = RuntimeHarnessNow,
                    CompletedUtc = RuntimeHarnessNow,
                });
            }

            return true;
        });

    private static DateTime RuntimeHarnessNow
        => TestSupport.RuntimeTestHarness.Now;
}
