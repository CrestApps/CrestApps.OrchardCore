using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CrestApps.Core;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.AIProfiles;

/// <summary>
/// The voice list of the profile, profile template and persona editors, for roles that manage only one of them: each sees
/// the voices of the realtime deployment, picks another one with the keyboard and saves it. The voice stays when the list
/// can't be loaded. The site has an OpenAI connection to this machine that nothing answers: the provider's list of realtime
/// voices is part of its package, so no provider is called.
/// </summary>
public sealed partial class VoiceListJourneyTests
{
    private const string ProfileRole = "Profile editor";
    private const string TemplateRole = "Template editor";
    private const string PersonaRole = "Persona editor";
    private const string OtherRole = "Deployment editor";

    // The input the Markdown editor (EasyMDE, over CodeMirror) makes for the instructions. A text box of ours has an id.
    private static readonly string[] _markdownEditorInput = ["control-name: textarea: no label", "focus-visible: textarea: no outline or shadow"];

    // The profile, the profile template and the persona, which are records of three lists.
    private static readonly string _recordId = UniqueId.GenerateId();

    private static readonly string[] _features =
    [
        "CrestApps.OrchardCore.OpenAI",
        "CrestApps.OrchardCore.AI.ConnectionManagement",
        "CrestApps.OrchardCore.AI.Personas",
        "CrestApps.OrchardCore.AI.Chat",
    ];

    private readonly SiteFixture _site;

    public VoiceListJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    [Theory]
    [InlineData("desktop")]
    [InlineData("phone")]
    public async Task ARoleThatManagesOneEditor_PicksAVoice_AndKeepsItWhenTheListCannotBeLoaded(string viewportName)
    {
        // Arrange
        SkipWithoutHost();
        var tenant = await CreateSiteAsync();

        foreach (var (role, editor, select) in new[]
        {
            (ProfileRole, $"Admin/ai/profile/edit/{_recordId}", "#chatModeVoiceSelect"),
            (TemplateRole, $"Admin/ai/template/edit/{_recordId}", "#chatModeVoiceSelect"),
            (PersonaRole, $"Admin/ai/persona/edit/{_recordId}", "#personaVoiceSelect"),
        })
        {
            await using var page = await _site.OpenAsync(tenant.BaseAddress, Viewport.Named(viewportName));
            await page.SignInAsync(UserName(role), TestSiteLogin.Password);
            var name = $"voice-list-{UserName(role)}";

            // Act: the editor opens with the saved voice and the voices of the deployment.
            await page.GotoAsync(editor);
            var voice = page.Page.Locator(select);

            // Assert
            await Assertions.Expect(voice.Locator("option[value='cedar']")).ToBeAttachedAsync();
            await Assertions.Expect(voice).ToHaveValueAsync("marin");
            await voice.ScrollIntoViewIfNeededAsync();
            await CheckAsync(page, name);

            // Act: another voice, with the keyboard only.
            await voice.FocusAsync();
            await page.Page.Keyboard.TypeAsync("cedar");
            await Assertions.Expect(voice).ToHaveValueAsync("cedar");
            await SaveAsync(page);
            await page.GotoAsync(editor);

            // Assert
            await Assertions.Expect(voice).ToHaveValueAsync("cedar");

            // Act: the list can't be loaded, and the editor is saved all the same.
            await page.Page.RouteAsync(RealtimeVoices(), route => route.FulfillAsync(new RouteFulfillOptions { Status = 500, Body = "Out of order" }));
            await page.GotoAsync(editor);
            await Assertions.Expect(voice).ToHaveValueAsync("cedar");
            page.ClearProblems();
            await page.ScreenshotAsync($"{name}-not-loaded");
            await SaveAsync(page);
            await page.Page.UnrouteAsync(RealtimeVoices());
            page.ClearProblems();
            await page.GotoAsync(editor);

            // Assert
            await Assertions.Expect(voice.Locator("option[value='marin']")).ToBeAttachedAsync();
            await Assertions.Expect(voice).ToHaveValueAsync("cedar");
            await CheckAsync(page, name);
        }
    }

