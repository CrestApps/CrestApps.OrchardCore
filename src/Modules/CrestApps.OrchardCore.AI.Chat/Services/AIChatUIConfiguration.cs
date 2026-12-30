using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Core.Services;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.AI.Chat.Services;

/// <summary>
/// Serializes the configuration of a chat surface for <c>ai-chat.js</c> with the AG-UI texts in the user's language: the
/// approval prompt, the tool cards, and a friendly name for every page tool. The page names no other tool; the chat hub
/// sends the title of one with its call, when the caller may use it. A chat that uploads or removes session documents also gets
/// the request's antiforgery token, which the package's document endpoints require, except in a frame on another site,
/// where it offers no session documents. It also names the hosts, besides the site, whose images an answer may show:
/// the image sources and the media CDN of <see cref="ChatImageContentSecurityPolicyOptions"/>.
/// </summary>
public sealed class AIChatUIConfiguration
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAntiforgery _antiforgery;
    private readonly ChatImageContentSecurityPolicy _imagePolicy;
    private readonly ChatQueueTexts _queueTexts;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIChatUIConfiguration"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="antiforgery">The antiforgery service.</param>
    /// <param name="imagePolicy">The image policy, which names the hosts whose images an answer may show.</param>
    /// <param name="queueTexts">The texts of the message queue and of a stopped answer.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIChatUIConfiguration(
        IHttpContextAccessor httpContextAccessor,
        IAntiforgery antiforgery,
        ChatImageContentSecurityPolicy imagePolicy,
        ChatQueueTexts queueTexts,
        IStringLocalizer<AIChatUIConfiguration> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _antiforgery = antiforgery;
        _imagePolicy = imagePolicy;
        _queueTexts = queueTexts;
        S = stringLocalizer;
    }

    /// <summary>
    /// Serializes a chat configuration (the <c>data-coreai-chat-config</c> value) with the AG-UI texts.
    /// </summary>
    /// <param name="chatConfig">The chat configuration.</param>
    /// <returns>The JSON.</returns>
    public string SerializeChatConfig(object chatConfig)
    {
        var config = ToJsonObject(chatConfig);

        AddTexts(config);
        AddAllowedImageHosts(config);
        AddAntiforgeryToken(config);

        return config.ToJsonString(JOptions.CamelCase);
    }

    /// <summary>
    /// Serializes a chat widget configuration (the <c>data-coreai-chat-widget-config</c> value), whose chat
    /// configuration is its <c>chatConfig</c> member, with the AG-UI texts.
    /// </summary>
    /// <param name="widgetConfig">The widget configuration.</param>
    /// <returns>The JSON.</returns>
    public string SerializeWidgetConfig(object widgetConfig)
    {
        var config = ToJsonObject(widgetConfig);

        if (config["chatConfig"] is JsonObject chatConfig)
        {
            AddTexts(chatConfig);
            AddAllowedImageHosts(chatConfig);
            AddAntiforgeryToken(chatConfig);
        }

        return config.ToJsonString(JOptions.CamelCase);
    }

    /// <summary>
    /// Adds the AG-UI texts to a chat configuration, keeping the values it already has.
    /// </summary>
    /// <param name="chatConfig">The chat configuration.</param>
    public void AddTexts(JsonObject chatConfig)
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
        Set(chatConfig, "aguiStoppedLabel", S["Stopped"]);
        Set(chatConfig, "aguiFailedLabel", S["Failed"]);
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
            chatConfig["aguiToolLabels"] = GetToolLabels();
        }

        // The cards of the messages sent while the AI is still answering, and the line under a stopped answer.
        _queueTexts.AddTo(chatConfig);
    }

    /// <summary>
    /// Names the hosts, besides the site, whose images an answer may show. The chat scripts show any other image as a
    /// link, so an image the model writes can't carry the conversation to another server; the site lists the hosts it
    /// trusts, such as a map tile server, under <c>CrestApps_AI:Chat:ContentSecurityPolicy:ImageSources</c>, and its media
    /// CDN, where generated images are kept, is added for it.
    /// </summary>
    /// <param name="chatConfig">The chat configuration.</param>
    private void AddAllowedImageHosts(JsonObject chatConfig)
    {
        if (chatConfig["allowedImageHosts"] is not null || _imagePolicy is null || _imagePolicy.AllowedImageHosts.Count == 0)
        {
            return;
        }

        chatConfig["allowedImageHosts"] = new JsonArray(_imagePolicy.AllowedImageHosts.Select(host => (JsonNode)host).ToArray());
    }

    /// <summary>
    /// Adds the request's antiforgery token to a chat that posts to the session document endpoints. The scripts send it
    /// as the <c>RequestVerificationToken</c> header; without it the endpoints answer 400 to a signed-in user or a
    /// visitor holding the visitor cookie.
    /// </summary>
    /// <remarks>
    /// A page loaded in a frame on another site gets no token, and its chat offers no session documents. The browser
    /// never stores the antiforgery cookie there, because it is <c>SameSite=Strict</c>, so every upload would be refused;
    /// and issuing the token adds <c>X-Frame-Options: SAMEORIGIN</c> to the page, which keeps the frame from showing it.
    /// </remarks>
    /// <param name="chatConfig">The chat configuration.</param>
    private void AddAntiforgeryToken(JsonObject chatConfig)
    {
        if (chatConfig["antiforgeryToken"] is not null ||
            (chatConfig["uploadDocumentUrl"] is null && chatConfig["removeDocumentUrl"] is null))
        {
            return;
        }

        var httpContext = _httpContextAccessor.HttpContext;

        if (httpContext is null)
        {
            return;
        }

        if (IsCrossSiteFrame(httpContext.Request))
        {
            chatConfig["sessionDocumentsEnabled"] = false;
            chatConfig.Remove("uploadDocumentUrl");
            chatConfig.Remove("removeDocumentUrl");

            // The page now varies with the fetch metadata. The token marks the other variant no-store; this one is
            // marked the same, so a shared cache keyed on the URL can't serve it to visitors of the site itself.
            httpContext.Response.Headers.CacheControl = "no-cache, no-store";
            httpContext.Response.Headers.Pragma = "no-cache";

            return;
        }

        chatConfig["antiforgeryToken"] = _antiforgery.GetAndStoreTokens(httpContext).RequestToken;
    }

    // The fetch metadata a browser sends with a page it loads into a frame of a page on another site.
    private static bool IsCrossSiteFrame(HttpRequest request)
        => string.Equals(request.Headers["Sec-Fetch-Site"], "cross-site", StringComparison.OrdinalIgnoreCase) &&
            (string.Equals(request.Headers["Sec-Fetch-Dest"], "iframe", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(request.Headers["Sec-Fetch-Dest"], "frame", StringComparison.OrdinalIgnoreCase));

    private JsonObject GetToolLabels()
    {
        return new JsonObject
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
