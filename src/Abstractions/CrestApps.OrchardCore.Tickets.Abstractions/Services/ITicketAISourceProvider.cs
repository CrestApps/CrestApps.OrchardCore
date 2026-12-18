using System.Security.Claims;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tickets.Services;

/// <summary>
/// Finds what an AI suggestion for a ticket may read and cite (knowledge articles, solved tickets of the same account),
/// as the user who asks: only records that user may see, and, for a reply to the customer, only what the customer may
/// see too. Tickets brings the solved tickets; the Knowledge Base adds its articles.
/// </summary>
public interface ITicketAISourceProvider
{
    /// <summary>
    /// Finds sources for a ticket.
    /// </summary>
    /// <param name="query">The ticket, the user and what is asked.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The sources, best first.</returns>
    Task<IReadOnlyList<TicketAISource>> FindAsync(TicketAISourceQuery query, CancellationToken cancellationToken = default);
}

/// <summary>
/// What sources are looked for.
/// </summary>
public sealed class TicketAISourceQuery
{
    /// <summary>Gets or sets the ticket.</summary>
    public ContentItem Ticket { get; set; }

    /// <summary>Gets or sets the user who asks.</summary>
    public ClaimsPrincipal User { get; set; }

    /// <summary>Gets or sets the words to look for: the ticket's subject and request.</summary>
    public string Text { get; set; }

    /// <summary>
    /// Gets or sets whether only the sources the user may see are offered. On by default, the AI tools included; a
    /// request the site makes (a workflow's) turns it off. The ticket's own account and <see cref="CustomerFacing"/> still
    /// limit the sources.
    /// </summary>
    public bool CheckAccess { get; set; } = true;

    /// <summary>Gets or sets whether the result will be read by the customer, so internal sources are left out.</summary>
    public bool CustomerFacing { get; set; }

    /// <summary>Gets or sets how many to return at most.</summary>
    public int Take { get; set; } = 5;
}

/// <summary>
/// A record an AI suggestion for a ticket may read and cite.
/// </summary>
public sealed class TicketAISource
{
    /// <summary>Gets or sets the record, such as a content item or a ticket.</summary>
    public RecordRef Record { get; set; }

    /// <summary>Gets or sets the id the model cites, such as <c>kb-1</c>.</summary>
    public string Id { get; set; }

    /// <summary>Gets or sets what it is: <c>Article</c>, <c>SolvedTicket</c> or <c>Note</c>.</summary>
    public string Kind { get; set; }

    /// <summary>Gets or sets the account it belongs to, or <see langword="null"/> for every account.</summary>
    public string AccountId { get; set; }

    /// <summary>Gets or sets who may read it.</summary>
    public TicketAISourceVisibility Visibility { get; set; }

    /// <summary>Gets or sets its title.</summary>
    public string Title { get; set; }

    /// <summary>Gets or sets its text.</summary>
    public string Text { get; set; }
}

/// <summary>
/// Who may read a source.
/// </summary>
public enum TicketAISourceVisibility
{
    /// <summary>Everyone, customers included.</summary>
    Public,

    /// <summary>Agents only.</summary>
    Internal,

    /// <summary>The people of its account, and agents.</summary>
    Account,
}

/// <summary>
/// Registers ticket AI source providers.
/// </summary>
public static class TicketAISourceProviderServiceCollectionExtensions
{
    /// <summary>
    /// Adds a source provider.
    /// </summary>
    /// <typeparam name="TProvider">The provider.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddTicketAISourceProvider<TProvider>(this IServiceCollection services)
        where TProvider : class, ITicketAISourceProvider
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITicketAISourceProvider, TProvider>());

        return services;
    }
}