    [Theory]
    [InlineData("voice-model")]
    [InlineData("other-voice-model")]
    public async Task ASaveBeforeTheListArrives_KeepsTheVoice(string deploymentName)
    {
        // Arrange: a list that never arrives, so the page's network never becomes idle.
        SkipWithoutHost();
        var tenant = await CreateSiteAsync();
        await using var page = await _site.OpenAsync(tenant.BaseAddress, Viewport.Desktop);
        await page.SignInAsync(UserName(ProfileRole), TestSiteLogin.Password);
        await page.Page.RouteAsync(RealtimeVoices(), _ => Task.CompletedTask);
        await page.Page.GotoAsync(new Uri(tenant.BaseAddress, $"Admin/ai/profile/edit/{_recordId}").ToString(), new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
        await page.Page.Locator("#chatModeConversationDeploymentSelect").SelectOptionAsync(deploymentName);
        await Assertions.Expect(page.Page.Locator("#chatModeVoiceSelect")).ToHaveValueAsync("marin");

        // Act
        await SaveAsync(page);

        // Assert: both deployments have the voice.
        await page.Page.UnrouteAsync(RealtimeVoices());
        await page.GotoAsync($"Admin/ai/profile/edit/{_recordId}");
        await Assertions.Expect(page.Page.Locator("#chatModeConversationDeploymentSelect")).ToHaveValueAsync(deploymentName);
        await Assertions.Expect(page.Page.Locator("#chatModeVoiceSelect optgroup")).Not.ToHaveCountAsync(0);
        await Assertions.Expect(page.Page.Locator("#chatModeVoiceSelect")).ToHaveValueAsync("marin");
    }

    [Fact]
    public async Task ADeploymentWithoutVoices_OffersOnlyTheDefaultVoice()
    {
        // Arrange: the list is there, and it is empty. The saved voice belongs to some other deployment then, and a provider
        // that gets a voice it doesn't have refuses the profile's instructions with it.
        SkipWithoutHost();
        var tenant = await CreateSiteAsync();
        await using var page = await _site.OpenAsync(tenant.BaseAddress, Viewport.Desktop);
        await page.SignInAsync(UserName(ProfileRole), TestSiteLogin.Password);
        await page.Page.RouteAsync(RealtimeVoices(), route => route.FulfillAsync(new RouteFulfillOptions { ContentType = "application/json", Body = "{\"voices\":[]}" }));

        // Act
        await page.GotoAsync($"Admin/ai/profile/edit/{_recordId}");

        // Assert
        await Assertions.Expect(page.Page.Locator("#chatModeVoiceSelect")).ToHaveValueAsync(string.Empty);
        await Assertions.Expect(page.Page.Locator("#chatModeVoiceSelect option")).ToHaveCountAsync(1);
    }

    [Fact]
    public async Task AnotherDeployment_WhoseListCannotBeLoaded_DoesNotTakeTheVoiceAlong()
    {
        // Arrange: a voice belongs to the deployment it was picked from.
        SkipWithoutHost();
        var tenant = await CreateSiteAsync();
        await using var page = await _site.OpenAsync(tenant.BaseAddress, Viewport.Desktop);
        await page.SignInAsync(UserName(ProfileRole), TestSiteLogin.Password);
        await page.Page.RouteAsync(OtherDeploymentVoices(), route => route.FulfillAsync(new RouteFulfillOptions { Status = 500, Body = "Out of order" }));
        await page.GotoAsync($"Admin/ai/profile/edit/{_recordId}");
        var deployment = page.Page.Locator("#chatModeConversationDeploymentSelect");
        var voice = page.Page.Locator("#chatModeVoiceSelect");
        await Assertions.Expect(voice).ToHaveValueAsync("marin");

        // Act and assert
        await deployment.SelectOptionAsync("other-voice-model");
        await Assertions.Expect(voice).ToHaveValueAsync(string.Empty);

        // Going back finds it again.
        await deployment.SelectOptionAsync("voice-model");
        await Assertions.Expect(voice).ToHaveValueAsync("marin");
    }

    [Fact]
    public async Task TheVoiceLists_AnswerOnlyTheRolesWhoseEditorsShowThem()
    {
        // Arrange
        SkipWithoutHost();
        var tenant = await CreateSiteAsync();

        foreach (var (role, realtime, textToSpeech) in new[]
        {
            (ProfileRole, true, true),
            (TemplateRole, true, false),
            (PersonaRole, true, true),
            (OtherRole, false, false),
        })
        {
            await using var page = await _site.OpenAsync(tenant.BaseAddress, Viewport.Desktop);
            await page.SignInAsync(UserName(role), TestSiteLogin.Password);

            // Act
            var answers = (
                await AnswersAsync(page, tenant, "CrestApps.OrchardCore.AI.Chat/Realtime/Voices?deploymentName=voice-model"),
                await AnswersAsync(page, tenant, "ai/api/voices?deploymentName=voice-model"));

            // Assert
            Assert.Equal((role, (realtime, textToSpeech)), (role, answers));
        }
    }

    // A refused request is sent to the access denied page, which answers with a page of its own.
    private static async Task<bool> AnswersAsync(SitePage page, TestTenant tenant, string path)
    {
        var response = await page.Context.APIRequest.GetAsync(new Uri(tenant.BaseAddress, path).ToString(), new APIRequestContextOptions { MaxRedirects = 0 });

        return response.Ok && (await response.TextAsync()).Contains("\"voices\"", StringComparison.Ordinal);
    }

    private static async Task SaveAsync(SitePage page)
    {
        await page.Page.Locator(".action-bar-bottom button[type='submit']").First.ClickAsync();
        await page.Page.WaitForURLAsync(url => !url.Contains("/edit/", StringComparison.Ordinal));
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    private static async Task CheckAsync(SitePage page, string name)
    {
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await page.ScreenshotAsync(name);
        PageAssert.NoFindings(name, page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync(), _markdownEditorInput);
    }

    private void SkipWithoutHost()
    {
        if (_site.SkipReason is not null || _site.Host is null)
        {
            Assert.Skip(_site.SkipReason ?? "The journey sets up a tenant of its own on the hosted site.");
        }
    }

    private static string UserName(string role)
        => role.Split(' ')[0].ToLowerInvariant();

    // A site with one realtime deployment, a profile, a profile template and a persona that speak with one of its voices,
    // and a user for each role.
    private async Task<TestTenant> CreateSiteAsync()
    {
        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, _features);

        await _site.Host.InTenantAsync(tenant.Name, async services =>
        {
            await OrchardTestHost.RunRecipeAsync(services, Recipe());

            foreach (var role in new[] { ProfileRole, TemplateRole, PersonaRole, OtherRole })
            {
                await OrchardTestHost.CreateUserAsync(services, UserName(role), role);
            }
        });

        return tenant;
    }

    private static JsonObject Recipe()
        => new()
        {
            ["name"] = "VoiceListJourney",
            ["steps"] = new JsonArray(
                new JsonObject
                {
                    ["name"] = "Roles",
                    ["Roles"] = new JsonArray(
                        Role(ProfileRole, "ManageAIProfiles"),
                        Role(TemplateRole, "ManageAIProfileTemplates"),
                        Role(PersonaRole, "ManageAIPersonas"),
                        Role(OtherRole, "ManageAIDeployments")),
                },
                new JsonObject
                {
                    ["name"] = "AIProviderConnections",
                    ["Connections"] = new JsonArray(new JsonObject
                    {
                        ["Source"] = "OpenAI",
                        ["Name"] = "local-ai",
                        ["DisplayText"] = "Local AI",
                        ["Properties"] = new JsonObject
                        {
                            ["OpenAIConnectionMetadata"] = new JsonObject { ["Endpoint"] = "https://127.0.0.1/v1", ["ApiKey"] = "not-a-real-key" },
                        },
                    }),
                },
                new JsonObject
                {
                    ["name"] = "AIDeployment",
                    ["Deployments"] = new JsonArray(
                        Deployment("text-model", "textGeneration", "streaming"),
                        Deployment("voice-model", "realtime", "audioInput", "audioOutput"),
                        Deployment("other-voice-model", "realtime", "audioInput", "audioOutput")),
                },
                new JsonObject
                {
                    ["name"] = "AIProfile",
                    ["Profiles"] = new JsonArray(new JsonObject
                    {
                        ["ItemId"] = _recordId,
                        ["Name"] = "reception",
                        ["DisplayText"] = "Reception assistant",
                        ["Type"] = "Chat",
                        ["ChatDeploymentName"] = "text-model",
                        ["Settings"] = SpeaksWithMarin(),
                    }),
                },
                new JsonObject
                {
                    ["name"] = "AIProfileTemplate",
                    ["Templates"] = new JsonArray(new JsonObject
                    {
                        ["ItemId"] = _recordId,
                        ["Name"] = "reception-template",
                        ["DisplayText"] = "Reception template",
                        ["Source"] = "Profile",
                        ["Properties"] = new JsonObject
                        {
                            ["ProfileTemplateMetadata"] = new JsonObject { ["ProfileType"] = "Chat", ["ConversationDeploymentName"] = "voice-model" },
                            ["ChatModeProfileSettings"] = SpeaksWithMarin()["ChatModeProfileSettings"].DeepClone(),
                        },
                    }),
                },
                new JsonObject
                {
                    ["name"] = "AIPersonas",
                    ["Personas"] = new JsonArray(new JsonObject
                    {
                        ["ItemId"] = _recordId,
                        ["Name"] = "receptionist",
                        ["DisplayText"] = "Receptionist",
                        ["Instructions"] = "You answer the phone.",
                        ["VoiceDeploymentName"] = "voice-model",
                        ["VoiceName"] = "marin",
                    }),
                }),
        };

    private static JsonObject Role(string name, string permission)
        => new()
        {
            ["Name"] = name,
            ["Permissions"] = new JsonArray("AccessAdminPanel", permission),
        };

    private static JsonObject Deployment(string name, params string[] features)
        => new()
        {
            ["Name"] = name,
            ["ModelName"] = name,
            ["ClientName"] = "OpenAI",
            ["ConnectionName"] = "local-ai",
            ["Properties"] = new JsonObject
            {
                ["AIDeploymentMetadata"] = new JsonObject { ["Features"] = new JsonArray([.. features.Select(feature => (JsonNode)feature)]) },
            },
        };

    private static JsonObject SpeaksWithMarin()
        => new()
        {
            ["ChatModeProfileSettings"] = new JsonObject
            {
                ["ChatMode"] = "Conversation",
                ["ConversationDeploymentName"] = "voice-model",
                ["VoiceName"] = "marin",
            },
        };

    [GeneratedRegex("/Realtime/Voices")]
    private static partial Regex RealtimeVoices();

    [GeneratedRegex("/Realtime/Voices.*other-voice-model")]
    private static partial Regex OtherDeploymentVoices();
}
