using System.Security.Claims;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OrchardCore.AuditTrail.Services;
using OrchardCore.AuditTrail.Services.Models;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Agreements.AuditTrail;

/// <summary>
/// The Audit Trail events of Agreements (PSA lane hardening-2, gap G6): an agreement added, changed or removed, its
/// status changes, renewals, amendments and top-ups.
/// </summary>
internal sealed class AgreementsAuditTrailEvents : IConfigureOptions<AuditTrailOptions>
{
    public const string CategoryName = "Agreements";
    public const string Created = "AgreementCreated";
    public const string Updated = "AgreementUpdated";
    public const string Deleted = "AgreementDeleted";
    public const string StatusChanged = "AgreementStatusChanged";
    public const string Renewed = "AgreementRenewed";
    public const string Amended = "AgreementAmended";
    public const string ToppedUp = "AgreementToppedUp";

    public void Configure(AuditTrailOptions options)
    {
        options.For<AgreementsAuditTrailEvents>(CategoryName, S => S["Agreements"])
            .WithEvent(Created, S => S["Agreement added"], S => S["Someone added an agreement."], enableByDefault: true)
            .WithEvent(Updated, S => S["Agreement changed"], S => S["Someone changed an agreement."], enableByDefault: true)
            .WithEvent(Deleted, S => S["Agreement removed"], S => S["Someone removed a draft agreement."], enableByDefault: true)
            .WithEvent(StatusChanged, S => S["Agreement status changed"], S => S["An agreement was activated, paused, ended, canceled or expired."], enableByDefault: true)
            .WithEvent(Renewed, S => S["Agreement renewed"], S => S["An agreement was renewed into a new one."], enableByDefault: true)
            .WithEvent(Amended, S => S["Agreement amended"], S => S["An amendment changed an agreement in force."], enableByDefault: true)
            .WithEvent(ToppedUp, S => S["Agreement topped up"], S => S["An entitlement of an agreement was topped up."], enableByDefault: true);
    }
}

/// <summary>
/// What the Audit Trail keeps of an agreement event.
/// </summary>
public sealed class AgreementAuditData
{
    /// <summary>Gets or sets the agreement's number.</summary>
    public string Number { get; set; }

    /// <summary>Gets or sets the agreement's name.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the account the agreement is with.</summary>
    public string AccountId { get; set; }

    /// <summary>Gets or sets the status before the change, for a status change.</summary>
    public string From { get; set; }

    /// <summary>Gets or sets the status after the change.</summary>
    public string To { get; set; }

    /// <summary>Gets or sets what else the event names: the renewal, amendment or top-up.</summary>
    public string Detail { get; set; }

    /// <summary>Gets or sets what an amendment changed, in words and without prices and costs.</summary>
    public string Changes { get; set; }
}

/// <summary>
/// Writes agreement changes to the Audit Trail.
/// </summary>
internal sealed class AgreementAuditTrailHandler : CatalogEntryHandlerBase<Agreement>, IAgreementObserver
{
    private readonly IAuditTrailManager _auditTrailManager;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IServiceProvider _services;

    public AgreementAuditTrailHandler(IAuditTrailManager auditTrailManager, IHttpContextAccessor httpContextAccessor, IServiceProvider services)
    {
        _auditTrailManager = auditTrailManager;
        _httpContextAccessor = httpContextAccessor;
        _services = services;
    }

    public override Task CreatedAsync(CreatedContext<Agreement> context, CancellationToken cancellationToken = default)
        => RecordAsync(AgreementsAuditTrailEvents.Created, context.Model);

    public override Task UpdatedAsync(UpdatedContext<Agreement> context, CancellationToken cancellationToken = default)
        => RecordAsync(AgreementsAuditTrailEvents.Updated, context.Model);

    public override Task DeletedAsync(DeletedContext<Agreement> context, CancellationToken cancellationToken = default)
        => RecordAsync(AgreementsAuditTrailEvents.Deleted, context.Model);

    public Task OnExpiringAsync(Agreement agreement, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task OnHoursUsedAsync(Agreement agreement, int percent, AgreementBalance balance, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task OnStatusChangedAsync(Agreement agreement, AgreementStatus from, AgreementStatus to, CancellationToken cancellationToken = default)
        => RecordAsync(AgreementsAuditTrailEvents.StatusChanged, agreement, from.ToString(), to: to);

    public Task OnRenewedAsync(Agreement agreement, Agreement renewal, CancellationToken cancellationToken = default)
        => RecordAsync(AgreementsAuditTrailEvents.Renewed, agreement, detail: renewal?.Number ?? renewal?.ItemId);

    // The amendment service saves agreements, which this handler hears of, so it can't be in the constructor. Whoever reads
    // the trail may not see prices.
    public async Task OnAmendedAsync(Agreement agreement, AgreementAmendment amendment, CancellationToken cancellationToken = default)
        => await RecordAsync(
            AgreementsAuditTrailEvents.Amended,
            agreement,
            detail: amendment is null ? null : $"{amendment.ItemId} #{amendment.Sequence}",
            changes: amendment is null ? null : string.Join("; ", await _services.GetRequiredService<IAgreementAmendmentService>().DescribeAsync(amendment, includeMoney: false, cancellationToken)));

    public Task OnToppedUpAsync(Agreement agreement, AgreementEntitlement entitlement, EntitlementPurchase purchase, CancellationToken cancellationToken = default)
        => RecordAsync(AgreementsAuditTrailEvents.ToppedUp, agreement, detail: entitlement?.Name);

    private Task RecordAsync(string name, Agreement agreement, string from = null, string detail = null, AgreementStatus? to = null, string changes = null)
    {
        var user = _httpContextAccessor.HttpContext?.User;

        return _auditTrailManager.RecordEventAsync(new AuditTrailContext<AgreementAuditData>(
            name,
            AgreementsAuditTrailEvents.CategoryName,
            agreement.ItemId,
            userId: user?.FindFirstValue(ClaimTypes.NameIdentifier),
            userName: user?.Identity?.Name,
            new AgreementAuditData
            {
                Number = agreement.Number,
                Name = agreement.Name,
                AccountId = agreement.AccountId,
                From = from,
                To = (to ?? agreement.Status).ToString(),
                Detail = detail,
                Changes = changes,
            }));
    }
}

/// <summary>
/// Records agreement changes in the Audit Trail when it is on.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.AuditTrail)]
public sealed class AuditTrailStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddTransient<IConfigureOptions<AuditTrailOptions>, AgreementsAuditTrailEvents>();
        services.TryAddScoped<AgreementAuditTrailHandler>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<Agreement>, AgreementAuditTrailHandler>(serviceProvider => serviceProvider.GetRequiredService<AgreementAuditTrailHandler>()));
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgreementObserver, AgreementAuditTrailHandler>(serviceProvider => serviceProvider.GetRequiredService<AgreementAuditTrailHandler>()));
    }
}
