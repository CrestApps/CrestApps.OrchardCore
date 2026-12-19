using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core.ServiceIdentity;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.AI.Chat.Drivers;

/// <summary>
/// Edits who the post-session tasks of an AI profile run as: a visitor, the default, or a role the editor may choose.
/// </summary>
public sealed class AIProfilePostSessionIdentityDisplayDriver : DisplayDriver<AIProfile>
{
    private static readonly LocalizationSource _dataProcessingAndMetricsSource = LocalizationSource.Create<AIProfilePostSessionIdentityDisplayDriver>("Data processing and metrics");
    private static readonly LocalizationSource _postSessionProcessingSource = LocalizationSource.Create<AIProfilePostSessionIdentityDisplayDriver>("Post-session processing");

    private readonly AIServiceIdentityRoles _roles;
    private readonly AIServiceIdentityWorkSnapshots _snapshots;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfilePostSessionIdentityDisplayDriver"/> class.
    /// </summary>
    /// <param name="roles">Decides which roles the editor may choose.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIProfilePostSessionIdentityDisplayDriver(
        AIServiceIdentityRoles roles,
        AIServiceIdentityWorkSnapshots snapshots,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<AIProfilePostSessionIdentityDisplayDriver> stringLocalizer)
    {
        _roles = roles;
        _snapshots = snapshots;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(AIProfile profile, BuildEditorContext context)
    {
        return Initialize<AIServiceIdentityRoleViewModel>("AIServiceIdentityRole_Edit", model => AIServiceIdentityRoleEditors.InitializeAsync(
            model,
            _roles,
            _httpContextAccessor.HttpContext?.User,
            profile.GetSettings<AIServiceIdentitySettings>()?.RoleName,
            S["Run post-session tasks as"],
            S["Post-session tasks read what the customer wrote, so they run as a visitor unless you choose a role. Give the role only what the tasks need, such as sending notifications or e-mails with AI tools. You can choose only a role whose every permission you hold; the Administrator role is never offered."],
            S["Visitor (default)"],
            context.IsNew))
            .Location(l => l.Zone("Content", "10.5").Tab(_dataProcessingAndMetricsSource, "10").Card(_postSessionProcessingSource, "10"));
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(AIProfile profile, UpdateEditorContext context)
    {
        // A new profile's role may come from its template: it counts as the editor's own choice.
        var saved = context.IsNew ? null : profile.GetSettings<AIServiceIdentitySettings>()?.RoleName;
        var workChanged = _snapshots.HasChanged(profile, AIServiceIdentityWork.GetPostSessionWork(profile));
        var roleName = await AIServiceIdentityRoleEditors.UpdateAsync(context.Updater, Prefix, _roles, _httpContextAccessor.HttpContext?.User, saved, S, workChanged);

        profile.AlterSettings<AIServiceIdentitySettings>(settings => settings.RoleName = roleName);

        return Edit(profile, context);
    }
}

/// <summary>
/// Edits who the post-session tasks of profiles made from an AI profile template run as.
/// </summary>
public sealed class AIProfileTemplatePostSessionIdentityDisplayDriver : DisplayDriver<AIProfileTemplate>
{
    private static readonly LocalizationSource _dataProcessingAndMetricsSource = LocalizationSource.Create<AIProfileTemplatePostSessionIdentityDisplayDriver>("Data processing and metrics");
    private static readonly LocalizationSource _postSessionProcessingSource = LocalizationSource.Create<AIProfileTemplatePostSessionIdentityDisplayDriver>("Post-session processing");

    private readonly AIServiceIdentityRoles _roles;
    private readonly AIServiceIdentityWorkSnapshots _snapshots;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfileTemplatePostSessionIdentityDisplayDriver"/> class.
    /// </summary>
    /// <param name="roles">Decides which roles the editor may choose.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIProfileTemplatePostSessionIdentityDisplayDriver(
        AIServiceIdentityRoles roles,
        AIServiceIdentityWorkSnapshots snapshots,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<AIProfileTemplatePostSessionIdentityDisplayDriver> stringLocalizer)
    {
        _roles = roles;
        _snapshots = snapshots;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(AIProfileTemplate template, BuildEditorContext context)
    {
        return Initialize<AIServiceIdentityRoleViewModel>("AIServiceIdentityRole_Edit", model => AIServiceIdentityRoleEditors.InitializeAsync(
            model,
            _roles,
            _httpContextAccessor.HttpContext?.User,
            template.GetOrCreate<AIServiceIdentitySettings>().RoleName,
            S["Run post-session tasks as"],
            S["Post-session tasks read what the customer wrote, so they run as a visitor unless you choose a role. Give the role only what the tasks need, such as sending notifications or e-mails with AI tools. You can choose only a role whose every permission you hold; the Administrator role is never offered."],
            S["Visitor (default)"],
            context.IsNew))
            .Location(l => l.Zone("Content", "10.5").Tab(_dataProcessingAndMetricsSource, "10").Card(_postSessionProcessingSource, "10"))
            .RenderWhen(() => Task.FromResult(template.Source == AITemplateSources.Profile));
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(AIProfileTemplate template, UpdateEditorContext context)
    {
        if (template.Source != AITemplateSources.Profile)
        {
            return null;
        }

        var saved = context.IsNew ? null : template.GetOrCreate<AIServiceIdentitySettings>().RoleName;
        var workChanged = _snapshots.HasChanged(template, AIServiceIdentityWork.GetPostSessionWork(template));
        var roleName = await AIServiceIdentityRoleEditors.UpdateAsync(context.Updater, Prefix, _roles, _httpContextAccessor.HttpContext?.User, saved, S, workChanged);

        template.Put(new AIServiceIdentitySettings { RoleName = roleName });

        return Edit(template, context);
    }
}

/// <summary>
/// Remembers a profile's post-session work before the editors change it. It is registered before every other profile
/// driver, so <see cref="AIProfilePostSessionIdentityDisplayDriver"/>, registered after them, sees what changed.
/// </summary>
public sealed class AIProfilePostSessionWorkSnapshotDisplayDriver : DisplayDriver<AIProfile>
{
    private readonly AIServiceIdentityWorkSnapshots _snapshots;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfilePostSessionWorkSnapshotDisplayDriver"/> class.
    /// </summary>
    /// <param name="snapshots">The work remembered in this request.</param>
    public AIProfilePostSessionWorkSnapshotDisplayDriver(AIServiceIdentityWorkSnapshots snapshots)
    {
        _snapshots = snapshots;
    }

    /// <inheritdoc/>
    public override Task<IDisplayResult> UpdateAsync(AIProfile profile, UpdateEditorContext context)
    {
        _snapshots.Remember(profile, AIServiceIdentityWork.GetPostSessionWork(profile));

        return Task.FromResult<IDisplayResult>(null);
    }
}

/// <summary>
/// Remembers a template's post-session work before the editors change it.
/// </summary>
public sealed class AIProfileTemplatePostSessionWorkSnapshotDisplayDriver : DisplayDriver<AIProfileTemplate>
{
    private readonly AIServiceIdentityWorkSnapshots _snapshots;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfileTemplatePostSessionWorkSnapshotDisplayDriver"/> class.
    /// </summary>
    /// <param name="snapshots">The work remembered in this request.</param>
    public AIProfileTemplatePostSessionWorkSnapshotDisplayDriver(AIServiceIdentityWorkSnapshots snapshots)
    {
        _snapshots = snapshots;
    }

    /// <inheritdoc/>
    public override Task<IDisplayResult> UpdateAsync(AIProfileTemplate template, UpdateEditorContext context)
    {
        _snapshots.Remember(template, AIServiceIdentityWork.GetPostSessionWork(template));

        return Task.FromResult<IDisplayResult>(null);
    }
}
