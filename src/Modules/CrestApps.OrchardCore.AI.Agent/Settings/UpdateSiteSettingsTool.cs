using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Agent.Editors;
using CrestApps.OrchardCore.AI.Core.AccessChanges;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.DisplayManagement;
using OrchardCore.Environment.Shell;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Agent.Settings;

/// <summary>
/// Changes fields of one site settings page the way the Settings admin page saves it: the site display drivers bind and
/// validate the posted values, protect credentials, run their side effects and ask for the tenant reload. Nothing is saved when a driver reports
/// an error, and the errors are returned as the drivers wrote them.
/// </summary>
public sealed class UpdateSiteSettingsTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "updateSiteSettings";

    // The settings pages a chat never changes: user registration, user login (the Login page of the Users settings,
    // LoginSettingsDisplayDriver.GroupId, which also holds the two-factor and external sign-in settings), password reset,
    // change of e-mail, reCaptcha, the security headers, HTTPS and the reverse proxy.
    private static readonly HashSet<string> _deniedGroups = new(StringComparer.OrdinalIgnoreCase)
    {
        "userRegistration",
        "userLogin",
        "userResetPassword",
        "userChangeEmail",
        "recaptcha",
        "SecurityHeaders",
        "Https",
        "ReverseProxy",
    };

    // The settings sections a chat never changes on any page: the admin chat widget, the MCP server, the A2A host, WebMCP,
    // how AI visitors are told apart (the limits on visitors count by it), the AI profile that replies to and triages
    // tickets on every desk that names none (Settings › Service Desk), the roles a subscriber gets at checkout, and the
    // applications people sign in with whose sections have none of the words below.
    private static readonly HashSet<string> _deniedSections = new(StringComparer.OrdinalIgnoreCase)
    {
        "AIChatAdminWidgetSettings",
        "McpServerSettings",
        "A2AHostSettings",
        "WebMcpSettings",
        "AIVisitorIdentityOptions",
        "TicketAISettings",
        "SubscriptionRoleSettings",
        "AzureADSettings",
        "MicrosoftAccountSettings",
        "FacebookSettings",
        "TwitterSettings",
    };

    // A section with one of these words in its name protects the site or the assistant, such as PromptSecurityOptions, or
    // decides who signs in, such as GoogleAuthenticationSettings, so it is refused on any page. A new section of this kind
    // is refused too, without being listed here.
    private static readonly string[] _deniedSectionWords =
    [
        "Security",
        "Password",
        "TwoFactor",
        "Captcha",
        "RateLimit",
        "Authentication",
        "Login",
        "Signin",
        "OpenId",
    ];

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "groupId": {
          "type": "string",
          "description": "The ID of the settings group, from listSiteSettingsGroups, such as 'general', 'admin' or 'email'."
        },
        "changes": {
          "type": "object",
          "description": "The fields to change, keyed by section name and then by field name, in the shape getSiteSettings returns, for example { \"ISite.AdminSettings\": { \"DisplayMenuFilter\": true } }. Send only the fields to change; the other fields keep their current values. A secret value is never accepted."
        }
      },
      "required": [
        "groupId",
        "changes"
      ],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Changes fields of one settings group; send only the fields to change, in the shape returned by getSiteSettings. Returns validation errors, or the saved values and whether the site is reloading. Secrets are never accepted.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>()
    {
        ["Strict"] = false,
    };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        if (!arguments.TryGetFirstString("groupId", out var groupId) || string.IsNullOrWhiteSpace(groupId))
        {
            return "Nothing was saved: give the groupId of a settings page. Use listSiteSettingsGroups to find it.";
        }

        groupId = groupId.Trim();

        // One wrong value on these pages locks people out or hands the site to someone else, so a chat never changes them
        // (review of pull request 1334, F4).
        if (_deniedGroups.Contains(groupId))
        {
            return $"Nothing was saved: the '{groupId}' settings decide who can sign up and sign in, how the site is reached or what protects it, and one wrong value can lock everyone out or let someone in, so they are not changed from the chat. A person changes them on the settings page.";
        }

        if (!AgentToolArguments.TryReadJsonObject(arguments, "changes", out var changes) || changes is null || changes.Count == 0)
        {
            return "Nothing was saved: changes must be an object keyed by section name and then by field name, as getSiteSettings returns them.";
        }

        if (await SiteSettingsEditor.IsCustomSettingsGroupAsync(services, groupId))
        {
            return $"Nothing was saved: the settings group '{groupId}' is a custom settings content type. These tools do not change custom settings; a person edits them on the settings page.";
        }

        var httpContext = services.GetRequiredService<IHttpContextAccessor>().HttpContext;
        var siteService = services.GetRequiredService<ISiteService>();

        // The editor is built from the current settings, as the page shows it before a person changes it.
        var before = await SiteSettingsEditor.BuildAsync(services, httpContext, await siteService.GetSiteSettingsAsync(), groupId);

        if (before is null || before.Sections.Count == 0)
        {
            return $"Nothing was saved: no settings page '{groupId}' was found that you can manage. Use listSiteSettingsGroups to see the settings pages you can open.";
        }

        if (before.Unsupported.Count > 0)
        {
            return $"Nothing was saved: this settings page cannot be changed from the chat because {string.Join("; ", before.Unsupported)}. A person can change it on the settings page.";
        }

        var problems = SiteSettingsEditor.ValidateChanges(before, changes, out var normalized);

        if (problems.Count > 0)
        {
            return $"Nothing was saved: {string.Join(" ", problems)}";
        }

        // The settings that decide which assistant the admin widget runs, what outside clients reach through MCP, A2A and
        // WebMCP, and what protects the assistant: changing them from the chat would let the assistant rewire itself
        // (review of pull request 1334, F4).
        var denied = normalized.Keys.Where(IsDeniedSection).ToList();

        if (denied.Count > 0)
        {
            return $"Nothing was saved: the settings {string.Join(", ", denied)} decide which assistant runs, what outside clients can reach, who can sign in or what protects the site and the assistant, so they are not changed from the chat. A person changes them on the settings page.";
        }

        // The settings editors keep what they changed about who may use a tool until the save is known, as the settings page
        // does: SaveAsync records it as soon as the settings are saved, and what it did not record is dropped here.
        try
        {
            return await SaveAsync(services, httpContext, siteService, groupId, before, normalized);
        }
        finally
        {
            await AIToolAccessSettingsChanges.FlushAsync(httpContext, saved: false, CancellationToken.None);
        }
    }

    private static async Task<object> SaveAsync(
        IServiceProvider services,
        HttpContext httpContext,
        ISiteService siteService,
        string groupId,
        SettingsEditor before,
        Dictionary<string, JsonObject> normalized)
    {
        var formValues = SiteSettingsEditor.BuildFormValues(before, normalized);
        var site = await siteService.LoadSiteSettingsAsync();
        var protectedValues = ReadProtectedValues(site);
        var updater = new FormValuesModelUpdater(services, httpContext, formValues);
        var shellReleaseManager = services.GetRequiredService<IShellReleaseManager>();

        IShape shape;

        try
        {
            shape = await services.GetRequiredService<IDisplayManager<ISite>>().UpdateEditorAsync(site, updater, false, groupId);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A settings editor that can't read a value throws, such as one that wants a list and is given text.
            shellReleaseManager.SuspendReleaseRequest();
            services.GetService<ILoggerFactory>()?.CreateLogger<UpdateSiteSettingsTool>()
                .LogWarning(ex, "AI tool '{ToolName}' could not save the settings page '{GroupId}'.", TheName, groupId);

            return $"Nothing was saved: the '{groupId}' settings page couldn't read the values ({ex.GetType().Name}: {ex.Message}). Check each value has the form getSiteSettings shows in its schema (a list where it says a list) and try again.";
        }

        var after = SiteSettingsEditor.Capture(services, shape);

        if (after is null)
        {
            shellReleaseManager.SuspendReleaseRequest();

            // The page was found before the save (before has sections), so this isn't a missing page: the editor
            // returned nothing to read back, which a settings driver does when it fails on a value.
            return $"Nothing was saved: the '{groupId}' settings page didn't accept the values and returned no editor to read back. Check each value has the form getSiteSettings shows in its schema (a list where it says a list); the site's log has the details.";
        }

        if (!updater.ModelState.IsValid)
        {
            // As the settings page does: an invalid post keeps the tenant from reloading.
            shellReleaseManager.SuspendReleaseRequest();

            return AgentToolResults.Json(new
            {
                saved = false,
                groupId,
                errors = updater.ModelState
                    .Where(entry => entry.Value.Errors.Count > 0)
                    .SelectMany(entry => entry.Value.Errors.Select(error => new
                    {
                        field = string.IsNullOrEmpty(entry.Key) ? null : entry.Key,
                        message = string.IsNullOrEmpty(error.ErrorMessage)
                            ? "The value is not valid."
                            : error.ErrorMessage,
                    }))
                    .ToList(),
                note = "Nothing was saved. Fix the fields named in the errors and try again.",
            });
        }

        if (ReadProtectedValues(site) != protectedValues)
        {
            shellReleaseManager.SuspendReleaseRequest();

            return "Nothing was saved: saving this page would change the super user, the site salt, the home route, or the address or CDN address of the site, which these tools never change. A person changes them on the settings page.";
        }

        await siteService.UpdateSiteSettingsAsync(site);
        await AIToolAccessSettingsChanges.FlushAsync(httpContext, saved: true, CancellationToken.None);

        // Read the page back from the saved settings, as reopening it would: the editor shapes the update returned can
        // still hold the values from before the save, which made the tool answer "changed: []" with the old values.
        after = await SiteSettingsEditor.BuildAsync(services, httpContext, site, groupId) is { Sections.Count: > 0 } reopened
            ? reopened
            : after;

        return AgentToolResults.Json(new
        {
            saved = true,
            groupId,
            changed = SiteSettingsEditor.GetChangedFields(before, after),
            sections = after.Sections
                .Select(section => new
                {
                    name = section.Name,
                    values = SiteSettingsEditor.DescribeValues(section),
                })
                .ToList(),
            reloadRequested = after.ReloadsTenant ? true : (bool?)null,
            note = after.ReloadsTenant
                ? "The settings are saved and the site reloads when this request ends; the chat may reconnect."
                : "The settings are saved. Some settings pages also reload the site after a save without saying so; the chat may then reconnect.",
        });
    }

    // A section is named after its form prefix, such as ISite.McpServerSettings.
    internal static bool IsDeniedSection(string sectionName)
    {
        var separator = sectionName.LastIndexOf('.');
        var name = separator < 0 ? sectionName : sectionName[(separator + 1)..];

        return _deniedSections.Contains(name) || _deniedSectionWords.Any(word => name.Contains(word, StringComparison.OrdinalIgnoreCase));
    }

    // The values a settings page never changes; a save that changes one of them is refused.
    private static string ReadProtectedValues(ISite site)
        => JsonSerializer.Serialize(new
        {
            site.SuperUser,
            site.SiteSalt,
            // Every page loads its scripts from the CDN address, and the links in e-mails start with the site's address.
            site.CdnBaseUrl,
            site.BaseUrl,
            HomeRoute = site.HomeRoute?.OrderBy(value => value.Key, StringComparer.Ordinal).Select(value => $"{value.Key}={value.Value}").ToArray(),
        });
}
