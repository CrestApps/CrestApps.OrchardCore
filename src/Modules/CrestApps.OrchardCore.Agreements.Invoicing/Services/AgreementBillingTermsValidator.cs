using System.ComponentModel.DataAnnotations;
using CrestApps.Core;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Checks the billing terms of an agreement, for the editor and recipes alike.
/// </summary>
internal sealed class AgreementBillingTermsValidator : IAgreementTermsValidator
{
    private readonly IServiceProvider _services;
    private readonly IStringLocalizer S;

    // Resolved when needed: the agreement manager checks agreements with this one.
    public AgreementBillingTermsValidator(IServiceProvider services, IStringLocalizer<AgreementBillingTermsValidator> stringLocalizer)
    {
        _services = services;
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

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ValidationResult>> ValidateAmendmentAsync(Agreement agreement, DateOnly effectiveDate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        // What changes from an earlier day on is billed for the days since, and charged to the customer when the agreement is
        // collected automatically. Without a user it is the site itself that changes it.
        if (effectiveDate >= AgreementPeriods.DayOf(agreement, _services.GetRequiredService<IClock>().UtcNow)
            || await _services.GetRequiredService<AgreementBillingStore>().FindByIdAsync(agreement.ItemId, cancellationToken) is not { } record
            || AgreementBillingReader.CollectionModeOf(agreement, record) != AgreementCollectionMode.AutoPay
            || _services.GetService<IHttpContextAccessor>()?.HttpContext?.User is not { } user
            || await _services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, InvoicingPermissions.IssueInvoices))
        {
            return [];
        }

        return [new ValidationResult(S["This agreement is charged automatically, so a change that takes effect before today charges the customer. You need permission to issue invoices to make it."])];
    }
}
