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
    /// Fills the roles the editor may choose. A saved role the editor may not choose is listed too, as chosen by someone
    /// with more access; the editor may keep it or change it to a role they may choose. On a new record, such a role (from
    /// a template) is not offered and the record starts on the visitor.
    /// </summary>
    /// <param name="roles">The roles.</param>
    /// <param name="editor">The person editing.</param>
    /// <param name="savedRoleName">The saved role, or <see langword="null"/> for the visitor.</param>
    /// <param name="visitorText">The text of the visitor entry.</param>
    /// <param name="isNew">Whether the record is new.</param>
    /// <returns>A task.</returns>
    public async Task InitializeAsync(AIServiceIdentityRoles roles, ClaimsPrincipal editor, string savedRoleName, string visitorText, bool isNew = false)
    {
        ArgumentNullException.ThrowIfNull(roles);

        if (isNew && !await roles.CanChooseAsync(editor, savedRoleName))
        {
            savedRoleName = null;
        }

        RoleName = savedRoleName;
        Roles = [new SelectListItem(visitorText, string.Empty, string.IsNullOrEmpty(savedRoleName))];

        foreach (var role in await roles.GetChoosableRolesAsync(editor))
        {
            Roles.Add(new SelectListItem(role, role, string.Equals(role, savedRoleName, StringComparison.OrdinalIgnoreCase)));
        }

        if (!string.IsNullOrEmpty(savedRoleName) && !Roles.Any(item => string.Equals(item.Value, savedRoleName, StringComparison.OrdinalIgnoreCase)))
        {
            // Set by someone with more access: kept unless the editor picks another entry.
            Roles.Add(new SelectListItem(savedRoleName, savedRoleName, selected: true));
            IsLocked = true;
        }
    }

    /// <summary>
    /// Gets the role to save, by <see cref="AIServiceIdentityRoleRules"/>.
    /// </summary>
    /// <param name="roles">The roles.</param>
    /// <param name="editor">The person editing.</param>
    /// <param name="savedRoleName">The saved role; <see langword="null"/> for a new record.</param>
    /// <param name="workChanged">Whether the editor changed the work that runs as the role.</param>
    /// <returns>The decision.</returns>
    public Task<AIServiceIdentityRoleDecision> GetRoleToSaveAsync(AIServiceIdentityRoles roles, ClaimsPrincipal editor, string savedRoleName, bool workChanged = false)
        => AIServiceIdentityRoleRules.DecideAsync(roles, editor, savedRoleName, RoleName, workChanged);
}
