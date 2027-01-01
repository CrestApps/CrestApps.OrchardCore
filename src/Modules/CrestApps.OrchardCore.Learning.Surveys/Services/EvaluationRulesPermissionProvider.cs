using OrchardCore;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Learning.Surveys.Services;

/// <summary>
/// Declares the permission to manage the evaluation rules.
/// </summary>
internal sealed class EvaluationRulesPermissionProvider : IPermissionProvider
{
    private static readonly IEnumerable<Permission> _allPermissions = [LearningSurveysPermissions.ManageTrainingEvaluations];

    /// <inheritdoc />
    public IEnumerable<PermissionStereotype> GetDefaultStereotypes()
        =>
        [
            new PermissionStereotype
            {
                Name = OrchardCoreConstants.Roles.Administrator,
                Permissions = _allPermissions,
            },
        ];

    /// <inheritdoc />
    public Task<IEnumerable<Permission>> GetPermissionsAsync()
        => Task.FromResult(_allPermissions);
}
