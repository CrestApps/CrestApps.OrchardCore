using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Skills.AI.Access;

/// <summary>
/// Checks who may change somebody's skills and certificates: whoever may assign skills, for the people the module that owns the
/// person lets them manage. Staff asks for its staff scope there, and any user account is fine.
/// </summary>
internal sealed class ChangeSkillSubjectPolicy : AIToolPermissionPolicy
{
    private readonly ICertificationRecordService _recordService;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChangeSkillSubjectPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="recordService">The certificates.</param>
    public ChangeSkillSubjectPolicy(
        IAuthorizationService authorizationService,
        ICertificationRecordService recordService)
        : base(authorizationService)
    {
        _recordService = recordService;
    }

    /// <inheritdoc/>
    public override Permission Permission => SkillsPermissions.AssignSkills;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!await AuthorizationService.AuthorizeAsync(context.User, Permission))
        {
            return AIToolAccessDecision.Refuse();
        }

        var subject = await FindSubjectAsync(context, cancellationToken);
        var provider = subject.IsEmpty
            ? null
            : context.Services.GetServices<ISkillSubjectProvider>().FirstOrDefault(item => item.Kind == subject.Kind);

        return provider is not null && await provider.CanManageAsync(context.User, subject.Id, cancellationToken)
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse(GetRefusal(context));
    }

    // A certificate belongs to the person it was recorded for. The tools refuse an argument they don't declare, and a call
    // that names both a certificate and a person.
    private async Task<SkillSubject> FindSubjectAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        if (SkillsAIToolBase.ReadString(context.Arguments, "certificateId") is { } certificateId)
        {
            return (await _recordService.FindByIdAsync(certificateId, cancellationToken))?.Subject ?? default;
        }

        return SkillsAIToolBase.ReadString(context.Arguments, "subjectKind") is { } kind
            ? new SkillSubject(SkillSubjectKind.Parse(kind), SkillsAIToolBase.ReadString(context.Arguments, "subjectId"))
            : default;
    }

    private static string GetRefusal(AIToolAccessContext context)
    {
        return context.ToolName switch
        {
            SaveSkillAssignmentTool.TheName => "Nothing was saved: the current user manages no such person. Give the subjectKind (User or Staff) and the subjectId of somebody whose skills they may change.",
            SaveCertificateTool.TheName => "Nothing was saved: the current user manages nobody with such a certificate. Use listCertificates to find the certificateId, or give the subjectKind (User or Staff) and the subjectId of somebody they manage for a new one.",
            _ => "Nothing was changed: the current user manages nobody with such a certificate. Use listCertificates to find the certificateId.",
        };
    }
}
