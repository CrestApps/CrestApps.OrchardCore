using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Handlers;
using CrestApps.OrchardCore.Rates.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Rates.Core.Services;

/// <summary>
/// Stamps work roles, keeps their codes in one form and refuses a role without a code or name, or with the code of
/// another role. The editor and recipes go through it alike.
/// </summary>
internal sealed class WorkRoleHandler : AuditedCatalogEntryHandlerBase<WorkRole>
{
    private readonly WorkRoleStore _store;

    internal readonly IStringLocalizer S;

    public WorkRoleHandler(
        WorkRoleStore store,
        IHttpContextAccessor httpContextAccessor,
        IClock clock,
        IStringLocalizer<WorkRoleHandler> stringLocalizer)
        : base(httpContextAccessor, clock)
    {
        _store = store;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override async Task UpdatingAsync(UpdatingContext<WorkRole> context, CancellationToken cancellationToken = default)
    {
        await base.UpdatingAsync(context, cancellationToken);
        Normalize(context.Model);
    }

    /// <inheritdoc/>
    public override async Task InitializedAsync(InitializedContext<WorkRole> context, CancellationToken cancellationToken = default)
    {
        await base.InitializedAsync(context, cancellationToken);
        Normalize(context.Model);
    }

    /// <inheritdoc/>
    public override async Task ValidatingAsync(ValidatingContext<WorkRole> context, CancellationToken cancellationToken = default)
    {
        var role = context.Model;

        Normalize(role);

        if (string.IsNullOrEmpty(role.Code))
        {
            context.Result.Fail(new ValidationResult(S["Enter a code."], [nameof(WorkRole.Code)]));
        }
        else if (role.Code.Length > WorkRoleCodes.MaxLength)
        {
            context.Result.Fail(new ValidationResult(S["The code can be at most {0} characters.", WorkRoleCodes.MaxLength], [nameof(WorkRole.Code)]));
        }
        else if (await _store.CodeTakenAsync(role.Code, role.ItemId, cancellationToken))
        {
            context.Result.Fail(new ValidationResult(S["Another work role has the code {0}.", role.Code], [nameof(WorkRole.Code)]));
        }

        if (string.IsNullOrEmpty(role.Name))
        {
            context.Result.Fail(new ValidationResult(S["Enter a name."], [nameof(WorkRole.Name)]));
        }
    }

    private static void Normalize(WorkRole role)
    {
        role.Code = WorkRoleCodes.Normalize(role.Code);
        role.Name = role.Name?.Trim();
        role.Description = string.IsNullOrWhiteSpace(role.Description) ? null : role.Description.Trim();
    }
}
