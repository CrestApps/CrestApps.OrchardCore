using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Core.Deployments;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Agreements.Core.Services;

/// <summary>
/// Fills agreement amendments from recipes, stamps them and checks that each names its agreement, its number within the
/// agreement and why it was made, for the amendment service and recipes alike.
/// </summary>
internal sealed class AgreementAmendmentHandler : CatalogEntryHandlerBase<AgreementAmendment>
{
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    public AgreementAmendmentHandler(IClock clock, IStringLocalizer<AgreementAmendmentHandler> stringLocalizer)
    {
        _clock = clock;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override Task InitializingAsync(InitializingContext<AgreementAmendment> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task InitializedAsync(InitializedContext<AgreementAmendment> context, CancellationToken cancellationToken = default)
    {
        if (context.Model.CreatedUtc == default)
        {
            context.Model.CreatedUtc = _clock.UtcNow;
        }

        context.Model.Changes ??= [];

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task UpdatingAsync(UpdatingContext<AgreementAmendment> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task ValidatingAsync(ValidatingContext<AgreementAmendment> context, CancellationToken cancellationToken = default)
    {
        var amendment = context.Model;

        amendment.AgreementId = string.IsNullOrWhiteSpace(amendment.AgreementId) ? null : amendment.AgreementId.Trim();
        amendment.Reason = string.IsNullOrWhiteSpace(amendment.Reason) ? null : amendment.Reason.Trim();

        if (amendment.AgreementId is null)
        {
            context.Result.Fail(new ValidationResult(S["Choose the agreement the amendment changes."], [nameof(AgreementAmendment.AgreementId)]));
        }

        if (amendment.Reason is null)
        {
            context.Result.Fail(new ValidationResult(S["Enter why the agreement was amended."], [nameof(AgreementAmendment.Reason)]));
        }

        if (amendment.Sequence < 1)
        {
            context.Result.Fail(new ValidationResult(S["An amendment's number within its agreement starts at 1."], [nameof(AgreementAmendment.Sequence)]));
        }

        return Task.CompletedTask;
    }
}
