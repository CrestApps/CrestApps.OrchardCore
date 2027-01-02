using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Payroll.AI.Access;

/// <summary>
/// Checks the permission to view pay profiles for the employer a call names, as the pay profiles page does.
/// </summary>
internal sealed class ViewPayProfilesPolicy : PayrollEmployerToolPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ViewPayProfilesPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="scope">Answers which employers a user may act on.</param>
    /// <param name="records">Finds the employer a call names.</param>
    public ViewPayProfilesPolicy(
        IAuthorizationService authorizationService,
        IPayrollScopeService scope,
        PayrollAIRecords records)
        : base(authorizationService, scope, records)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => PayrollPermissions.ViewPayProfiles;
}
