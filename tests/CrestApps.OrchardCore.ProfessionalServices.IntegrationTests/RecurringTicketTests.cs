using CrestApps.Core.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Core.Indexes;
using CrestApps.OrchardCore.Tickets.Core.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using YesSql;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// Recurring tickets on a real tenant: each occurrence opens one ticket, also when the schedule is run again
/// after the tenant restarts.
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class RecurringTicketTests
{
    private readonly ProfessionalServicesTestHost _host;

    public RecurringTicketTests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task Occurrence_OncePerDate_AfterRestart()
    {
        // Arrange: a daily schedule whose last three occurrences are due.
        var tenant = await _host.CreateTenantAsync(TicketsConstants.Features.Recurring);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var scheduleId = await _host.InTenantAsync(tenant, async services =>
        {
            var templates = services.GetRequiredService<ICatalogManager<TicketTemplate>>();
            var template = await templates.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            template.Name = "Daily backup check";
            template.TicketType = TicketsConstants.DefaultContentType;
            template.Subject = "Check the backups";
            await CreateAsync(templates, template);

            var schedules = services.GetRequiredService<ICatalogManager<RecurringTicketSchedule>>();
            var schedule = await schedules.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            schedule.Name = "Daily backup check";
            schedule.TemplateId = template.ItemId;
            schedule.RecurrenceRule = "FREQ=DAILY";
            schedule.StartsOn = today.AddDays(-2);
            schedule.TimeOfDay = TimeOnly.MinValue;
            schedule.TimeZoneId = "UTC";
            await CreateAsync(schedules, schedule);

            return schedule.ItemId;
        });
        var before = await RecurringTicketCountAsync(tenant);

        // Act: run, restart the tenant, run again.
        var first = await RunDueAsync(tenant);
        await _host.ShellHost.ReleaseShellContextAsync(_host.GetSettings(tenant.Name));
        var second = await RunDueAsync(tenant);
        var after = await RecurringTicketCountAsync(tenant);
        var schedule = await _host.InTenantAsync(tenant, services => services.GetRequiredService<ICatalog<RecurringTicketSchedule>>().FindByIdAsync(scheduleId, TestContext.Current.CancellationToken).AsTask());

        // Assert: three occurrences, three tickets, none again after the restart.
        Assert.Equal(3, first.Count(occurrence => occurrence.TicketId is not null));
        Assert.Empty(second);
        Assert.Equal(before + 3, after);
        Assert.Equal(3, schedule.OccurrenceCount);
        Assert.Equal(today.AddDays(1).ToDateTime(TimeOnly.MinValue), schedule.NextOccurrence);
    }

    private Task<IReadOnlyList<RecurringTicketOccurrence>> RunDueAsync(TestTenant tenant)
        => _host.InTenantAsync(tenant, services => services.GetRequiredService<IRecurringTicketService>().RunDueAsync(cancellationToken: TestContext.Current.CancellationToken));

    private Task<int> RecurringTicketCountAsync(TestTenant tenant)
        => _host.InTenantAsync(tenant, services => services.GetRequiredService<ISession>()
            .QueryIndex<TicketIndex>(index => index.Channel == DefaultRecurringTicketService.Channel)
            .CountAsync(TestContext.Current.CancellationToken));

    private static async Task CreateAsync<T>(ICatalogManager<T> manager, T record)
        where T : CrestApps.Core.Models.CatalogItem
    {
        var validation = await manager.ValidateAsync(record, TestContext.Current.CancellationToken);

        Assert.True(validation.Succeeded, string.Join("; ", validation.Errors.Select(error => error.ErrorMessage)));

        await manager.CreateAsync(record, TestContext.Current.CancellationToken);
    }
}
