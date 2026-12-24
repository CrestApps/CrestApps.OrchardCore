using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Seo.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Seo.AI.Access;

/// <summary>
/// Lets a user audit a page from chat when they may run audits, as with 'Audit now', and may view the report the tool
/// returns, as on the page's SEO report.
/// </summary>
internal sealed class AuditSeoPagePolicy : AllPermissionsPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AuditSeoPagePolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public AuditSeoPagePolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => AdvancedSeoPermissionsProvider.RunSeoAudits;

    /// <inheritdoc/>
    protected override IEnumerable<Permission> OtherPermissions => [AdvancedSeoPermissionsProvider.ViewSeoReports];
}
