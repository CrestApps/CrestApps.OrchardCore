using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Tickets.Changes.Calendar;
using CrestApps.OrchardCore.Tickets.Changes.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tickets.Changes;

/// <summary>
/// Puts changes on the change calendar, a calendar of the Changes type this feature creates, whose events are free time
/// so changes never refuse each other.
/// </summary>
[RequireFeatures(CalendarsConstants.Features.Calendars)]
public sealed class CalendarStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCalendarType(TicketsCmdbConstants.Changes.CalendarType, type => type
            .WithDisplayName(LocalizationSource.Create<CalendarStartup>("Changes"))
            .WithDescription(LocalizationSource.Create<CalendarStartup>("The planned windows of changes. Tickets Changes creates this calendar and keeps it up to date."))
            .WithIcon("fa-solid fa-code-branch")
            .WithColor("#e8590c")
            .WithPosition(65)
            .WithParentPage(LocalizationSource.Create<CalendarStartup>("Changes"), "TicketChanges")
            .ManagedByCode()
            .AddEventType(TicketsCmdbConstants.Changes.CalendarEventType, LocalizationSource.Create<CalendarStartup>("Change"), e => e.Color("#e8590c").Free()));

        services.TryAddScoped<ChangeCalendar>();
        services.AddScoped<IChangeObserver>(serviceProvider => serviceProvider.GetRequiredService<ChangeCalendar>());
        services.AddScoped<Tickets.Services.ITicketObserver>(serviceProvider => serviceProvider.GetRequiredService<ChangeCalendar>());
    }
}
