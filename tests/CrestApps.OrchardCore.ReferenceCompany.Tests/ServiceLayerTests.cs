using System.Globalization;
using System.Text.Json;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Scheduling.Core.Services;
using CrestApps.OrchardCore.Scheduling.Services;
using CrestApps.OrchardCore.ServiceLevels.Services;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.AI;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.ReferenceCompany.Tests;

public sealed class ServiceLayerTests : IClassFixture<ServiceLayerSite>
{
    private readonly ServiceLayerSite _site;
    private readonly ServiceAnswers _answers;

    public ServiceLayerTests(ServiceLayerSite site)
    {
        _site = site;
        _answers = new ReferenceAnswers(site.Tables).Service;
    }

    [Fact]
    public Task Site_HasTheStateEverySetUpHas()
        => ExpectedState.AssertAsync(_site, ReferenceLayers.Service);

    [Fact]
    public async Task Tickets_StandAsTheAnswersSay()
    {
        Assert.Equal(60, _answers.Tickets.Count);

        foreach (var answer in _answers.Tickets.Values)
        {
            var actual = await _site.InTenantAsync(async services =>
            {
                var id = ReferenceId.For("ticket", answer.Key);
                var part = (await services.GetRequiredService<ITicketService>().GetAsync(id)).GetOrCreate<TicketPart>();
                var timers = await services.GetRequiredService<IServiceLevelTracker>().GetTimersAsync(new RecordRef(TicketsConstants.RecordKind, id), cancellationToken: TestContext.Current.CancellationToken);

                // That one which still runs is late is something the site only writes down when its monitor comes by.
                // The due time of a paused target is the one it had when it stopped, so it says nothing.
                return Describe(part.StatusCategory.ToString(), timers.Select(timer => (timer.Metric, timer.State.ToString(), timer.State.ToString() == "Paused" ? null : (DateTime?)timer.DueUtc, timer.EndedUtc, timer.State.ToString() == "Running" ? null : timer.BreachedUtc)));
            });

            Assert.Equal((answer.Key, Describe(answer.Status, answer.Targets.Select(target => (target.Metric, target.State, ToUtc(target.DueAt), ToUtc(target.EndedAt), ToUtc(target.MissedAt))))), (answer.Key, actual));
        }

        static DateTime? ToUtc(DateTime? local)
            => local is { } time ? ReferenceSeedContext.ToUtc(time) : null;

        static string Describe(string status, IEnumerable<(string Metric, string State, DateTime? DueUtc, DateTime? EndedUtc, DateTime? MissedUtc)> targets)
            => $"{status}: {string.Join("; ", targets.Select(target => $"{target.Metric} {target.State} due {target.DueUtc:yyyy-MM-dd HH:mm} ended {target.EndedUtc:yyyy-MM-dd HH:mm} missed {target.MissedUtc:yyyy-MM-dd HH:mm}").Order(StringComparer.Ordinal))}";
    }

    [Fact]
    public async Task TicketsThatMissATargetBeforeLunch_AreFoundByTheSearchTool_InTheAnswersOrder()
    {
        // Arrange
        var lunch = ReferenceCompanyOptions.DefaultMoment.Date.AddHours(13);
        var expected = _answers.MissedBefore(lunch)
            .Select(ticket => (Id: ReferenceId.For("ticket", ticket.Key), DueAt: ticket.Value.Min(target => target.DueAt)))
            .OrderBy(ticket => ticket.DueAt)
            .ToArray();

        // Act
        var found = await _site.InTenantAsync(async services =>
        {
            var answer = (await new SearchTicketsTool().InvokeAsync(
                new AIFunctionArguments(new Dictionary<string, object> { ["dueBefore"] = lunch.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture), ["take"] = 25 }) { Services = services },
                TestContext.Current.CancellationToken)).ToString();

            return JsonElement.Parse(answer).GetProperty("tickets").EnumerateArray()
                .Select(ticket => (ticket.GetProperty("id").GetString(), DateTimeOffset.Parse(ticket.GetProperty("targets")[0].GetProperty("due").GetString(), CultureInfo.InvariantCulture).DateTime))
                .ToArray();
        });

        // Assert
        Assert.Equal(12, expected.Length);

        // Two of them are due at the same minute, and either may come first.
        Assert.Equal(expected.Select(ticket => ticket.DueAt), found.Select(ticket => (DateTime?)ticket.Item2));
        Assert.Equal(
            expected.Select(ticket => ((string, DateTime?))(ticket.Id, ticket.DueAt)).Order(),
            found.Select(ticket => ((string, DateTime?))ticket).Order());
    }

    [Theory]
    [InlineData("installation")]
    [InlineData("assembly")]
    [InlineData("repair")]
    public async Task FreeTimes_AreTheOnesOfTheAnswers(string type)
    {
        var (from, to) = (new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 18));
        var slots = await _site.InTenantAsync(async services =>
        {
            var appointmentType = await services.GetRequiredService<AppointmentTypeStore>().FindByIdAsync(ReferenceId.For("appointment-type", type), TestContext.Current.CancellationToken);

            return await services.GetRequiredService<ISchedulingAvailabilityService>().FindSlotsAsync(
                appointmentType,
                ReferenceSeedContext.ToUtc(from.ToDateTime(TimeOnly.MinValue)),
                ReferenceSeedContext.ToUtc(to.AddDays(1).ToDateTime(TimeOnly.MinValue)),
                maxResults: 1000,
                cancellationToken: TestContext.Current.CancellationToken);
        });

        var expected = _answers.FreeSlots(type, from, to);

        Assert.NotEmpty(expected);
        Assert.Equal(
            expected.Select(slot => Describe(ReferenceSeedContext.ToUtc(slot.StartsAt), slot.Technicians.Select(technician => ReferenceId.For("technician", technician)))),
            slots.Select(slot => Describe(slot.StartUtc, slot.ResourceIds)));

        static string Describe(DateTime startUtc, IEnumerable<string> technicians)
            => $"{startUtc:yyyy-MM-dd HH:mm} {string.Join(' ', technicians.Order(StringComparer.Ordinal))}";
    }
}
