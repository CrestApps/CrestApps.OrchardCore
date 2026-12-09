using CrestApps.OrchardCore.Learning.Lti.Core.Services;
using CrestApps.OrchardCore.Learning.Lti.Models;
using CrestApps.OrchardCore.Learning.Lti.ViewModels;

namespace CrestApps.OrchardCore.Learning.Lti.Services;

/// <summary>
/// Writes an external tool as its editor does, for the editor and the external tool AI tools alike: the tool's fields,
/// and its OpenID application's redirect URIs and key set, which the tool's handler checks and
/// <see cref="ExternalToolClients"/> writes once the tool is saved.
/// </summary>
public sealed class ExternalToolEditor
{
    private readonly IExternalToolManager _manager;
    private readonly ExternalToolClients _clients;

    /// <summary>
    /// Initializes a new instance of the <see cref="ExternalToolEditor"/> class.
    /// </summary>
    public ExternalToolEditor(IExternalToolManager manager, ExternalToolClients clients)
    {
        _manager = manager;
        _clients = clients;
    }

    /// <summary>
    /// Writes the editor's values to a tool and keeps its OpenID application's redirect URIs and key set for the save.
    /// </summary>
    /// <param name="tool">The tool.</param>
    /// <param name="model">The values.</param>
    /// <param name="clients">The tools' OpenID applications.</param>
    public static void Apply(ExternalTool tool, ExternalToolViewModel model, ExternalToolClients clients)
    {
        ArgumentNullException.ThrowIfNull(tool);
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(clients);

        tool.Name = Clean(model.Name);
        tool.Description = model.Description?.Trim();
        tool.ClientId = Clean(model.ClientId);
        tool.DeploymentId = Clean(model.DeploymentId);
        tool.LoginInitiationUrl = Clean(model.LoginInitiationUrl);
        tool.TargetLinkUri = Clean(model.TargetLinkUri);
        tool.DeepLinkingUrl = Clean(model.DeepLinkingUrl);
        tool.JwksUrl = Clean(model.JwksUrl);
        tool.CustomParameters = model.CustomParameters?.Trim();
        tool.PrivacyLevel = Enum.IsDefined(model.PrivacyLevel) ? model.PrivacyLevel : LtiPrivacyLevel.Anonymous;
        tool.AllowNamesAndRoles = model.AllowNamesAndRoles;
        tool.AllowGrades = model.AllowGrades;
        tool.Enabled = model.Enabled;

        var redirectUris = (model.RedirectUris ?? string.Empty)
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        // The redirect URIs and the key set belong to the tool's OpenID application, which a recipe carries with the
        // OpenID applications step; the tool's handler checks them when the tool is saved.
        clients.SetPending(tool, redirectUris, model.KeySet);
    }

    /// <summary>
    /// Reads a tool's values as the editor shows them, with its OpenID application's redirect URIs (one a line) and,
    /// without a JWKS URL, its pasted key set (public keys).
    /// </summary>
    /// <param name="tool">The tool.</param>
    /// <param name="clients">The tools' OpenID applications.</param>
    /// <returns>The values.</returns>
    public static async Task<ExternalToolViewModel> ReadAsync(ExternalTool tool, ExternalToolClients clients)
    {
        ArgumentNullException.ThrowIfNull(tool);
        ArgumentNullException.ThrowIfNull(clients);

        var (redirectUris, keySet) = await clients.ReadAsync(tool.ClientId);

        return new ExternalToolViewModel
        {
            Name = tool.Name,
            Description = tool.Description,
            ClientId = tool.ClientId,
            DeploymentId = tool.DeploymentId,
            LoginInitiationUrl = tool.LoginInitiationUrl,
            TargetLinkUri = tool.TargetLinkUri,
            DeepLinkingUrl = tool.DeepLinkingUrl,
            JwksUrl = tool.JwksUrl,
            KeySet = string.IsNullOrWhiteSpace(tool.JwksUrl) ? keySet : null,
            RedirectUris = string.Join(Environment.NewLine, redirectUris),
            CustomParameters = tool.CustomParameters,
            PrivacyLevel = tool.PrivacyLevel,
            AllowNamesAndRoles = tool.AllowNamesAndRoles,
            AllowGrades = tool.AllowGrades,
            Enabled = tool.Enabled,
        };
    }

    /// <summary>
    /// Checks and saves a tool, then writes its OpenID application, as the External tools page's save does.
    /// </summary>
    /// <param name="tool">The tool, with <see cref="Apply"/> done.</param>
    /// <param name="isNew">Whether the tool is new.</param>
    /// <returns>The validation errors, none when saved, and the error of the OpenID application when only it failed.</returns>
    public async Task<(IReadOnlyList<string> Errors, string ClientError)> SaveAsync(ExternalTool tool, bool isNew)
    {
        ArgumentNullException.ThrowIfNull(tool);

        var validation = await _manager.ValidateAsync(tool);

        if (!validation.Succeeded)
        {
            return (validation.Errors.Select(error => error.ErrorMessage).ToArray(), null);
        }

        if (isNew)
        {
            await _manager.CreateAsync(tool);
        }
        else
        {
            await _manager.UpdateAsync(tool);
        }

        try
        {
            await _clients.SyncAsync(tool);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return ([], exception.Message);
        }

        return ([], null);
    }

    private static string Clean(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
