using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Waivers.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Waivers.Core.Services;

/// <summary>
/// Applies a recipe's values to signatures and checks that each names a document, a person and a signer.
/// </summary>
internal sealed class WaiverSignatureHandler : CatalogEntryHandlerBase<WaiverSignature>
{
    internal readonly IStringLocalizer S;

    public WaiverSignatureHandler(IStringLocalizer<WaiverSignatureHandler> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override Task InitializingAsync(InitializingContext<WaiverSignature> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task UpdatingAsync(UpdatingContext<WaiverSignature> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task ValidatingAsync(ValidatingContext<WaiverSignature> context, CancellationToken cancellationToken = default)
    {
        var signature = context.Model;

        if (string.IsNullOrWhiteSpace(signature.DocumentId))
        {
            context.Result.Fail(new ValidationResult(S["A signature names the document signed."], [nameof(WaiverSignature.DocumentId)]));
        }

        if (signature.VersionNumber < 1)
        {
            context.Result.Fail(new ValidationResult(S["A signature names the version signed."], [nameof(WaiverSignature.VersionNumber)]));
        }

        if (signature.SignedFor.IsEmpty)
        {
            context.Result.Fail(new ValidationResult(S["A signature names the person it is for."], [nameof(WaiverSignature.SignedFor)]));
        }

        if (string.IsNullOrWhiteSpace(signature.SignerName))
        {
            context.Result.Fail(new ValidationResult(S["A signature names the person who signed."], [nameof(WaiverSignature.SignerName)]));
        }

        if (signature.SignedUtc == default)
        {
            context.Result.Fail(new ValidationResult(S["A signature has the time it was signed."], [nameof(WaiverSignature.SignedUtc)]));
        }

        return Task.CompletedTask;
    }
}
