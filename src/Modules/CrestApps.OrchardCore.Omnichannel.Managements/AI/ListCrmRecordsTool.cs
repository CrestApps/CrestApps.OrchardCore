using System.Linq.Expressions;
using System.Text.Json;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.Omnichannel.Core.Indexes;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Managements.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Contents;
using OrchardCore.Modules;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Omnichannel.Managements.AI;

/// <summary>
/// Lists the CRM's leads, opportunities or contacts with the filters of the CRM lists: a lead's status, source, list,
/// owner, rating and whether it was converted (the same terms the leads list reads, through
/// <see cref="LeadListTermPredicates"/>); an opportunity's stage, account, owner and whether it is closed or won; a
/// contact's phone number in any format, e-mail address or account. Only the content types the caller may view are
/// listed, as the content lists show them.
/// </summary>
internal sealed class ListCrmRecordsTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listCrmRecords";

    private const string _lead = "lead";
    private const string _opportunity = "opportunity";
    private const string _contact = "contact";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "kind": {
          "type": "string",
          "enum": ["lead", "opportunity", "contact"],
          "description": "What to list."
        },
        "query": {
          "type": "string",
          "description": "Only records whose name contains this text."
        },
        "status": {
          "type": "string",
          "description": "For leads: the lead status, by name or ID (see listRecords with the kind leadStatus)."
        },
        "converted": {
          "type": "boolean",
          "description": "For leads: only converted (true) or not converted (false) leads."
        },
        "source": {
          "type": "string",
          "description": "For leads: the lead source, by name or ID."
        },
        "list": {
          "type": "string",
          "description": "For leads: the import list name."
        },
        "rating": {
          "type": "string",
          "description": "For leads: the rating, such as Hot."
        },
        "owner": {
          "type": "string",
          "description": "For leads and opportunities: the owner's user name or user ID."
        },
        "stage": {
          "type": "string",
          "description": "For opportunities: the stage, by name or ID (see listRecords with the kind opportunityStage)."
        },
        "closed": {
          "type": "boolean",
          "description": "For opportunities: only closed (true) or open (false) ones."
        },
        "won": {
          "type": "boolean",
          "description": "For opportunities: only won (true) or not won (false) ones."
        },
        "accountContentItemId": {
          "type": "string",
          "description": "For opportunities: those of this account. For contacts: the contacts this account holds."
        },
        "phoneNumber": {
          "type": "string",
          "description": "For contacts and leads: a phone number in any format, such as (702) 555-0104 or +17025550104; matches any of the record's numbers that start with it."
        },
        "email": {
          "type": "string",
          "description": "For contacts and leads: the primary e-mail address."
        },
        "page": {
          "type": "integer",
          "minimum": 1,
          "description": "The page to return, from 1."
        },
        "pageSize": {
          "type": "integer",
          "minimum": 1,
          "maximum": 50,
          "description": "How many records a page holds, at most 50. Defaults to 20."
        }
      },
      "required": ["kind"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Lists leads (status, source, list, owner, rating, converted), opportunities (stage, closed, won, account, owner) or contacts (phone number in any format, e-mail, account), with paging. Use it to find a record's content item ID.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>()
    {
        ["Strict"] = false,
    };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;
        var caller = AIModuleTools.GetCaller(services);
        var authorizationService = services.GetRequiredService<IAuthorizationService>();

        if (caller is null || !await authorizationService.AuthorizeAsync(caller, CommonPermissions.ListContent))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var kind = AIModuleTools.ReadString(arguments, "kind")?.ToLowerInvariant();
        var typeProvider = services.GetRequiredService<OmnichannelContentTypeProvider>();

        var kindTypes = kind switch
        {
            _lead => await typeProvider.GetLeadContentTypesAsync(),
            _opportunity => await typeProvider.GetOpportunityContentTypesAsync(),
            _contact => await typeProvider.GetContactKindContentTypesAsync(),
            _ => null,
        };

        if (kindTypes is null)
        {
            return "Nothing was listed: kind must be lead, opportunity or contact.";
        }

        // Passing no owner asks whether the caller may view the records of others, as the content list's type term does.
        var types = new List<string>();

        foreach (var type in kindTypes)
        {
            if (await authorizationService.AuthorizeContentTypeAsync(caller, CommonPermissions.ViewContent, type, owner: null))
            {
                types.Add(type);
            }
        }

        if (types.Count == 0)
        {
            return kindTypes.Count == 0
                ? $"Nothing was listed: the site has no {kind} content type."
                : AIToolCallerAuthorization.NotAllowedMessage;
        }

        var (page, pageSize) = AIModuleTools.ReadPaging(arguments);
        var session = services.GetRequiredService<ISession>();
        var (error, contentItemIds) = await FindAsync(services, session, arguments, kind, [.. types]);

        if (error is not null)
        {
            return $"Nothing was listed: {error}";
        }

        var query = session.Query<ContentItem, ContentItemIndex>(index => index.Latest && index.ContentType.IsIn(types));
        query = ApplyName(query, AIModuleTools.ReadString(arguments, "query"));

        if (contentItemIds is not null)
        {
            if (contentItemIds.Length == 0)
            {
                return AIModuleTools.Json(new { kind, items = Array.Empty<object>(), total = 0, page, pageSize, truncated = false });
            }

            query = query.Where(index => index.ContentItemId.IsIn(contentItemIds));
        }

        var ordered = query.OrderByDescending(index => index.CreatedUtc).ThenBy(index => index.Id);
        var total = await ordered.CountAsync(cancellationToken);
        var items = await ordered.Skip((page - 1) * pageSize).Take(pageSize).ListAsync(cancellationToken);
        var described = new List<object>();

        foreach (var item in items)
        {
            described.Add(await DescribeAsync(services, item));
        }

        return AIModuleTools.Json(new
        {
            kind,
            items = described,
            total,
            page,
            pageSize,
            truncated = page * pageSize < total,
        });
    }

    private static IQuery<ContentItem, ContentItemIndex> ApplyName(IQuery<ContentItem, ContentItemIndex> query, string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return query;
        }

        var name = text.Trim();

        return query.Where(index => index.DisplayText.Contains(name));
    }

    // The ids of the records the kind's filters match, or null when no filter of the kind was given.
    private static async Task<(string Error, string[] Ids)> FindAsync(IServiceProvider services, ISession session, AIFunctionArguments arguments, string kind, string[] types)
    {
        return kind switch
        {
            _lead => await FindLeadsAsync(services, session, arguments, types),
            _opportunity => await FindOpportunitiesAsync(services, session, arguments, types),
            _ => await FindContactsAsync(services, session, arguments, types),
        };
    }

    private static async Task<(string Error, string[] Ids)> FindLeadsAsync(IServiceProvider services, ISession session, AIFunctionArguments arguments, string[] types)
    {
        var predicates = new List<Expression<Func<LeadIndex, bool>>>();

        foreach (var (argument, term) in new[]
        {
            ("status", LeadListTermPredicates.LeadStatusTermName),
            ("source", LeadListTermPredicates.SourceTermName),
            ("list", LeadListTermPredicates.ListTermName),
            ("owner", LeadListTermPredicates.OwnerTermName),
            ("rating", LeadListTermPredicates.RatingTermName),
        })
        {
            var value = AIModuleTools.ReadString(arguments, argument);

            if (value is not null)
            {
                predicates.Add(await LeadListTermPredicates.BuildAsync(term, value, services));
            }
        }

        if (TryReadBool(arguments, "converted", out var converted))
        {
            predicates.Add(index => index.IsConverted == converted);
        }

        var (error, contactIds) = await FindByContactMethodsAsync(session, arguments, types);

        if (error is not null)
        {
            return (error, null);
        }

        if (predicates.Count == 0)
        {
            return (null, contactIds);
        }

        var query = session.QueryIndex<LeadIndex>(index => index.Latest && index.ContentType.IsIn(types));

        foreach (var predicate in predicates)
        {
            query = query.Where(predicate);
        }

        var ids = (await query.ListAsync()).Select(index => index.ContentItemId);

        return (null, Intersect(ids, contactIds));
    }

    private static async Task<(string Error, string[] Ids)> FindOpportunitiesAsync(IServiceProvider services, ISession session, AIFunctionArguments arguments, string[] types)
    {
        var predicates = new List<Expression<Func<OpportunityIndex, bool>>>();
        var stage = AIModuleTools.ReadString(arguments, "stage");

        if (stage is not null)
        {
            var stageId = await LeadListTermPredicates.ResolveCatalogIdAsync<OpportunityStage>(stage, services);
            predicates.Add(index => index.StageId == stageId);
        }

        if (TryReadBool(arguments, "closed", out var closed))
        {
            predicates.Add(index => index.IsClosed == closed);
        }

        if (TryReadBool(arguments, "won", out var won))
        {
            predicates.Add(index => index.IsWon == won);
        }

        var accountId = AIModuleTools.ReadString(arguments, "accountContentItemId");

        if (accountId is not null)
        {
            predicates.Add(index => index.AccountContentItemId == accountId);
        }

        var owner = AIModuleTools.ReadString(arguments, "owner");

        if (owner is not null)
        {
            var user = await ActivityArguments.FindUserAsync(services, owner);

            if (user is null)
            {
                return ($"no user has the ID or user name '{owner}'.", null);
            }

            var ownerId = user.Value.Id;
            predicates.Add(index => index.OwnerId == ownerId);
        }

        if (predicates.Count == 0)
        {
            return (null, null);
        }

        var query = session.QueryIndex<OpportunityIndex>(index => index.Latest && index.ContentType.IsIn(types));

        foreach (var predicate in predicates)
        {
            query = query.Where(predicate);
        }

        return (null, (await query.ListAsync()).Select(index => index.ContentItemId).Distinct(StringComparer.Ordinal).ToArray());
    }

    private static async Task<(string Error, string[] Ids)> FindContactsAsync(IServiceProvider services, ISession session, AIFunctionArguments arguments, string[] types)
    {
        var (error, ids) = await FindByContactMethodsAsync(session, arguments, types);

        if (error is not null)
        {
            return (error, null);
        }

        var accountId = AIModuleTools.ReadString(arguments, "accountContentItemId");

        if (accountId is null)
        {
            return (null, ids);
        }

        var account = await services.GetRequiredService<IContentManager>().GetAsync(accountId, VersionOptions.Latest);

        if (account is null)
        {
            return ($"no account has the ID '{accountId}'.", null);
        }

        return (null, Intersect(await CrmAccountActivities.GetMemberIdsAsync(session, accountId), ids));
    }

    // The contacts or leads with a number starting with the phone number given, or with the e-mail address given.
    private static async Task<(string Error, string[] Ids)> FindByContactMethodsAsync(ISession session, AIFunctionArguments arguments, string[] types)
    {
        string[] ids = null;
        var phoneNumber = AIModuleTools.ReadString(arguments, "phoneNumber");

        if (phoneNumber is not null)
        {
            if (!PhoneNumberSearchTerm.TryParse(phoneNumber, out var searchTerm))
            {
                return ("phoneNumber must have at least one digit.", null);
            }

            var numbers = await session.QueryIndex(OmnichannelContactPhonePredicates.SearchBoxNumberMatch(searchTerm)).ListAsync();

            ids = numbers
                .Where(number => number.Latest && types.Contains(number.ContentType, StringComparer.Ordinal))
                .Select(number => number.ContentItemId)
                .Distinct(StringComparer.Ordinal)
                .ToArray();
        }

        var email = AIModuleTools.ReadString(arguments, "email");

        if (email is not null)
        {
            var normalized = EmailAddresses.Normalize(email);
            var emailIds = (await session.QueryIndex<OmnichannelContactIndex>(index => index.Latest && index.NormalizedPrimaryEmailAddress == normalized && index.ContentType.IsIn(types)).ListAsync())
                .Select(index => index.ContentItemId);

            ids = Intersect(emailIds, ids);
        }

        return (null, ids);
    }

    private static string[] Intersect(IEnumerable<string> ids, string[] others)
        => others is null
            ? ids.Distinct(StringComparer.Ordinal).ToArray()
            : ids.Intersect(others, StringComparer.Ordinal).ToArray();

    private static bool TryReadBool(AIFunctionArguments arguments, string key, out bool value)
    {
        value = false;

        if (!arguments.TryGetValue(key, out var raw) || raw is null)
        {
            return false;
        }

        switch (raw)
        {
            case bool flag:
                value = flag;
                return true;
            case JsonElement { ValueKind: JsonValueKind.True }:
                value = true;
                return true;
            case JsonElement { ValueKind: JsonValueKind.False }:
                return true;
            case JsonElement { ValueKind: JsonValueKind.String } element when bool.TryParse(element.GetString(), out var parsed):
                value = parsed;
                return true;
            case string text when bool.TryParse(text, out var parsed):
                value = parsed;
                return true;
            default:
                return false;
        }
    }

    private static async Task<object> DescribeAsync(IServiceProvider services, ContentItem item)
    {
        var localClock = services.GetService<ILocalClock>();
        object lead = null;
        object opportunity = null;

        if (item.TryGet<LeadPart>(out var leadPart))
        {
            lead = new
            {
                statusId = leadPart.StatusId,
                company = leadPart.Company?.Text,
                listName = leadPart.ListName?.Text,
                rating = leadPart.Rating?.Text,
                sourceId = leadPart.Source?.ContentItemIds?.FirstOrDefault(),
                ownerUserIds = leadPart.Owner?.UserIds,
                converted = leadPart.IsConverted,
                convertedContactItemId = leadPart.IsConverted ? leadPart.ConvertedContactItemId : null,
            };
        }

        if (item.TryGet<OpportunityPart>(out var opportunityPart))
        {
            opportunity = new
            {
                stageId = opportunityPart.StageId,
                closed = opportunityPart.IsClosed,
                won = opportunityPart.IsWon,
                probability = opportunityPart.Probability,
                amount = opportunityPart.Amount?.Value,
                closeDate = opportunityPart.CloseDate?.Value?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                ownerUserIds = opportunityPart.Owner?.UserIds,
                primaryContactItemId = opportunityPart.PrimaryContact?.ContentItemIds?.FirstOrDefault(),
                campaignId = opportunityPart.CampaignId,
            };
        }

        object contact = null;

        if (item.TryGet<OmnichannelContactPart>(out var contactPart))
        {
            var methods = services.GetService<IContactMethodsAccessor>()?.Get(item);

            contact = new
            {
                timeZoneId = contactPart.TimeZoneId,
                doNotCall = contactPart.DoNotCall,
                doNotSms = contactPart.DoNotSms,
                doNotEmail = contactPart.DoNotEmail,
                phoneNumbers = methods?.PhoneNumbers?.Select(phone => new { number = phone.PhoneNumber, type = phone.Type }),
                emailAddresses = methods?.EmailAddresses?.Select(email => email.Email),
            };
        }

        return new
        {
            contentItemId = item.ContentItemId,
            contentType = item.ContentType,
            name = item.DisplayText,
            published = item.Published,
            created = await AIModuleTools.ToLocalAsync(localClock, item.CreatedUtc),
            lead,
            opportunity,
            contact,
        };
    }
}
