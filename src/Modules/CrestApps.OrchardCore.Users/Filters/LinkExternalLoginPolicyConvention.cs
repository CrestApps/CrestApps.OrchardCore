using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationModels;

namespace CrestApps.OrchardCore.Users.Filters;

/// <summary>
/// Puts <see cref="LinkExternalLoginPolicyFilter"/> on Orchard Core's action that links an external login to an existing
/// account, and on no other.
/// </summary>
public sealed class LinkExternalLoginPolicyConvention : IActionModelConvention
{
    // Matched by name: a module doesn't use the types of another module's assembly.
    private const string ControllerFullName = "OrchardCore.Users.Controllers.ExternalAuthenticationsController";
    private const string ActionMethodName = "LinkExternalLogin";

    /// <inheritdoc/>
    public void Apply(ActionModel action)
    {
        ArgumentNullException.ThrowIfNull(action);

        if (string.Equals(action.ActionMethod.Name, ActionMethodName, StringComparison.Ordinal) &&
            string.Equals(action.Controller.ControllerType.FullName, ControllerFullName, StringComparison.Ordinal))
        {
            action.Filters.Add(new TypeFilterAttribute(typeof(LinkExternalLoginPolicyFilter)));
        }
    }
}
