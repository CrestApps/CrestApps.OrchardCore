using System.Globalization;
using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Managements.Services;
using CrestApps.OrchardCore.Staff.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Lists.Models;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Omnichannel.Managements.AI;

/// <summary>
/// Describes leads, opportunities, contacts and accounts for a tool's answer, with the names of what they point to: the
/// status or stage, the owner, the account and the contact, where the caller may view it.
/// </summary>
internal static class CrmRecordDescriber
{
    /// <summary>
    /// Describes records.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="items">The records.</param>
    /// <param name="caller">The caller.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The descriptions, in the order of the records.</returns>
    public static async Task<IReadOnlyList<object>> DescribeAsync(IServiceProvider services, IReadOnlyCollection<ContentItem> items, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (items.Count == 0)
        {
            return [];
        }

        var statuses = items.Any(item => item.Has<LeadPart>())
            ? (await services.GetRequiredService<INamedCatalog<LeadStatus>>().GetAllAsync(cancellationToken)).ToDictionary(status => status.ItemId, status => status.Name, StringComparer.Ordinal)
            : [];
        var sources = items.Any(item => item.Has<LeadPart>())
            ? await services.GetRequiredService<LeadSourceProvider>().GetNamesAsync()
            : new Dictionary<string, string>();
        var stages = items.Any(item => item.Has<OpportunityPart>())
            ? (await services.GetRequiredService<INamedCatalog<OpportunityStage>>().GetAllAsync(cancellationToken)).ToDictionary(stage => stage.ItemId, stage => stage.Name, StringComparer.Ordinal)
            : [];
        var owners = (await services.GetRequiredService<PersonLookup>().GetPeopleAsync(items.Select(OwnerIdOf).Where(id => id is not null).Distinct(StringComparer.Ordinal), cancellationToken))
            .ToDictionary(person => person.UserId, person => string.IsNullOrWhiteSpace(person.DisplayName) ? person.UserName : person.DisplayName, StringComparer.Ordinal);
        var linked = await GetLinkedNamesAsync(services, items, caller);
        var described = new List<object>();

        foreach (var item in items)
        {
            described.Add(await DescribeAsync(services, item, statuses, sources, stages, owners, linked));
        }

        return described;
    }

    private static async Task<object> DescribeAsync(
        IServiceProvider services,
        ContentItem item,
        Dictionary<string, string> statuses,
        IReadOnlyDictionary<string, string> sources,
        Dictionary<string, string> stages,
        Dictionary<string, string> owners,
        Dictionary<string, string> linked)
    {
        item.TryGet<LeadPart>(out var lead);
        item.TryGet<OpportunityPart>(out var opportunity);
        item.TryGet<OmnichannelContactPart>(out var contact);

        var methods = contact is null ? null : services.GetRequiredService<IContactMethodsAccessor>().Get(item);

        return new
        {
            id = item.ContentItemId,
            contentType = item.ContentType,
            name = item.DisplayText,
            account = Link(AccountIdOf(item), linked),
            owner = Name(OwnerIdOf(item), owners),
            status = Name(lead?.StatusId, statuses),
            company = lead?.Company.GetTrimmedText(),
            source = Name(lead?.Source.GetFirstContentItemId(), sources),
            listName = lead?.ListName.GetTrimmedText(),
            rating = lead?.Rating.GetTrimmedText(),
            converted = lead?.IsConverted,
            becameContact = Link(lead?.ConvertedContactItemId, linked),
            stage = Name(opportunity?.StageId, stages),
            closed = opportunity?.IsClosed,
            won = opportunity?.IsWon,
            probability = opportunity?.Probability,
            amount = opportunity?.Amount?.Value,
            closeDate = opportunity?.CloseDate?.Value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            primaryContact = Link(opportunity?.PrimaryContact.GetFirstContentItemId(), linked),
            phoneNumbers = methods?.PhoneNumbers?.Select(phone => new { number = phone.PhoneNumber, type = phone.Type }),
            emailAddresses = methods?.EmailAddresses?.Select(email => email.Email),
            doNotCall = contact?.DoNotCall,
            doNotSms = contact?.DoNotSms,
            doNotEmail = contact?.DoNotEmail,
            timeZoneId = contact?.TimeZoneId,
            created = await AIModuleTools.ToLocalAsync(services.GetRequiredService<ILocalClock>(), item.CreatedUtc),
        };
    }

    private static async Task<Dictionary<string, string>> GetLinkedNamesAsync(IServiceProvider services, IReadOnlyCollection<ContentItem> items, ClaimsPrincipal caller)
    {
        var ids = items
            .SelectMany(LinksOf)
            .Where(id => !string.IsNullOrEmpty(id))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var names = new Dictionary<string, string>(StringComparer.Ordinal);

        if (ids.Length == 0)
        {
            return names;
        }

        var authorizationService = services.GetRequiredService<IAuthorizationService>();

        foreach (var item in await services.GetRequiredService<IContentManager>().GetAsync(ids, VersionOptions.Latest))
        {
            if (await authorizationService.AuthorizeAsync(caller, CommonPermissions.ViewContent, item))
            {
                names[item.ContentItemId] = item.DisplayText;
            }
        }

        return names;
    }

    private static IEnumerable<string> LinksOf(ContentItem item)
    {
        yield return AccountIdOf(item);

        if (item.TryGet<LeadPart>(out var lead))
        {
            yield return lead.ConvertedContactItemId;
        }

        if (item.TryGet<OpportunityPart>(out var opportunity))
        {
            yield return opportunity.PrimaryContact.GetFirstContentItemId();
        }
    }

    private static string AccountIdOf(ContentItem item)
        => item.TryGet<ContainedPart>(out var contained) ? contained.ListContentItemId : null;

    private static string OwnerIdOf(ContentItem item)
        => item.TryGet<LeadPart>(out var lead)
            ? lead.Owner.GetFirstUserId()
            : item.TryGet<OpportunityPart>(out var opportunity) ? opportunity.Owner.GetFirstUserId() : null;

    private static string Name(string id, IReadOnlyDictionary<string, string> names)
        => string.IsNullOrEmpty(id) ? null : names.TryGetValue(id, out var name) ? name : id;

    private static object Link(string id, Dictionary<string, string> names)
        => string.IsNullOrEmpty(id) || !names.TryGetValue(id, out var name) ? null : new { id, name };
}
