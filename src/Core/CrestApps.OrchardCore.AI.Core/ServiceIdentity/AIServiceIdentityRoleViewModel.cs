using System.Security.Claims;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.AI.Core.ServiceIdentity;

/// <summary>
/// The editor of the role work without a person acts as: the post-session tasks of a profile or a template, the AI tools
/// of a workflow task, or a settings key.
/// </summary>
public class AIServiceIdentityRoleViewModel
{
    /// <summary>
    /// Gets or sets the chosen role, or an empty value for a visitor.
    /// </summary>
    public string RoleName { get; set; }

    /// <summary>
    /// Gets or sets the label of the field.
    /// </summary>
    [BindNever]
    public string Label { get; set; }

    /// <summary>
    /// Gets or sets the hint under the field.
    /// </summary>
    [BindNever]
    public string Hint { get; set; }

    /// <summary>
    /// Gets or sets the choices: a visitor, then the roles the editor may choose, and the saved role when the editor may
    /// not choose it.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> Roles { get; set; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether the saved role is one the editor may not choose, so they can't change it.
    /// </summary>
    [BindNever]
    public bool IsLocked { get; set; }

    /// <summary>
    /// Fills the choices for an editor.
    /// </summary>
    /// <param name="roles">Decides which roles the editor may choose.</param>
    /// <param name="editor">The editor.</param>
    /// <param name="savedRoleName">The saved role, or <see langword="null"/> for a visitor.</param>
    /// <param name="visitorText">The text of the visitor choice.</param>
    /// <returns>A task.</returns>
    public async Task InitializeAsync(AIServiceIdentityRoles roles, ClaimsPrincipal editor, string savedRoleName, string visitorText)
    {
        ArgumentNullException.ThrowIfNull(roles);

        RoleName = savedRoleName;
        Roles = [new SelectListItem(visitorText, string.Empty, string.IsNullOrEmpty(savedRoleName))];

        foreach (var role in await roles.GetChoosableRolesAsync(editor))
        {
            Roles.Add(new SelectListItem(role, role, string.Equals(role, savedRoleName, StringComparison.OrdinalIgnoreCase)));
        }

        if (!string.IsNullOrEmpty(savedRoleName) && !Roles.Any(item => string.Equals(item.Value, savedRoleName, StringComparison.OrdinalIgnoreCase)))
        {
            // Set by someone with more access: shown, kept, and not changeable here.
            Roles.Add(new SelectListItem(savedRoleName, savedRoleName, selected: true));
            IsLocked = true;
        }
    }

    /// <summary>
    /// Gets the role to save from what was posted: the posted role when the editor may choose it, the saved role when
    /// nothing changed, otherwise nothing (the caller reports the error and keeps the saved role).
    /// </summary>
    /// <param name="roles">Decides which roles the editor may choose.</param>
    /// <param name="editor">The editor.</param>
    /// <param name="savedRoleName">The saved role.</param>
    /// <returns>Whether the posted role is allowed, and the role to save.</returns>
    public async Task<(bool Allowed, string RoleName)> GetRoleToSaveAsync(AIServiceIdentityRoles roles, ClaimsPrincipal editor, string savedRoleName)
    {
        ArgumentNullException.ThrowIfNull(roles);

        var posted = string.IsNullOrWhiteSpace(RoleName) ? null : RoleName.Trim();

        if (string.Equals(posted, savedRoleName, StringComparison.OrdinalIgnoreCase))
        {
            return (true, savedRoleName);
        }

        // Changing a role the editor may not choose is refused too: only someone who holds its permissions changes it,
        // unless the role can't be used any more.
        var mayLeave = !string.IsNullOrEmpty(savedRoleName) && !await roles.IsUsableAsync(savedRoleName) ||
            await roles.CanChooseAsync(editor, savedRoleName);

        if (!mayLeave || !await roles.CanChooseAsync(editor, posted))
        {
            return (false, savedRoleName);
        }

        return (true, posted);
    }
}
