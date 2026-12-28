using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.TimeTracker.Services;

/// <summary>
/// Gives the work a person did, such as the ticket replies they wrote, the calls they took or the visits on their
/// calendar, so their day's time can be suggested from it. A source returns that person's own activity only.
/// </summary>
public interface ITimeActivitySource
{
    /// <summary>
    /// Lists a person's activity that started in a period.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="fromUtc">The start of the period, in UTC.</param>
    /// <param name="toUtc">The end of the period, in UTC (excluded).</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The activity.</returns>
    Task<IReadOnlyList<TimeActivity>> ListAsync(string userId, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default);
}

/// <summary>
/// Says whether an AI model may read what a person wrote on a record, when a day's time is suggested from their work.
/// The module that owns the record registers it, such as Tickets for a desk without an AI assistant. The work itself
/// still counts; only its title is left out when a rule refuses it.
/// </summary>
public interface ITimeActivityTextRule
{
    /// <summary>
    /// Returns whether a model may read what was written on a record.
    /// </summary>
    /// <param name="subject">The record.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> when it may, or when the record isn't the rule's.</returns>
    Task<bool> MayReadAsync(RecordRef subject, CancellationToken cancellationToken = default);
}

/// <summary>
/// One piece of work a person did.
/// </summary>
/// <param name="UserId">The person who did it.</param>
/// <param name="Kind">What it was, such as TicketReply, Call or CalendarEvent.</param>
/// <param name="Subject">The record it was for, such as a ticket or a project task.</param>
/// <param name="StartUtc">When it started, in UTC.</param>
/// <param name="EndUtc">When it ended, in UTC, or <see langword="null"/> for a moment, such as one reply.</param>
/// <param name="Title">What it was about.</param>
public sealed record TimeActivity(string UserId, string Kind, RecordRef Subject, DateTime StartUtc, DateTime? EndUtc, string Title);

/// <summary>
/// Registers time activity sources.
/// </summary>
public static class TimeActivitySourceServiceCollectionExtensions
{
    /// <summary>
    /// Adds a source of the work people did.
    /// </summary>
    /// <typeparam name="TSource">The source.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddTimeActivitySource<TSource>(this IServiceCollection services)
        where TSource : class, ITimeActivitySource
        => services.AddScoped<ITimeActivitySource, TSource>();
}
