using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Data.Migration;
using OrchardCore.Modules;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;

namespace CrestApps.OrchardCore.Tickets.Agreements;

/// <summary>
/// With Agreements on, tickets work under the agreement with their account that covers them: its ticket terms on the
/// agreement editor, its service level for its tickets, and its hours on the ticket's page.
/// </summary>
[RequireFeatures(AgreementsConstants.Features.Agreements)]
public sealed class TicketAgreementsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<ITicketAgreementResolver, TicketAgreementResolver>();

        // Coverage (WP06-T05): the ticket subject filters, the ticket terms read as rules until their migration is
        // verified, and the step that writes them as rules.
        services.AddScoped<TicketCoverageSubjects>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgreementUsageProvider, TicketIncidentUsageProvider>());
        services.AddCoverageSubjectFilter<TicketDeskCoverageFilter>();
        services.AddCoverageSubjectFilter<TicketTypeCoverageFilter>();
        services.AddCoverageSubjectFilter<TicketCategoryCoverageFilter>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgreementCoverageFallback, TicketCoverageFallback>());
        services.AddResumableStep<TicketAgreementCoverageStep>();
        services.AddDataMigration<TicketAgreementCoverageMigrations>();
        services.AddDisplayDriver<Agreement, TicketAgreementTermsDisplayDriver>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgreementTermsValidator, TicketAgreementTermsValidator>());
        services.AddContentPart<TicketPart>()
            .UseDisplayDriver<TicketAgreementDisplayDriver>();
    }
}

/// <summary>
/// With Time Tracker on too, the billable time logged on an agreement's tickets counts against its hours: each entry
/// is charged to the agreement its ticket worked under when the time was logged.
/// </summary>
[RequireFeatures(AgreementsConstants.Features.Agreements, TimeTrackerConstants.Features.TimeTracker)]
public sealed class TicketAgreementUsageStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgreementUsageProvider, TicketAgreementUsageProvider>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITimeEntryChargeResolver, TicketTimeChargeResolver>());
    }
}

/// <summary>
/// Asks for the step that writes agreements' ticket terms as coverage rules (WP06-T05; decision D-19).
/// </summary>
internal sealed class TicketAgreementCoverageMigrations : DataMigration
{
    private readonly ResumableSteps _steps;

    public TicketAgreementCoverageMigrations(ResumableSteps steps)
    {
        _steps = steps;
    }

    public async Task<int> CreateAsync()
    {
        await _steps.RequestAsync(TicketAgreementCoverageStep.StepName);

        return 1;
    }
}