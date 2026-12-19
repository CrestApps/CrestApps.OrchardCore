using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using OrchardCore.Security.Services;

namespace CrestApps.OrchardCore.Users.AccessReview;

/// <summary>
/// One row per permission each role grants, and one row for a role that grants every permission (the administrator
/// role), so a reviewer sees what each role lets its users do. Permissions that imply others are listed as granted; a
/// permission granted only because another one implies it is not listed again.
/// </summary>
public sealed class AccessReviewRolePermissionsDataSet : RecordDataSet<AccessReviewRolePermissionsDataSet.Row>, IAccessReviewDataSet
{
    /// <summary>
    /// The data set's technical name.
    /// </summary>
    public const string DataSetName = "AccessReviewRolePermissions";

    private readonly IRoleService _roleService;
    private readonly IPermissionService _permissionService;
    private readonly IAuthorizationService _authorizationService;
    private readonly IStringLocalizerFactory _localizerFactory;

    /// <summary>
    /// Initializes a new instance of the <see cref="AccessReviewRolePermissionsDataSet"/> class.
    /// </summary>
    public AccessReviewRolePermissionsDataSet(
        IRoleService roleService,
        IPermissionService permissionService,
        IAuthorizationService authorizationService,
        IStringLocalizerFactory localizerFactory,
        IStringLocalizer<AccessReviewRolePermissionsDataSet> stringLocalizer)
        : base(new DataSetDescriptor(DataSetName, stringLocalizer["Role permissions"], stringLocalizer["One row per permission each role grants, and one for a role that grants every permission."]))
    {
        _roleService = roleService;
        _permissionService = permissionService;
        _authorizationService = authorizationService;
        _localizerFactory = localizerFactory;

        var S = stringLocalizer;
        var role = S["Role"].Value;
        var permission = S["Permission"].Value;

        AddField("RoleName", S["Role"], DataFieldType.Text, row => row.RoleName, role).IsIdentifier = true;
        AddField("RoleDescription", S["Role description"], DataFieldType.Text, row => row.RoleDescription, role);
        AddField("GrantsEveryPermission", S["Grants every permission"], DataFieldType.Boolean, row => row.GrantsEveryPermission, role).Description = S["On for the administrator role, which needs no permission listed."].Value;
        AddField("Permission", S["Permission"], DataFieldType.Text, row => row.Permission, permission).IsIdentifier = true;
        AddField("PermissionDescription", S["Permission description"], DataFieldType.Text, row => row.PermissionDescription, permission);
        AddField("PermissionCategory", S["Category"], DataFieldType.Text, row => row.Category, permission);
        AddField("SecurityCritical", S["Security critical"], DataFieldType.Boolean, row => row.SecurityCritical, permission).Description = S["A permission that lets its holder change security, such as users, roles or settings."].Value;
        AddField("KnownPermission", S["Known permission"], DataFieldType.Boolean, row => row.Known, permission).Description = S["Off for a permission the role still holds from a feature that is now off."].Value;
    }

    /// <inheritdoc />
    public override Task<bool> CanReadAsync(DataSourceContext context, CancellationToken cancellationToken = default)
        => AccessReviewSupport.CanReadAsync(_authorizationService, context);

    /// <inheritdoc />
    protected override async IAsyncEnumerable<Row> LoadAsync(DataSourceQuery query, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var permissions = (await _permissionService.GetPermissionsAsync())
            .GroupBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

        // Roles are configuration: a site has tens of them, never a growing number.
        foreach (var item in (await _roleService.GetRolesAsync()).OrderBy(item => item.RoleName, StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var description = (item as Role)?.RoleDescription;

            if (await _roleService.IsAdminRoleAsync(item.RoleName))
            {
                yield return new Row(item.RoleName, description, true, null, null, null, true, true);

                continue;
            }

            var granted = (await _roleService.GetRoleClaimsAsync(item.RoleName, cancellationToken))
                .Where(claim => claim.Type == Permission.ClaimType && !string.IsNullOrEmpty(claim.Value))
                .Select(claim => claim.Value)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Order(StringComparer.OrdinalIgnoreCase);

            foreach (var name in granted)
            {
                if (permissions.TryGetValue(name, out var known))
                {
                    yield return new Row(
                        item.RoleName,
                        description,
                        false,
                        known.Name,
                        known.Description is null ? null : _localizerFactory.Localize(known.Description).Value,
                        known.Category,
                        known.IsSecurityCritical,
                        true);
                }
                else
                {
                    yield return new Row(item.RoleName, description, false, name, null, null, false, false);
                }
            }
        }
    }

    /// <summary>
    /// A permission of a role.
    /// </summary>
    public sealed record Row(string RoleName, string RoleDescription, bool GrantsEveryPermission, string Permission, string PermissionDescription, string Category, bool SecurityCritical, bool Known);
}
