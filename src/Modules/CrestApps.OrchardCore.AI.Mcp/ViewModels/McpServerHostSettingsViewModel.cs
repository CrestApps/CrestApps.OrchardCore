using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.AI.Mcp.ViewModels;

/// <summary>
/// The editor of the hosts, origins and OpenID audience of the MCP server.
/// </summary>
public class McpServerHostSettingsViewModel
{
    /// <summary>
    /// Gets or sets the allowed host names, one per line.
    /// </summary>
    public string AllowedHosts { get; set; }

    /// <summary>
    /// Gets or sets the allowed browser origins, one per line.
    /// </summary>
    public string AllowedOrigins { get; set; }

    /// <summary>
    /// Gets or sets the audience an OpenID token must carry.
    /// </summary>
    public string OpenIdAudience { get; set; }

    /// <summary>
    /// Gets or sets the issuer published in the protected resource metadata.
    /// </summary>
    public string OpenIdAuthorizationServer { get; set; }

    /// <summary>
    /// Gets or sets the scopes MCP clients ask for, one per line.
    /// </summary>
    public string OpenIdScopes { get; set; }

    /// <summary>
    /// Gets or sets the audience used when none is entered: the MCP server's own URL.
    /// </summary>
    [BindNever]
    public string DefaultAudience { get; set; }

    /// <summary>
    /// Gets or sets the URL of the protected resource metadata.
    /// </summary>
    [BindNever]
    public string MetadataUrl { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the server refuses every OpenID token, because nothing says which ones were
    /// issued for it.
    /// </summary>
    [BindNever]
    public bool RefusesEveryToken { get; set; }
}

/// <summary>
/// The editor of the prompts and resources the MCP server exposes.
/// </summary>
public class McpServerCapabilitiesViewModel
{
    /// <summary>
    /// Gets or sets a value indicating whether every prompt is exposed.
    /// </summary>
    public bool ExposeAllPrompts { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether every resource is exposed.
    /// </summary>
    public bool ExposeAllResources { get; set; }

    /// <summary>
    /// Gets or sets the names of the ticked prompts.
    /// </summary>
    public string[] SelectedPrompts { get; set; } = [];

    /// <summary>
    /// Gets or sets the ids of the ticked resources.
    /// </summary>
    public string[] SelectedResources { get; set; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether the editor may expose every prompt or resource.
    /// </summary>
    [BindNever]
    public bool CanExposeAll { get; set; }

    /// <summary>
    /// Gets or sets the prompts that can be ticked.
    /// </summary>
    [BindNever]
    public IList<McpServerCapabilityEntry> Prompts { get; set; } = [];

    /// <summary>
    /// Gets or sets the resources that can be ticked.
    /// </summary>
    [BindNever]
    public IList<McpServerCapabilityEntry> Resources { get; set; } = [];
}

/// <summary>
/// A prompt or resource in the MCP server's picker.
/// </summary>
public sealed class McpServerCapabilityEntry
{
    /// <summary>
    /// Gets or sets the value saved when it is ticked: a prompt's name or a resource's id.
    /// </summary>
    public string Value { get; set; }

    /// <summary>
    /// Gets or sets the text shown.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets the text under the title.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether it is ticked.
    /// </summary>
    public bool IsSelected { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the name was set by code or a recipe and is not in the catalog: it is kept
    /// as it is and can't be changed here.
    /// </summary>
    public bool IsUnavailable { get; set; }
}
