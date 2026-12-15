using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Agent.Users;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Tests.Agent.Users;

/// <summary>
/// O3: a user's custom user settings are changed as the settings card of the Edit page does, and the signed-in user
/// can see how they sign in, without any key or code.
/// </summary>
public sealed class UserSettingsAndSignInToolsTests
{
    [Fact]
    public async Task SaveUserCustomSettings_ChangesTheGivenField_AndKeepsTheOthers()
    {
        // Arrange
        var harness = new UserRoleToolHarness();

        using var services = harness.Build();

        // Act
        var result = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new SaveUserCustomSettingsTool(), services, new()
        {
            ["userId"] = "user-jane",
            ["settingsType"] = "UserProfile",
            ["settings"] = JsonNode.Parse("""{"UserProfile":{"Department":{"Text":"Marketing"}}}"""),
        }));

        // Assert
        Assert.True(result.GetProperty("saved").GetBoolean());
        var stored = harness.Jane.Properties["UserProfile"]["UserProfile"];
        Assert.Equal("Marketing", stored["Department"]["Text"].GetValue<string>());
        Assert.Equal("Paris", stored["Office"]["Text"].GetValue<string>());
        Assert.Equal("user-jane", Assert.Single(harness.Store.Updated));
    }

    [Fact]
    public async Task SaveUserCustomSettings_RefusesWithoutTheSettingsTypePermission_OrForAnUnknownType()
    {
        // Arrange
        var denied = new UserRoleToolHarness { Authorize = (permission, _) => !permission.Name.Contains("UserProfile", StringComparison.Ordinal) };
        var harness = new UserRoleToolHarness();

        using var deniedServices = denied.Build();
        using var services = harness.Build();

        // Act
        var refused = await AgentToolTestContext.InvokeAsync(new SaveUserCustomSettingsTool(), deniedServices, new()
        {
            ["userId"] = "user-jane",
            ["settingsType"] = "UserProfile",
            ["settings"] = JsonNode.Parse("""{"UserProfile":{"Department":{"Text":"Marketing"}}}"""),
        });
        var unknown = await AgentToolTestContext.InvokeAsync(new SaveUserCustomSettingsTool(), services, new()
        {
            ["userId"] = "user-jane",
            ["settingsType"] = "Article",
            ["settings"] = JsonNode.Parse("""{"TitlePart":{"Title":"x"}}"""),
        });

        // Assert
        Assert.Equal(AIToolCallerAuthorization.NotAllowedMessage, refused);
        Assert.StartsWith("Nothing was saved: there is no custom user settings type 'Article'", unknown, StringComparison.Ordinal);
        denied.VerifyNothingChanged();
        harness.VerifyNothingChanged();
    }

    [Theory]
    [InlineData("""{"Sections":{"ContentItems":[{"ContentType":"Article","ContentItemId":"other-page"}]}}""", "'other-page' is not the ID of an item nested in 'UserProfile'")]
    [InlineData("""{"Sections":{"ContentItems":[{"contentitemid":"other-page"}]}}""", "'other-page' is not the ID of an item nested in 'UserProfile'")]
    [InlineData("""{"ContentItemId":"other-page"}""", "'ContentItemId' is not a part of 'UserProfile'")]
    [InlineData("""{"Owner":"user-1"}""", "'Owner' is not a part of 'UserProfile'")]
    public async Task SaveUserCustomSettings_ThatNamesAnotherContentItem_LoadsAndSavesNothing(string settings, string reason)
    {
        // Arrange
        var harness = new UserRoleToolHarness();

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveUserCustomSettingsTool(), services, new()
        {
            ["userId"] = "user-jane",
            ["settingsType"] = "UserProfile",
            ["settings"] = JsonNode.Parse(settings),
        });

        // Assert
        Assert.StartsWith($"Nothing was saved: {reason}", result, StringComparison.Ordinal);
        harness.ContentManager.Verify(manager => manager.GetAsync(It.IsAny<string>(), It.IsAny<VersionOptions>()), Times.Never);
        harness.VerifyNothingChanged();
    }

    [Fact]
    public async Task SaveUserCustomSettings_WhenTheWholeItemNeedsMorePermission_SavesNothing()
    {
        // Arrange
        var harness = new UserRoleToolHarness();

        using var services = harness.Build();

        services.GetRequiredService<FakeAuthorizationService>().Fail = (_, resource) =>
            resource is ContentItem item && JObject.FromObject(item).ToJsonString().Contains("Article", StringComparison.Ordinal);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveUserCustomSettingsTool(), services, new()
        {
            ["userId"] = "user-jane",
            ["settingsType"] = "UserProfile",
            ["settings"] = JsonNode.Parse("""{"Sections":{"ContentItems":[{"ContentType":"Article"}]}}"""),
        });

        // Assert
        Assert.Equal(AIToolCallerAuthorization.NotAllowedMessage, result);
        harness.VerifyNothingChanged();
    }

    [Fact]
    public async Task SaveUserCustomSettings_WhenTheContentHandlersRefuse_SavesNothing()
    {
        // Arrange
        var harness = new UserRoleToolHarness();
        harness.SettingsValidation = new ContentValidateResult();
        harness.SettingsValidation.Fail(new System.ComponentModel.DataAnnotations.ValidationResult("The department is required."));

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveUserCustomSettingsTool(), services, new()
        {
            ["userId"] = "user-jane",
            ["settingsType"] = "UserProfile",
            ["settings"] = JsonNode.Parse("""{"UserProfile":{"Department":{"Text":""}}}"""),
        });

        // Assert
        Assert.Equal("Nothing was saved: The department is required.", result);
        Assert.Equal("Sales", harness.Jane.Properties["UserProfile"]["UserProfile"]["Department"]["Text"].GetValue<string>());
        harness.VerifyNothingChanged();
    }

    [Fact]
    public async Task GetMySignInMethods_ShowsTheCallersOwnMethods_WithoutAnyKey()
    {
        // Arrange
        var harness = new UserRoleToolHarness();
        harness.Caller.Passkeys.Add(new UserPasskey { Name = "Laptop", CredentialId = [9], PublicKey = [7, 7], CreatedUtc = new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc) });

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new GetMySignInMethodsTool(), services);

        // Assert
        var json = AgentToolTestContext.ReadJson(result);
        Assert.Equal(AgentToolTestContext.UserName, json.GetProperty("userName").GetString());
        Assert.False(json.GetProperty("hasPassword").GetBoolean());
        Assert.Equal("Laptop", json.GetProperty("passkeys")[0].GetProperty("name").GetString());
        Assert.DoesNotContain(UserRoleToolHarness.Canary, result, StringComparison.Ordinal);
        Assert.DoesNotContain("publicKey", result, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetMySignInMethods_RefusesACallerWhoIsNotSignedIn()
    {
        // Arrange
        var harness = new UserRoleToolHarness { SignedIn = false };

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new GetMySignInMethodsTool(), services);

        // Assert
        Assert.Equal(AIToolCallerAuthorization.NotAllowedMessage, result);
    }
}
