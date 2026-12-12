using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets.Core.Indexes;
using CrestApps.OrchardCore.Tickets.Models;
using OrchardCore.ContentManagement.Metadata;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tickets.Agreements;

/// <summary>
/// The coverage subject filters Tickets registers (plan M09 F): a ticket's desk, type and category.
/// </summary>
public static class TicketCoverageFilters
{
    /// <summary>The desk filter.</summary>
    public const string Desk = "Desk";

    /// <summary>The ticket type filter; ticket types compare without case, as ticket terms always did.</summary>
    public const string TicketType = "TicketType";

    /// <summary>The category filter.</summary>
    public const string Category = "Category";

    /// <summary>
    /// Gives the coverage rules an agreement's ticket terms make (fixture interpretation M2): one include rule limited to
    /// tickets, with the terms' desks and types when they name some.
    /// </summary>
    /// <param name="terms">The terms.</param>
    /// <returns>The rules, or nothing without terms.</returns>
    public static IReadOnlyList<CoverageRule> RulesOf(TicketAgreementTerms terms)
    {
        if (terms is null)
        {
            return [];
        }

        var rule = new CoverageRule
        {
            Include = true,
            SubjectFilters = [new CoverageSubjectFilter { Kind = CoverageSubjectKinds.RecordKind, Values = [TicketsConstants.RecordKind] }],
        };

        if (terms.DeskIds is { Count: > 0 } desks)
        {
            rule.SubjectFilters.Add(new CoverageSubjectFilter { Kind = Desk, Values = [.. desks] });
        }

        if (terms.TicketTypes is { Count: > 0 } types)
        {
            rule.SubjectFilters.Add(new CoverageSubjectFilter { Kind = TicketType, Values = [.. types] });
        }

        return [rule];
    }
}

/// <summary>
/// Reads the ticket a coverage request is about, once per request scope.
/// </summary>
internal sealed class TicketCoverageSubjects
{
    private readonly ISession _session;
    private readonly Dictionary<string, TicketIndex> _tickets = new(StringComparer.Ordinal);

    public TicketCoverageSubjects(ISession session)
    {
        _session = session;
    }

    public async Task<TicketIndex> GetAsync(RecordRef subject, CancellationToken cancellationToken)
    {
        if (!string.Equals(subject.Kind, TicketsConstants.RecordKind, StringComparison.Ordinal) || string.IsNullOrEmpty(subject.Id))
        {
            return null;
        }

        if (!_tickets.TryGetValue(subject.Id, out var ticket))
        {
            var id = subject.Id;
            ticket = await _session.QueryIndex<TicketIndex>(index => index.ContentItemId == id).FirstOrDefaultAsync(cancellationToken);
            _tickets[subject.Id] = ticket;
        }

        return ticket;
    }
}

internal sealed class TicketDeskCoverageFilter : ICoverageSubjectFilter
{
    private readonly TicketCoverageSubjects _subjects;
    private readonly ICatalog<TicketDesk> _desks;

    public TicketDeskCoverageFilter(TicketCoverageSubjects subjects, ICatalog<TicketDesk> desks)
    {
        _subjects = subjects;
        _desks = desks;
    }

    public string Kind => TicketCoverageFilters.Desk;

    public bool IgnoreCase => false;

    public async Task<string> GetValueAsync(RecordRef subject, CancellationToken cancellationToken = default)
        => (await _subjects.GetAsync(subject, cancellationToken))?.DeskId;

    public async Task<IReadOnlyList<CoverageFilterChoice>> ListChoicesAsync(CancellationToken cancellationToken = default)
        => [.. (await _desks.GetAllAsync(cancellationToken)).OrderBy(desk => desk.Name, StringComparer.OrdinalIgnoreCase).Select(desk => new CoverageFilterChoice(desk.ItemId, desk.Name))];
}

internal sealed class TicketTypeCoverageFilter : ICoverageSubjectFilter
{
    private readonly TicketCoverageSubjects _subjects;
    private readonly IContentDefinitionManager _definitions;

    public TicketTypeCoverageFilter(TicketCoverageSubjects subjects, IContentDefinitionManager definitions)
    {
        _subjects = subjects;
        _definitions = definitions;
    }

    public string Kind => TicketCoverageFilters.TicketType;

    public bool IgnoreCase => true;

    public async Task<string> GetValueAsync(RecordRef subject, CancellationToken cancellationToken = default)
        => (await _subjects.GetAsync(subject, cancellationToken))?.ContentType;

    public async Task<IReadOnlyList<CoverageFilterChoice>> ListChoicesAsync(CancellationToken cancellationToken = default)
        => [.. (await _definitions.ListTypeDefinitionsAsync())
            .Where(type => type.Parts.Any(part => string.Equals(part.PartDefinition.Name, nameof(TicketPart), StringComparison.Ordinal)))
            .OrderBy(type => type.DisplayName, StringComparer.OrdinalIgnoreCase)
            .Select(type => new CoverageFilterChoice(type.Name, type.DisplayName))];
}

internal sealed class TicketCategoryCoverageFilter : ICoverageSubjectFilter
{
    private readonly TicketCoverageSubjects _subjects;

    public TicketCategoryCoverageFilter(TicketCoverageSubjects subjects)
    {
        _subjects = subjects;
    }

    public string Kind => TicketCoverageFilters.Category;

    public bool IgnoreCase => false;

    public async Task<string> GetValueAsync(RecordRef subject, CancellationToken cancellationToken = default)
        => (await _subjects.GetAsync(subject, cancellationToken))?.CategoryId;

    public Task<IReadOnlyList<CoverageFilterChoice>> ListChoicesAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<CoverageFilterChoice>>([]);
}

/// <summary>
/// Reads an agreement's ticket terms as coverage rules until its rules are written and verified (decision D-19).
/// </summary>
internal sealed class TicketCoverageFallback : IAgreementCoverageFallback
{
    public IReadOnlyList<CoverageRule> GetRules(Agreement agreement)
        => agreement.TryGet<TicketAgreementTerms>(out var terms) ? TicketCoverageFilters.RulesOf(terms) : [];
}
