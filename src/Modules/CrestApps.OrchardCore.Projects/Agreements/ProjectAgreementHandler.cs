using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Projects.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Projects.Agreements;

/// <summary>
/// The rule that a project is charged to an agreement of its own account: the work of one customer never counts against
/// another's hours or milestones. The editor, the API, recipes and the services go through it alike. An agreement that
/// isn't there (removed since, or imported after the project) breaks nothing, since nothing is charged to it.
/// </summary>
internal sealed class ProjectAgreementHandler : CatalogEntryHandlerBase<Project>
{
    private readonly IAgreementManager _agreements;

    internal readonly IStringLocalizer S;

    public ProjectAgreementHandler(IAgreementManager agreements, IStringLocalizer<ProjectAgreementHandler> stringLocalizer)
    {
        _agreements = agreements;
        S = stringLocalizer;
    }

    public override async Task ValidatingAsync(ValidatingContext<Project> context, CancellationToken cancellationToken = default)
    {
        var project = context.Model;

        if (string.IsNullOrEmpty(project.AgreementId)
            || await _agreements.FindByIdAsync(project.AgreementId, cancellationToken) is not { } agreement
            || string.Equals(agreement.AccountId, project.AccountId, StringComparison.Ordinal))
        {
            return;
        }

        context.Result.Fail(new ValidationResult(
            string.IsNullOrEmpty(project.AccountId)
                ? S["Choose the project's account before its agreement."]
                : S["The agreement belongs to another account. Choose an agreement of the project's account."],
            [nameof(Project.AgreementId)]));
    }
}

/// <summary>
/// Holds projects to the agreements of their account when Agreements is on.
/// </summary>
[RequireFeatures(AgreementsConstants.Features.Agreements)]
public sealed class AgreementsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<Project>, ProjectAgreementHandler>());
}
