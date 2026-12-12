using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Skills.Core.Services;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Users;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Skills.Core.Handlers;

/// <summary>
/// Stamps required certifications, tidies them, checks that they name a certification and the people they apply to,
/// keeps their names unique, and forgets the days people came under a requirement when it is deleted.
/// </summary>
internal sealed class RequiredCertificationCatalogHandler : CatalogEntryHandlerBase<RequiredCertification>
{
    /// <summary>
    /// The days before expiry a certificate is shown as expiring, on a new requirement.
    /// </summary>
    public const int DefaultExpiringDays = 30;

    private readonly RequiredCertificationStore _store;
    private readonly RequiredCertificationCoverageStore _coverages;
    private readonly CertificationStore _certifications;
    private readonly IServiceProvider _services;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    public RequiredCertificationCatalogHandler(
        RequiredCertificationStore store,
        RequiredCertificationCoverageStore coverages,
        CertificationStore certifications,
        IServiceProvider services,
        IClock clock,
        IStringLocalizer<RequiredCertificationCatalogHandler> stringLocalizer)
    {
        _store = store;
        _coverages = coverages;
        _certifications = certifications;
        _services = services;
        _clock = clock;
        S = stringLocalizer;
    }

    public override Task InitializedAsync(InitializedContext<RequiredCertification> context, CancellationToken cancellationToken = default)
    {
        context.Model.CreatedUtc = _clock.UtcNow;
        context.Model.ExpiringDays = DefaultExpiringDays;

        return Task.CompletedTask;
    }

    public override Task CreatingAsync(CreatingContext<RequiredCertification> context, CancellationToken cancellationToken = default)
    {
        Tidy(context.Model);

        if (context.Model.CreatedUtc == default)
        {
            context.Model.CreatedUtc = _clock.UtcNow;
        }

        return Task.CompletedTask;
    }

    public override Task UpdatingAsync(UpdatingContext<RequiredCertification> context, CancellationToken cancellationToken = default)
    {
        Tidy(context.Model);
        context.Model.ModifiedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    public override async Task ValidatingAsync(ValidatingContext<RequiredCertification> context, CancellationToken cancellationToken = default)
    {
        var requirement = context.Model;

        Tidy(requirement);

        if (string.IsNullOrEmpty(requirement.CertificationId) || await _certifications.FindByIdAsync(requirement.CertificationId, cancellationToken) is null)
        {
            context.Result.Fail(new ValidationResult(S["Choose the certification that is required."], [nameof(RequiredCertification.CertificationId)]));
        }

        if (requirement.Roles.Count == 0 && requirement.AudienceName is null)
        {
            context.Result.Fail(new ValidationResult(S["Choose the roles or the audience that must hold the certification."], [nameof(RequiredCertification.Roles)]));
        }
        else if (requirement.AudienceName is not null
            && (_services.GetService<IUserAudienceService>() is not { } audiences
                || !(await audiences.ListAsync(cancellationToken)).Any(audience => string.Equals(audience.Name, requirement.AudienceName, StringComparison.OrdinalIgnoreCase))))
        {
            context.Result.Fail(new ValidationResult(S["The audience '{0}' was not found.", requirement.AudienceName], [nameof(RequiredCertification.AudienceName)]));
        }

        if (requirement.DueRule == RequiredCertificationDueRule.FixedDate && requirement.DueDate is null)
        {
            context.Result.Fail(new ValidationResult(S["Choose the day by which the certification must be held."], [nameof(RequiredCertification.DueDate)]));
        }

        if (requirement.DueDays < 0)
        {
            context.Result.Fail(new ValidationResult(S["The number of days can't be negative."], [nameof(RequiredCertification.DueDays)]));
        }

        if (requirement.ExpiringDays < 0)
        {
            context.Result.Fail(new ValidationResult(S["The days before expiry can't be negative."], [nameof(RequiredCertification.ExpiringDays)]));
        }

        if (string.IsNullOrEmpty(requirement.Name))
        {
            context.Result.Fail(new ValidationResult(S["The name is required."], [nameof(RequiredCertification.Name)]));

            return;
        }

        var existing = await _store.FindByNameAsync(requirement.Name, cancellationToken);

        if (existing is not null && existing.ItemId != requirement.ItemId)
        {
            context.Result.Fail(new ValidationResult(S["Another required certification is already named '{0}'.", requirement.Name], [nameof(RequiredCertification.Name)]));
        }
    }

    public override async Task DeletedAsync(DeletedContext<RequiredCertification> context, CancellationToken cancellationToken = default)
    {
        foreach (var coverage in await _coverages.ListByRequirementAsync(context.Model.ItemId, cancellationToken))
        {
            await _coverages.DeleteAsync(coverage, cancellationToken);
        }
    }

    private static void Tidy(RequiredCertification requirement)
    {
        requirement.Name = requirement.Name?.Trim();
        requirement.Description = string.IsNullOrWhiteSpace(requirement.Description) ? null : requirement.Description.Trim();
        requirement.AudienceName = string.IsNullOrWhiteSpace(requirement.AudienceName) ? null : requirement.AudienceName.Trim();
        requirement.Roles = (requirement.Roles ?? [])
            .Where(role => !string.IsNullOrWhiteSpace(role))
            .Select(role => role.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (requirement.DueRule != RequiredCertificationDueRule.FixedDate)
        {
            requirement.DueDate = null;
        }

        if (requirement.DueRule != RequiredCertificationDueRule.DaysAfterCovered)
        {
            requirement.DueDays = 0;
        }
    }
}
