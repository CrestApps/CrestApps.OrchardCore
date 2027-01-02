using System.Linq.Expressions;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.Omnichannel.Core.Indexes;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Managements.Services;
using CrestApps.OrchardCore.Staff.Core.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Lists.Indexes;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Omnichannel.Managements.AI;

/// <summary>
/// Lists the CRM's leads, opportunities, contacts or accounts with the filters of the CRM's lists. Only published records
/// the caller may open are listed.
/// </summary>
internal sealed class ListCrmRecordsTool : SignedInAITool
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listCrmRecords";

    // The numbers a part of a phone number can match. A search that finds more is too wide to be one person.
    private const int MaxPhoneMatches = 200;

    // The accounts one word of a search is looked for in.
    private const int MaxAccountMatches = 200;

    private static readonly Dictionary<string, string[]> _filters = new(StringComparer.Ordinal)
    {
        ["status"] = [CrmRecordTypes.Lead],
        ["converted"] = [CrmRecordTypes.Lead],
        ["source"] = [CrmRecordTypes.Lead],
        ["listName"] = [CrmRecordTypes.Lead],
        ["rating"] = [CrmRecordTypes.Lead],
        ["owner"] = [CrmRecordTypes.Lead, CrmRecordTypes.Opportunity],
        ["stage"] = [CrmRecordTypes.Opportunity],
        ["closed"] = [CrmRecordTypes.Opportunity],
        ["won"] = [CrmRecordTypes.Opportunity],
        ["accountId"] = [CrmRecordTypes.Opportunity, CrmRecordTypes.Contact],
        ["phoneNumber"] = [CrmRecordTypes.Lead, CrmRecordTypes.Contact],
        ["email"] = [CrmRecordTypes.Lead, CrmRecordTypes.Contact],
    };

    private static readonly JsonElement _schema = Schema(
        """
        {
          "type": "object",
          "properties": {
            "kind": {
              "type": "string",
              "enum": ["lead", "opportunity", "contact", "account"],
              "description": "lead: people who are not customers yet. opportunity: deals. contact: people at a customer. account: the companies."
            },
            "search": { "type": "string", "description": "Words of the name, in any order. A record is listed when its name has all of them; the words may also be in the name of the account an opportunity or contact belongs to. A lead isn't found by its company." },
            "status": { "type": "string", "description": "For leads: the status, by name or ID." },
            "converted": { "type": "boolean", "description": "For leads: true for the ones that became contacts, false for the others." },
            "source": { "type": "string", "description": "For leads: where they came from, by name or ID." },
            "listName": { "type": "string", "description": "For leads: the list they were imported with." },
            "rating": { "type": "string", "description": "For leads: the rating, such as Hot." },
            "owner": { "type": "string", "description": "For leads and opportunities: who owns them, by name, user name or email address; 'me' for the signed-in user." },
            "stage": { "type": "string", "description": "For opportunities: the stage, by name or ID." },
            "closed": { "type": "boolean", "description": "For opportunities: true for closed ones, false for open ones." },
            "won": { "type": "boolean", "description": "For opportunities: true for the ones that were won." },
            "accountId": { "type": "string", "description": "For opportunities and contacts: those of this account, by its ID from listCrmRecords." },
            "phoneNumber": { "type": "string", "description": "For leads and contacts: a phone number or how it starts, in any format." },
            "email": { "type": "string", "description": "For leads and contacts: the primary email address." },
            "page": { "type": "integer", "description": "The page, from 1." },
            "pageSize": { "type": "integer", "description": "How many a page has, at most 50. 20 when left out." }
          },
          "required": ["kind"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Finds leads, opportunities, contacts or accounts of the CRM by name, phone number, email, status, stage, owner or account, and returns their IDs, status or stage, owner, account, phone numbers and email addresses. When several records have the name the user gave, tell the user and let them choose.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override string Refused => "Nothing was listed";

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var kind = AIModuleTools.ReadString(arguments, "kind")?.ToLowerInvariant();
        var (all, own) = await services.GetRequiredService<CrmRecordTypes>().GetListedAsync(caller, kind);

        foreach (var (name, kinds) in _filters)
        {
            if (AIModuleTools.ReadString(arguments, name) is not null && !kinds.Contains(kind))
            {
                return Refuse($"{name} is a filter for records of the kind {string.Join(" and ", kinds)}, not {kind}.");
            }
        }

        var (page, pageSize) = AIModuleTools.ReadPaging(arguments);

        // The latest search's. Cut words are ones so many accounts have that not all of them were looked through.
        var cutWords = new List<string>();
        var ((total, items, problem), note) = await ClosestSearch.RunAsync(
            AIModuleTools.ReadString(arguments, "search")?.Replace(',', ' '),
            text => SearchAsync(services, arguments, caller, new RecordSearch(kind, all, own, text, page, pageSize, cutWords), cancellationToken),
            found => found.Total);

        if (problem is not null)
        {
            return Refuse(problem);
        }

        return AIModuleTools.Json(new
        {
            kind,
            items = await CrmRecordDescriber.DescribeAsync(services, items, caller, cancellationToken),
            total,
            page,
            pageSize,
            truncated = page * pageSize < total,
            note = ClosestSearch.JoinNotes(note, cutWords.Count > 0
                ? $"More than {MaxAccountMatches} accounts have '{string.Join("' or '", cutWords)}' in their name, so records found only by their account may be missing. Search for more of the account's name."
                : null),
        });
    }

    private static async Task<(int Total, ContentItem[] Items, string Problem)> SearchAsync(IServiceProvider services, AIFunctionArguments arguments, ClaimsPrincipal caller, RecordSearch search, CancellationToken cancellationToken)
    {
        var (kind, all, own, text, page, pageSize, cutWords) = search;
        var userId = UserIdOf(caller);
        var query = services.GetRequiredService<ISession>()
            .Query<ContentItem, ContentItemIndex>(index => index.Published && (index.ContentType.IsIn(all) || (index.ContentType.IsIn(own) && index.Owner == userId)));

        foreach (var readable in await GetReadablePredicatesAsync(services, caller, cancellationToken))
        {
            query = query.Where(readable);
        }

        IQuery<ContentItem> filtered = query;
        var words = (text ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        cutWords.Clear();

        foreach (var word in words)
        {
            filtered = await MatchWordAsync(services, kind, word, filtered, cutWords, caller, cancellationToken);
        }

        foreach (var apply in new Func<IServiceProvider, AIFunctionArguments, ClaimsPrincipal, IQuery<ContentItem>, CancellationToken, Task<(IQuery<ContentItem> Query, string Problem)>>[] { FilterLeadsAsync, FilterOpportunitiesAsync, FilterContactsAsync })
        {
            var (next, problem) = await apply(services, arguments, caller, filtered, cancellationToken);

            if (problem is not null)
            {
                return (0, [], problem);
            }

            filtered = next;
        }

        var ordered = words.Length > 0
            ? filtered.With<ContentItemIndex>().OrderBy(index => index.DisplayText).ThenBy(index => index.Id)
            : filtered.With<ContentItemIndex>().OrderByDescending(index => index.CreatedUtc).ThenBy(index => index.Id);

        return (await ordered.CountAsync(cancellationToken), (await ordered.Skip((page - 1) * pageSize).Take(pageSize).ListAsync(cancellationToken)).ToArray(), null);
    }

    // People call a deal or a contact by the customer it belongs to ("the Granite Peak deal"), so a word may also be in the
    // name of its account, when the caller may see that account.
    private static async Task<IQuery<ContentItem>> MatchWordAsync(IServiceProvider services, string kind, string word, IQuery<ContentItem> query, List<string> cutWords, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (kind is not CrmRecordTypes.Opportunity and not CrmRecordTypes.Contact)
        {
            return query.With<ContentItemIndex>(index => index.DisplayText.Contains(word));
        }

        var (all, own) = await services.GetRequiredService<CrmRecordTypes>().GetListedAsync(caller, CrmRecordTypes.Account);
        var userId = UserIdOf(caller);
        var accounts = services.GetRequiredService<ISession>()
            .QueryIndex<ContentItemIndex>(index => index.Published && (index.ContentType.IsIn(all) || (index.ContentType.IsIn(own) && index.Owner == userId)) && index.DisplayText.Contains(word));

        foreach (var readable in await GetReadablePredicatesAsync(services, caller, cancellationToken))
        {
            accounts = accounts.Where(readable);
        }

        var accountIds = (await accounts.OrderBy(index => index.DisplayText).ThenBy(index => index.Id).Take(MaxAccountMatches + 1).ListAsync(cancellationToken))
            .Select(index => index.ContentItemId)
            .ToArray();

        if (accountIds.Length > MaxAccountMatches)
        {
            cutWords.Add(word);
            accountIds = accountIds[..MaxAccountMatches];
        }

        if (accountIds.Length == 0)
        {
            return query.With<ContentItemIndex>(index => index.DisplayText.Contains(word));
        }

        // Found through a list of IDs, not a join: a contact without an account has no row to join, and would be left out.
        return kind == CrmRecordTypes.Opportunity
            ? query.With<ContentItemIndex>(index => index.DisplayText.Contains(word) ||
                index.ContentItemId.IsIn<OpportunityIndex>(row => row.ContentItemId, row => row.Published && row.AccountContentItemId.IsIn(accountIds)))
            : query.With<ContentItemIndex>(index => index.DisplayText.Contains(word) ||
                index.ContentItemId.IsIn<ContainedPartIndex>(row => row.ContentItemId, row => row.Published && row.ListContentItemId.IsIn(accountIds)));
    }

    private static async Task<IReadOnlyList<Expression<Func<ContentItemIndex, bool>>>> GetReadablePredicatesAsync(IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var predicates = new List<Expression<Func<ContentItemIndex, bool>>>();

        foreach (var restriction in services.GetServices<IContentListRestriction>())
        {
            if (await restriction.GetReadablePredicateAsync(caller, cancellationToken) is { } readable)
            {
                predicates.Add(readable);
            }
        }

        return predicates;
    }

    private static async Task<(IQuery<ContentItem> Query, string Problem)> FilterLeadsAsync(IServiceProvider services, AIFunctionArguments arguments, ClaimsPrincipal caller, IQuery<ContentItem> query, CancellationToken cancellationToken)
    {
        if (!AIModuleTools.TryReadBool(arguments, "converted", out var converted))
        {
            return (query, "converted must be true or false.");
        }

        var isLead = string.Equals(AIModuleTools.ReadString(arguments, "kind"), CrmRecordTypes.Lead, StringComparison.OrdinalIgnoreCase);

        if (!isLead)
        {
            return (query, null);
        }

        if (converted is { } isConverted)
        {
            query = query.With<LeadIndex>(index => index.IsConverted == isConverted);
        }

        if (AIModuleTools.ReadString(arguments, "status") is { } status)
        {
            var (statusId, problem) = await CrmRecordArguments.FindLeadStatusAsync(services, status);

            if (problem is not null)
            {
                return (query, problem);
            }

            query = query.With<LeadIndex>(index => index.StatusId == statusId);
        }

        if (AIModuleTools.ReadString(arguments, "source") is { } source)
        {
            var (sourceId, problem) = await CrmRecordArguments.FindLeadSourceAsync(services, source);

            if (problem is not null)
            {
                return (query, problem);
            }

            query = query.With<LeadIndex>(index => index.SourceId == sourceId);
        }

        if (AIModuleTools.ReadString(arguments, "rating") is { } rating)
        {
            var (value, problem) = await CrmRecordArguments.FindRatingAsync(services, rating);

            if (problem is not null)
            {
                return (query, problem);
            }

            query = query.With<LeadIndex>(index => index.Rating == value);
        }

        if (AIModuleTools.ReadString(arguments, "listName") is { } listName)
        {
            query = query.With<LeadIndex>(index => index.ListName == listName);
        }

        if (AIModuleTools.ReadString(arguments, "owner") is { } owner)
        {
            var (person, problem) = await services.GetRequiredService<PersonLookup>().FindPersonAsync(owner, caller, cancellationToken);

            if (problem is not null)
            {
                return (query, problem);
            }

            query = query.With<LeadIndex>(index => index.OwnerId == person.UserId);
        }

        return (query, null);
    }

    private static async Task<(IQuery<ContentItem> Query, string Problem)> FilterOpportunitiesAsync(IServiceProvider services, AIFunctionArguments arguments, ClaimsPrincipal caller, IQuery<ContentItem> query, CancellationToken cancellationToken)
    {
        if (!AIModuleTools.TryReadBool(arguments, "closed", out var closed) || !AIModuleTools.TryReadBool(arguments, "won", out var won))
        {
            return (query, "closed and won must be true or false.");
        }

        if (!string.Equals(AIModuleTools.ReadString(arguments, "kind"), CrmRecordTypes.Opportunity, StringComparison.OrdinalIgnoreCase))
        {
            return (query, null);
        }

        if (closed is { } isClosed)
        {
            query = query.With<OpportunityIndex>(index => index.IsClosed == isClosed);
        }

        if (won is { } isWon)
        {
            query = query.With<OpportunityIndex>(index => index.IsWon == isWon);
        }

        if (AIModuleTools.ReadString(arguments, "stage") is { } stage)
        {
            var (stageId, problem) = CrmRecordArguments.FindStage(await services.GetRequiredService<INamedCatalog<OpportunityStage>>().GetAllAsync(cancellationToken), stage);

            if (problem is not null)
            {
                return (query, problem);
            }

            query = query.With<OpportunityIndex>(index => index.StageId == stageId);
        }

        if (AIModuleTools.ReadString(arguments, "accountId") is { } accountId)
        {
            query = query.With<OpportunityIndex>(index => index.AccountContentItemId == accountId);
        }

        if (AIModuleTools.ReadString(arguments, "owner") is { } owner)
        {
            var (person, problem) = await services.GetRequiredService<PersonLookup>().FindPersonAsync(owner, caller, cancellationToken);

            if (problem is not null)
            {
                return (query, problem);
            }

            query = query.With<OpportunityIndex>(index => index.OwnerId == person.UserId);
        }

        return (query, null);
    }

    private static async Task<(IQuery<ContentItem> Query, string Problem)> FilterContactsAsync(IServiceProvider services, AIFunctionArguments arguments, ClaimsPrincipal caller, IQuery<ContentItem> query, CancellationToken cancellationToken)
    {
        if (AIModuleTools.ReadString(arguments, "phoneNumber") is { } phoneNumber)
        {
            if (!PhoneNumberSearchTerm.TryParse(phoneNumber, out var term))
            {
                return (query, "phoneNumber must have at least one digit.");
            }

            Expression<Func<OmnichannelContactPhoneNumberIndex, bool>> matches = OmnichannelContactPhonePredicates.SearchBoxNumberMatch(term);
            var rows = (await services.GetRequiredService<ISession>().QueryIndex(matches).Where(index => index.Published).Take(MaxPhoneMatches + 1).ListAsync(cancellationToken)).ToArray();

            // Counted before the numbers of one person are put together: a cut list must not look whole.
            if (rows.Length > MaxPhoneMatches)
            {
                return (query, "too many phone numbers start with that. Give more of its digits.");
            }

            var ids = rows.Select(index => index.ContentItemId).Distinct(StringComparer.Ordinal).ToArray();

            query = query.With<ContentItemIndex>(index => index.ContentItemId.IsIn(ids));
        }

        if (AIModuleTools.ReadString(arguments, "email") is { } email)
        {
            var normalized = EmailAddresses.Normalize(email);

            query = query.With<OmnichannelContactIndex>(index => index.NormalizedPrimaryEmailAddress == normalized);
        }

        if (AIModuleTools.ReadString(arguments, "accountId") is { } accountId &&
            string.Equals(AIModuleTools.ReadString(arguments, "kind"), CrmRecordTypes.Contact, StringComparison.OrdinalIgnoreCase))
        {
            query = query.With<ContainedPartIndex>(index => index.ListContentItemId == accountId);
        }

        return (query, null);
    }

    private sealed record RecordSearch(string Kind, string[] All, string[] Own, string Text, int Page, int PageSize, List<string> CutWords);
}
