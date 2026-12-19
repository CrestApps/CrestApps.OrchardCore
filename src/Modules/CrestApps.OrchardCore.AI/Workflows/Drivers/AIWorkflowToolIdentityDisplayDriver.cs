using CrestApps.OrchardCore.AI.Core.ServiceIdentity;
using CrestApps.OrchardCore.AI.Core.Workflows;
using CrestApps.OrchardCore.AI.Workflows.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Workflows.Activities;

namespace CrestApps.OrchardCore.AI.Workflows.Drivers;

/// <summary>
/// Edits who the AI tools of the "AI completion using profile" workflow task run as.
/// </summary>
public sealed class AICompletionFromProfileToolIdentityDisplayDriver : DisplayDriver<IActivity, AICompletionFromProfileTask>
{
    private static readonly LocalizationSource _profileSource = LocalizationSource.Create<AICompletionFromProfileToolIdentityDisplayDriver>("Profile");

    private readonly AIServiceIdentityRoles _roles;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AICompletionFromProfileToolIdentityDisplayDriver"/> class.
    /// </summary>
    /// <param name="roles">Decides which roles the editor may choose.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AICompletionFromProfileToolIdentityDisplayDriver(
        AIServiceIdentityRoles roles,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<AICompletionFromProfileToolIdentityDisplayDriver> stringLocalizer)
    {
        _roles = roles;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(AICompletionFromProfileTask activity, BuildEditorContext context)
        => Initialize<AIServiceIdentityRoleViewModel>("AIServiceIdentityRole_Edit", model => AIWorkflowToolIdentityEditor.InitializeAsync(model, activity.RunToolsAsRoleName, _roles, _httpContextAccessor, S))
            .Location(l => l.Zone("Content", "1.5").Card(_profileSource, "10"));

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(AICompletionFromProfileTask activity, UpdateEditorContext context)
    {
        activity.RunToolsAsRoleName = await AIServiceIdentityRoleEditors.UpdateAsync(context.Updater, Prefix, _roles, _httpContextAccessor.HttpContext?.User, activity.RunToolsAsRoleName, S);

        return Edit(activity, context);
    }
}

/// <summary>
/// Edits who the AI tools of the "AI completion using direct config" workflow task run as.
/// </summary>
public sealed class AICompletionWithConfigToolIdentityDisplayDriver : DisplayDriver<IActivity, AICompletionWithConfigTask>
{
    private static readonly LocalizationSource _contentSource = LocalizationSource.Create<AICompletionWithConfigToolIdentityDisplayDriver>("Content");
    private static readonly LocalizationSource _promptSource = LocalizationSource.Create<AICompletionWithConfigToolIdentityDisplayDriver>("Prompt");

    private readonly AIServiceIdentityRoles _roles;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AICompletionWithConfigToolIdentityDisplayDriver"/> class.
    /// </summary>
    /// <param name="roles">Decides which roles the editor may choose.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AICompletionWithConfigToolIdentityDisplayDriver(
        AIServiceIdentityRoles roles,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<AICompletionWithConfigToolIdentityDisplayDriver> stringLocalizer)
    {
        _roles = roles;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(AICompletionWithConfigTask activity, BuildEditorContext context)
        => Initialize<AIServiceIdentityRoleViewModel>("AIServiceIdentityRole_Edit", model => AIWorkflowToolIdentityEditor.InitializeAsync(model, activity.RunToolsAsRoleName, _roles, _httpContextAccessor, S))
            .Location(l => l.Zone("Content", "1.5").Tab(_contentSource, "1").Card(_promptSource, "10"));

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(AICompletionWithConfigTask activity, UpdateEditorContext context)
    {
        activity.RunToolsAsRoleName = await AIServiceIdentityRoleEditors.UpdateAsync(context.Updater, Prefix, _roles, _httpContextAccessor.HttpContext?.User, activity.RunToolsAsRoleName, S);

        return Edit(activity, context);
    }
}

internal static class AIWorkflowToolIdentityEditor
{
    public static ValueTask InitializeAsync(AIServiceIdentityRoleViewModel model, string roleName, AIServiceIdentityRoles roles, IHttpContextAccessor httpContextAccessor, IStringLocalizer localizer)
        => AIServiceIdentityRoleEditors.InitializeAsync(
            model,
            roles,
            httpContextAccessor.HttpContext?.User,
            roleName,
            localizer["Run AI tools as"],
            localizer["The AI tools of this task run as a visitor unless you choose a role, never as whoever triggered the workflow. Give the role only what the task needs, such as sending notifications or e-mails. You can choose only a role whose every permission you hold; the Administrator role is never offered."],
            localizer["Visitor (default)"]);
}
