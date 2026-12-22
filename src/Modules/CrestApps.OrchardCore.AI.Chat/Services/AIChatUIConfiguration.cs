using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.AI.Chat.Services;

/// <summary>
/// Serializes the configuration of a chat surface for <c>ai-chat.js</c> with the AG-UI texts in the user's language: the
/// approval buttons, what a call changes, the tool states, the page context labels, and a friendly name for every tool,
/// so the tool cards show "Delete content item" rather than <c>deleteContent</c>.
/// </summary>
/// <remarks>
/// The configuration is part of the page, so it holds only the titles of tools the visitor or user of the page may be
/// offered: nobody learns the name of a tool they can't use. The chat script shows the name of any other tool as text.
/// </remarks>
public sealed class AIChatUIConfiguration
{
    private readonly AIToolDefinitionOptions _toolDefinitions;
    private readonly IAIToolAccessGate _toolAccessGate;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIChatUIConfiguration"/> class.
    /// </summary>
    /// <param name="toolDefinitions">The registered AI tools.</param>
    /// <param name="toolAccessGate">The access gate, which decides whether a tool may be offered to the user of the page.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor, for the user of the page.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIChatUIConfiguration(
        IOptions<AIToolDefinitionOptions> toolDefinitions,
        IAIToolAccessGate toolAccessGate,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<AIChatUIConfiguration> stringLocalizer)
    {
        _toolDefinitions = toolDefinitions.Value;
        _toolAccessGate = toolAccessGate;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    /// <summary>
    /// Serializes a chat configuration (the <c>data-coreai-chat-config</c> value) with the AG-UI texts.
    /// </summary>
    /// <param name="chatConfig">The chat configuration.</param>
    /// <returns>The JSON.</returns>
    public async Task<string> SerializeChatConfigAsync(object chatConfig)
    {
        var config = ToJsonObject(chatConfig);

        await AddTextsAsync(config);

        return config.ToJsonString(JOptions.CamelCase);
    }

    /// <summary>
    /// Serializes a chat widget configuration (the <c>data-coreai-chat-widget-config</c> value), whose chat
    /// configuration is its <c>chatConfig</c> member, with the AG-UI texts.
    /// </summary>
    /// <param name="widgetConfig">The widget configuration.</param>
    /// <returns>The JSON.</returns>
    public async Task<string> SerializeWidgetConfigAsync(object widgetConfig)
    {
        var config = ToJsonObject(widgetConfig);

        if (config["chatConfig"] is JsonObject chatConfig)
        {
            await AddTextsAsync(chatConfig);
        }

        return config.ToJsonString(JOptions.CamelCase);
    }

    /// <summary>
    /// Adds the AG-UI texts to a chat configuration, keeping the values it already has.
    /// </summary>
    /// <param name="chatConfig">The chat configuration.</param>
    /// <returns>A task that completes when the texts are added.</returns>
    public async Task AddTextsAsync(JsonObject chatConfig)
    {
        ArgumentNullException.ThrowIfNull(chatConfig);

        Set(chatConfig, "aguiThinkingLabel", S["Thinking"]);
        Set(chatConfig, "aguiInputLabel", S["Input"]);
        Set(chatConfig, "aguiResultLabel", S["Result"]);
        Set(chatConfig, "aguiLoadingDetailsLabel", S["Loading details…"]);
        Set(chatConfig, "aguiDetailsFailedLabel", S["The details could not be loaded. Close and open this to try again."]);
        Set(chatConfig, "aguiApprovalPrompt", S["Allow this action?"]);
        Set(chatConfig, "aguiAllowLabel", S["Allow"]);
        Set(chatConfig, "aguiDenyLabel", S["Deny"]);
        Set(chatConfig, "aguiChangesLabel", S["What changes"]);
        Set(chatConfig, "aguiNoChangesLabel", S["No field of this form was changed."]);
        Set(chatConfig, "aguiNotOnPageLabel", S["This is not on the page you have open, so nothing would change."]);
        Set(chatConfig, "aguiNoMatchLabel", S["The page has no field or button that clearly fits this, so nothing would change."]);
        Set(chatConfig, "aguiReadOnlyLabel", S["This field is read-only, so nothing would change."]);
        Set(chatConfig, "aguiCannotFillLabel", S["This field has an editor the chat cannot fill in, so nothing would change."]);
        Set(chatConfig, "aguiMaySubmitLabel", S["The page may submit the whole form as soon as this field changes, with everything listed here."]);
        Set(chatConfig, "aguiChangedAgainLabel", S["The page changed after this was shown. Please check it again."]);
        Set(chatConfig, "aguiOnLabel", S["On"]);
        Set(chatConfig, "aguiOffLabel", S["Off"]);
        Set(chatConfig, "aguiEmptyLabel", S["empty"]);
        Set(chatConfig, "aguiClearHighlightLabel", S["Clear highlight"]);
        Set(chatConfig, "aguiAllowedLabel", S["Allowed"]);
        Set(chatConfig, "aguiDeniedLabel", S["Denied"]);
        Set(chatConfig, "aguiWaitingLabel", S["Waiting for your answer"]);
        Set(chatConfig, "aguiRunningLabel", S["Running"]);
        Set(chatConfig, "aguiSkippedLabel", S["Skipped"]);
        Set(chatConfig, "aguiKeepGoingLabel", S["Keep going"]);
        Set(chatConfig, "aguiCurrentPageLabel", S["Current page"]);
        Set(chatConfig, "aguiSelectedTextLabel", S["Text the user selected on the page"]);

        // After a reply the user left the page during, the hub sends only the newest messages. The chat then offers
        // the earlier ones.
        Set(chatConfig, "earlierMessagesLabel", S["Load earlier messages"]);
        Set(chatConfig, "loadingMessagesLabel", S["Loading messages…"]);
        Set(chatConfig, "loadingEarlierMessagesLabel", S["Loading earlier messages…"]);
        Set(chatConfig, "messagesFailedLabel", S["The messages could not be loaded. Try again"]);

        // The chat script puts the value in place of {0}, so these texts reach it with the placeholder.
        Set(chatConfig, "aguiAgentApprovalPrompt", S["Allow {0} to do this?"]);
        Set(chatConfig, "aguiAgentLabel", S["by {0}"]);
        Set(chatConfig, "aguiSubmitsToLabel", S["The form goes to {0}"]);
        Set(chatConfig, "aguiKeepGoingPrompt", S["I opened {0} pages in a row. Should I keep going?"]);

        if (chatConfig["aguiToolLabels"] is null)
        {
            chatConfig["aguiToolLabels"] = await GetToolLabelsAsync();
        }
    }

    private async Task<JsonObject> GetToolLabelsAsync()
    {
        var labels = new JsonObject
        {
            ["page_get_info"] = S["Reading the page"].Value,
            ["page_read_content"] = S["Reading the page's content"].Value,
            ["page_list_links"] = S["Looking at the page's links"].Value,
            ["page_navigate"] = S["Opening a page"].Value,
            ["page_list_form_fields"] = S["Reading the form"].Value,
            ["page_set_form_field"] = S["Filling in a field"].Value,
            ["page_set_live_field"] = S["Changing a setting"].Value,
            ["page_submit_form"] = S["Submitting the form"].Value,
            ["page_highlight_field"] = S["Highlighting a field"].Value,
            ["page_highlight_element"] = S["Highlighting on the page"].Value,
            ["page_clear_highlights"] = S["Clearing the highlights"].Value,
            ["update_shared_state"] = S["Updating what you share"].Value,
        };

        var caller = AIToolCallerPrincipal.GetCaller(_httpContextAccessor.HttpContext?.User);

        foreach (var (name, tool) in _toolDefinitions.Tools)
        {
            if (!string.IsNullOrWhiteSpace(tool.Title) &&
                !labels.ContainsKey(name) &&
                await _toolAccessGate.CanOfferAsync(AIToolAccessSubject.ForDefinition(tool), caller))
            {
                labels[name] = tool.Title;
            }
        }

        return labels;
    }

    private static void Set(JsonObject config, string name, LocalizedString value)
    {
        if (config[name] is null)
        {
            config[name] = value.Value;
        }
    }

    private static JsonObject ToJsonObject(object value)
    {
        ArgumentNullException.ThrowIfNull(value);

        return JsonSerializer.SerializeToNode(value, JOptions.CamelCase) as JsonObject
            ?? throw new ArgumentException("The configuration must serialize to a JSON object.", nameof(value));
    }
}
