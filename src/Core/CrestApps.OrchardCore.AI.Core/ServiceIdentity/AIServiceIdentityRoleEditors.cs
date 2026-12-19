using System.Security.Claims;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.ModelBinding;

namespace CrestApps.OrchardCore.AI.Core.ServiceIdentity;

/// <summary>
/// The one way the editors of a service identity role show and save it, so every place that lets a role be chosen (AI
/// profiles, templates, workflow tasks, the MCP server and the A2A host) enforces the same rule on save.
/// </summary>
public static class AIServiceIdentityRoleEditors
{
    /// <summary>
    /// Fills the editor.
    /// </summary>
    /// <param name="model">The editor.</param>
    /// <param name="roles">Decides which roles the editor may choose.</param>
    /// <param name="editor">The person editing.</param>
    /// <param name="savedRoleName">The saved role, or <see langword="null"/> for a visitor.</param>
    /// <param name="label">The label of the field.</param>
    /// <param name="hint">The hint of the field.</param>
    /// <param name="visitorText">The text of the visitor choice.</param>
    /// <returns>A task.</returns>
    public static async ValueTask InitializeAsync(
        AIServiceIdentityRoleViewModel model,
        AIServiceIdentityRoles roles,
        ClaimsPrincipal editor,
        string savedRoleName,
        string label,
        string hint,
        string visitorText)
    {
        ArgumentNullException.ThrowIfNull(model);

        model.Label = label;
        model.Hint = hint;

        await model.InitializeAsync(roles, editor, savedRoleName, visitorText);
    }

    /// <summary>
    /// Reads the posted role and returns the role to save. A role the editor may not choose, or a change to a saved role
    /// they may not choose, is refused with a model error and the saved role is kept.
    /// </summary>
    /// <param name="updater">The updater.</param>
    /// <param name="prefix">The prefix of the editor.</param>
    /// <param name="roles">Decides which roles the editor may choose.</param>
    /// <param name="editor">The person editing.</param>
    /// <param name="savedRoleName">The saved role.</param>
    /// <param name="localizer">The localizer of the error.</param>
    /// <returns>The role to save, or <see langword="null"/> for a visitor.</returns>
    public static async Task<string> UpdateAsync(
        IUpdateModel updater,
        string prefix,
        AIServiceIdentityRoles roles,
        ClaimsPrincipal editor,
        string savedRoleName,
        IStringLocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(updater);
        ArgumentNullException.ThrowIfNull(localizer);

        var model = new AIServiceIdentityRoleViewModel();

        await updater.TryUpdateModelAsync(model, prefix);

        var (allowed, roleName) = await model.GetRoleToSaveAsync(roles, editor, savedRoleName);

        if (!allowed)
        {
            updater.ModelState.AddModelError(
                string.IsNullOrEmpty(prefix) ? nameof(model.RoleName) : $"{prefix}.{nameof(model.RoleName)}",
                localizer["You can choose only a role whose every permission you hold. The Administrator role, and a role that holds the site owner permission, can't be chosen."]);
        }

        return roleName;
    }
}
