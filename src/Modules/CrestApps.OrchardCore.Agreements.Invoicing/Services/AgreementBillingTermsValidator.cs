using System.ComponentModel.DataAnnotations;
using CrestApps.Core;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Checks the billing terms of an agreement, for the editor and recipes alike.
/// </summary>
internal sealed class AgreementBillingTermsValidator : IAgreementTermsValidator
{
    private readonly IStringLocalizer S;

    public AgreementBillingTermsValidator(IStringLocalizer<AgreementBillingTermsValidator> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<ValidationResult>> ValidateAsync(Agreement agreement, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        var errors = new List<ValidationResult>();

        if (agreement.TryGet<AgreementBillingTerms>(out var terms))
        {
            if (terms.CollectionMode is { } mode && !Enum.IsDefined(mode))
            {
                errors.Add(new ValidationResult(S["Choose how the agreement is collected."], [nameof(AgreementBillingTerms.CollectionMode)]));
            }

            if (terms.BillFrom > agreement.EndDate)
            {
                errors.Add(new ValidationResult(S["The agreement can't be billed from a day after its end."], [nameof(AgreementBillingTerms.BillFrom)]));
            }
        }

        return Task.FromResult<IReadOnlyList<ValidationResult>>(errors);
    }
}
