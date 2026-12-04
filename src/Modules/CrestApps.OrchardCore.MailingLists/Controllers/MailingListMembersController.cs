using System.Security.Claims;
using System.Text;
using System.Text.Json;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.MailingLists.Core.Services;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.MailingLists.Services;
using CrestApps.OrchardCore.MailingLists.ViewModels;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Timeline;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Timeline.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Routing;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.MailingLists.Controllers;

/// <summary>
/// The members of a mailing list: the list with its search, status and source filters and bulk actions, a member's page
/// with the evidence of consent and the timeline, and the form that adds a member by hand. Every change goes through
/// <see cref="IMailingListMemberService"/>.
/// </summary>
[Admin]
public sealed class MailingListMembersController : Controller
{
    private const string NotSyncedFilter = "NotSynced";

    // The most sign-up places the filter offers; a list rarely has more than a few.
    private const int MaxSourceNames = 200;

    private static readonly JsonSerializerOptions _exportOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private readonly IMailingListManager _lists;
    private readonly IMailingListMemberStore _members;
    private readonly IMailingListMemberService _memberService;
    private readonly IMailingListProviderResolver _providers;
    private readonly IAuthorizationService _authorizationService;
    private readonly IShapeFactory _shapeFactory;
    private readonly IShellFeaturesManager _shellFeaturesManager;
    private readonly INotifier _notifier;
    private readonly MailingListConsentAddresses _consentAddresses;
    private readonly MailingListConsentProof _consentProof;
    private readonly IEnumerable<IMailingListProfileFieldProvider> _profileFields;
    private readonly IClock _clock;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MailingListMembersController"/> class.
    /// </summary>
    public MailingListMembersController(
        IMailingListManager lists,
        IMailingListMemberStore members,
        IMailingListMemberService memberService,
        IMailingListProviderResolver providers,
        IAuthorizationService authorizationService,
        IShapeFactory shapeFactory,
        IShellFeaturesManager shellFeaturesManager,
        INotifier notifier,
        MailingListConsentAddresses consentAddresses,
        MailingListConsentProof consentProof,
        IEnumerable<IMailingListProfileFieldProvider> profileFields,
        IClock clock,
        IHtmlLocalizer<MailingListMembersController> htmlLocalizer,
        IStringLocalizer<MailingListMembersController> stringLocalizer)
    {
        _lists = lists;
        _members = members;
        _memberService = memberService;
        _providers = providers;
        _authorizationService = authorizationService;
        _shapeFactory = shapeFactory;
        _shellFeaturesManager = shellFeaturesManager;
        _notifier = notifier;
        _consentAddresses = consentAddresses;
        _consentProof = consentProof;
        _profileFields = profileFields;
        _clock = clock;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    // The member's profile fields, named as the features that fill them name them; a field no feature names any more shows
    // its key.
    private IReadOnlyList<KeyValuePair<string, string>> ProfileFields(MailingListMember member)
    {
        if (member.Fields is not { Count: > 0 })
        {
            return [];
        }

        var names = _profileFields
            .SelectMany(provider => provider.GetFields())
            .GroupBy(field => field.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First().DisplayName.Value, StringComparer.OrdinalIgnoreCase);

        return [.. member.Fields
            .Where(field => !string.IsNullOrWhiteSpace(field.Value))
            .OrderBy(field => field.Key, StringComparer.OrdinalIgnoreCase)
            .Select(field => new KeyValuePair<string, string>(names.GetValueOrDefault(field.Key, field.Key), field.Value))];
    }

    /// <summary>
    /// Lists the members of a mailing list.
    /// </summary>
    [Admin("mailing-lists/{listId}/members", "MailingListMembersIndex")]
    public async Task<IActionResult> Index(string listId, MailingListMembersOptions options, PagerParameters pagerParameters, [FromServices] IOptions<PagerOptions> pagerOptions)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MailingListsPermissions.ViewMailingListMembers))
        {
            return Forbid();
        }

        if (string.IsNullOrEmpty(listId) || await _lists.FindByIdAsync(listId) is not { } list)
        {
            return NotFound();
        }

        options ??= new MailingListMembersOptions();

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var (count, members) = await _members.PageAsync(new MailingListMemberQuery
        {
            ListId = list.ItemId,
            Status = Enum.TryParse<MailingListMemberStatus>(options.Status, out var status) ? status : null,
            NotSyncedOnly = string.Equals(options.Status, NotSyncedFilter, StringComparison.Ordinal),
            Source = options.Source,
            SourceName = options.SourceName,
            Search = options.Search,
        }, pager.GetStartIndex(), pager.PageSize);

        var routeData = new RouteData();

        routeData.Values.TryAdd("listId", list.ItemId);

        if (!string.IsNullOrEmpty(options.Search))
        {
            routeData.Values.TryAdd("Options.Search", options.Search);
        }

        if (!string.IsNullOrEmpty(options.Status))
        {
            routeData.Values.TryAdd("Options.Status", options.Status);
        }

        if (!string.IsNullOrEmpty(options.Source))
        {
            routeData.Values.TryAdd("Options.Source", options.Source);
        }

        if (!string.IsNullOrEmpty(options.SourceName))
        {
            routeData.Values.TryAdd("Options.SourceName", options.SourceName);
        }

        var pagerShape = await _shapeFactory.PagerAsync(pager, count, routeData);
        var sourceNames = await _members.ListSourceNamesAsync(list.ItemId, MaxSourceNames);
        var canManage = await _authorizationService.AuthorizeAsync(User, MailingListsPermissions.ManageMailingListMembers);

        options.BulkActions = [];

        if (canManage)
        {
            options.BulkActions.Add(new SelectListItem(S["Unsubscribe"], nameof(MailingListMemberBulkAction.Unsubscribe)));
            options.BulkActions.Add(new SelectListItem(S["Send a new confirmation link"], nameof(MailingListMemberBulkAction.ResendConfirmation)));

            // The members of a list kept on the site are always synced.
            if (!list.IsLocal())
            {
                options.BulkActions.Add(new SelectListItem(S["Retry sync"], nameof(MailingListMemberBulkAction.RetrySync)));
            }

            options.BulkActions.Add(new SelectListItem(S["Erase (privacy request)"], nameof(MailingListMemberBulkAction.Erase)));
        }

        return View(new MailingListMembersIndexViewModel
        {
            MailingList = list,
            Options = options,
            CanManage = canManage,
            EraseConfirmation = canManage ? await EraseConfirmationAsync(list) : null,
            List = new AdminListContext<MailingListMember>
            {
                Source = members,
                Pager = pagerShape,
                ToolbarActions = await _shapeFactory.CreateAsync<MailingListMembersFilterViewModel>("MailingListMembersFilter", model =>
                {
                    model.Statuses = Statuses(options.Status);
                    model.Sources = Sources(options.Source);
                    model.SourceNames = SourceNames(sourceNames, options.SourceName);
                }),
            },
        });
    }

    /// <summary>
    /// Applies the search and the status and source filters.
    /// </summary>
    [HttpPost]
    [ActionName(nameof(Index))]
    [FormValueRequired("submit.Filter")]
    [Admin("mailing-lists/{listId}/members", "MailingListMembersIndex")]
    public async Task<IActionResult> IndexFilterPost(string listId, MailingListMembersIndexViewModel model, PagerParameters pagerParameters)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MailingListsPermissions.ViewMailingListMembers))
        {
            return Forbid();
        }

        return RedirectToAction(nameof(Index), new RouteValueDictionary
        {
            { "listId", listId },
            { "Options.Search", model.Options?.Search },
            { "Options.Status", model.Options?.Status },
            { "Options.Source", model.Options?.Source },
            { "Options.SourceName", model.Options?.SourceName },
            { "pageSize", pagerParameters.PageSize },
        });
    }

    /// <summary>
    /// Runs a bulk action on the checked members.
    /// </summary>
    [HttpPost]
    [ActionName(nameof(Index))]
    [FormValueRequired("submit.BulkAction")]
    [Admin("mailing-lists/{listId}/members", "MailingListMembersIndex")]
    public async Task<IActionResult> IndexBulkPost(string listId, MailingListMembersIndexViewModel model, IEnumerable<string> itemIds)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MailingListsPermissions.ManageMailingListMembers))
        {
            return Forbid();
        }

        if (string.IsNullOrEmpty(listId) || await _lists.FindByIdAsync(listId) is not { } list)
        {
            return NotFound();
        }

        var changed = 0;

        foreach (var id in itemIds?.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal) ?? [])
        {
            // A member is read by id and must belong to this list; ids from another list are ignored.
            if (await _members.FindByIdAsync(id) is not { } member || member.ListId != list.ItemId)
            {
                continue;
            }

            changed += model.Options?.BulkAction switch
            {
                MailingListMemberBulkAction.Unsubscribe => await _memberService.UnsubscribeAsync(list.ItemId, member.NormalizedEmail, MailingListMemberSources.Admin, S["Unsubscribed by an administrator."]),
                MailingListMemberBulkAction.ResendConfirmation => await _memberService.ResendConfirmationAsync(member.ItemId) ? 1 : 0,
                MailingListMemberBulkAction.RetrySync => await _memberService.RetrySyncAsync(member.ItemId) ? 1 : 0,
                MailingListMemberBulkAction.Erase => await _memberService.EraseAsync(member.NormalizedEmail),
                _ => 0,
            };
        }

        if (changed > 0)
        {
            await _notifier.SuccessAsync(H["{0} memberships were changed.", changed]);
        }
        else
        {
            await _notifier.WarningAsync(H["No membership was changed."]);
        }

        return RedirectToAction(nameof(Index), new { listId });
    }

    /// <summary>
    /// Shows a member's state, the evidence of consent and the timeline.
    /// </summary>
    [Admin("mailing-lists/{listId}/members/{id}", "MailingListMembersDetails")]
    public async Task<IActionResult> Details(string listId, string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MailingListsPermissions.ViewMailingListMembers))
        {
            return Forbid();
        }

        var (list, member) = await FindAsync(listId, id);

        if (member is null)
        {
            return NotFound();
        }

        var canManage = await _authorizationService.AuthorizeAsync(User, MailingListsPermissions.ManageMailingListMembers);

        return View(new MailingListMemberDetailsViewModel
        {
            MailingList = list,
            Member = member,
            ProviderName = ProviderDisplayName(list.GetProviderName()),
            CanManage = canManage,
            EraseConfirmation = canManage ? await EraseConfirmationAsync(member) : null,
            ShowTimeline = (await _shellFeaturesManager.GetEnabledFeaturesAsync()).Any(feature => feature.Id == TimelineConstants.Features.Timeline),
            SignUpAddress = _consentAddresses.Reveal(member.Consent?.SignUpAddress),
            ConfirmedAddress = _consentAddresses.Reveal(member.Consent?.ConfirmedAddress),
            AddedByName = await UserNameAsync(member.Consent?.AddedByUserId),
            ProfileFields = ProfileFields(member),
        });
    }

    /// <summary>
    /// Downloads a member's proof of consent: the membership, the evidence of consent and the history, in one JSON file.
    /// </summary>
    [Admin("mailing-lists/{listId}/members/{id}/proof-of-consent", "MailingListMembersProofOfConsent")]
    public async Task<IActionResult> ProofOfConsent(string listId, string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MailingListsPermissions.ViewMailingListMembers))
        {
            return Forbid();
        }

        var (list, member) = await FindAsync(listId, id);

        if (member is null)
        {
            return NotFound();
        }

        var proof = await _consentProof.BuildAsync(
            list,
            member,
            await UserNameAsync(member.Consent?.AddedByUserId),
            await HistoryAsync(member),
            _clock.UtcNow,
            User.Identity?.Name);

        return File(Encoding.UTF8.GetBytes(proof.ToJsonString(_exportOptions)), "application/json", $"proof-of-consent-{member.ItemId}.json");
    }

    /// <summary>
    /// Unsubscribes one member.
    /// </summary>
    [HttpPost]
    [Admin("mailing-lists/{listId}/members/{id}/unsubscribe", "MailingListMembersUnsubscribe")]
    public async Task<IActionResult> Unsubscribe(string listId, string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MailingListsPermissions.ManageMailingListMembers))
        {
            return Forbid();
        }

        var (list, member) = await FindAsync(listId, id);

        if (member is null)
        {
            return NotFound();
        }

        if (await _memberService.UnsubscribeAsync(list.ItemId, member.NormalizedEmail, MailingListMemberSources.Admin, S["Unsubscribed by an administrator."]) > 0)
        {
            await _notifier.SuccessAsync(H["The member has been unsubscribed."]);
        }

        return RedirectToAction(nameof(Details), new { listId, id });
    }

    /// <summary>
    /// Sends a pending member a new confirmation link.
    /// </summary>
    [HttpPost]
    [Admin("mailing-lists/{listId}/members/{id}/resend", "MailingListMembersResend")]
    public async Task<IActionResult> Resend(string listId, string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MailingListsPermissions.ManageMailingListMembers))
        {
            return Forbid();
        }

        var (_, member) = await FindAsync(listId, id);

        if (member is null)
        {
            return NotFound();
        }

        if (await _memberService.ResendConfirmationAsync(member.ItemId))
        {
            await _notifier.SuccessAsync(H["A new confirmation link has been sent."]);
        }
        else
        {
            await _notifier.WarningAsync(H["No link was sent: the member is not waiting for one, or several links were sent in the last minutes."]);
        }

        return RedirectToAction(nameof(Details), new { listId, id });
    }

    /// <summary>
    /// Erases every membership of a member's address, for a privacy request.
    /// </summary>
    [HttpPost]
    [Admin("mailing-lists/{listId}/members/{id}/erase", "MailingListMembersErase")]
    public async Task<IActionResult> Erase(string listId, string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MailingListsPermissions.ManageMailingListMembers))
        {
            return Forbid();
        }

        var (_, member) = await FindAsync(listId, id);

        if (member is null)
        {
            return NotFound();
        }

        var erased = await _memberService.EraseAsync(member.NormalizedEmail);

        await _notifier.SuccessAsync(H["{0} memberships of the address have been erased.", erased]);

        return RedirectToAction(nameof(Index), new { listId });
    }

    /// <summary>
    /// Shows the form that adds a member by hand.
    /// </summary>
    [Admin("mailing-lists/{listId}/add-member", "MailingListMembersCreate")]
    public async Task<IActionResult> Create(string listId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MailingListsPermissions.ManageMailingListMembers))
        {
            return Forbid();
        }

        if (string.IsNullOrEmpty(listId) || await _lists.FindByIdAsync(listId) is not { } list)
        {
            return NotFound();
        }

        return View(new AddMailingListMemberViewModel { MailingList = list });
    }

    /// <summary>
    /// Adds a member by hand: subscribed at once, without any e-mail or welcome offer, with the admin's word for the
    /// person's consent kept as evidence.
    /// </summary>
    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("mailing-lists/{listId}/add-member", "MailingListMembersCreate")]
    public async Task<IActionResult> CreatePost(string listId, AddMailingListMemberViewModel model)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MailingListsPermissions.ManageMailingListMembers))
        {
            return Forbid();
        }

        if (string.IsNullOrEmpty(listId) || await _lists.FindByIdAsync(listId) is not { } list)
        {
            return NotFound();
        }

        model.MailingList = list;

        if (!EmailAddresses.IsValid(model.Email))
        {
            ModelState.AddModelError(nameof(model.Email), S["Enter one valid e-mail address."]);
        }

        if (!model.ConsentConfirmed)
        {
            ModelState.AddModelError(nameof(model.ConsentConfirmed), S["Confirm that you hold the person's consent to receive this list."]);
        }

        if (string.IsNullOrWhiteSpace(model.ConsentNote))
        {
            ModelState.AddModelError(nameof(model.ConsentNote), S["Say where the person gave their consent, such as signed up on paper at the trade fair."]);
        }
        else if (model.ConsentNote.Trim().Length > MailingListMemberChanges.MaxConsentFormLength)
        {
            ModelState.AddModelError(nameof(model.ConsentNote), S["Keep the note to {0} characters or fewer.", MailingListMemberChanges.MaxConsentFormLength]);
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        // The admin who vouches for the person's consent is kept with the evidence and as the author of the history.
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        var result = await _memberService.SubscribeAsync(new MailingListSubscribeRequest
        {
            ListId = list.ItemId,
            Email = model.Email,
            Name = model.Name,
            Source = MailingListMemberSources.Admin,
            SourceId = userId,
            AddedByUserId = userId,
            ConsentForm = model.ConsentNote.Trim(),
            Silent = true,
            Status = MailingListMemberStatus.Subscribed,
        });

        switch (result.Outcome)
        {
            case MailingListSubscribeOutcome.AlreadySubscribed:
                await _notifier.InformationAsync(H["The address is already subscribed to the list."]);
                break;

            case MailingListSubscribeOutcome.Refused:
                ModelState.AddModelError(nameof(model.Email), S["The address could not be added: {0}", result.Error]);

                return View(model);

            default:
                await _notifier.SuccessAsync(H["The member has been added."]);
                break;
        }

        return RedirectToAction(nameof(Index), new { listId });
    }

    private async Task<(MailingList List, MailingListMember Member)> FindAsync(string listId, string id)
    {
        if (string.IsNullOrEmpty(listId) || string.IsNullOrEmpty(id)
            || await _members.FindByIdAsync(id) is not { } member
            || member.ListId != listId
            || await _lists.FindByIdAsync(listId) is not { } list)
        {
            return (null, null);
        }

        return (list, member);
    }

    // An erasure deletes the address on every list. An outside provider (Mailchimp) deletes it for good, and the address
    // can never be imported there again, so the admin is told before erasing.
    private async Task<string> EraseConfirmationAsync(MailingList list)
    {
        if (!list.IsLocal())
        {
            return S["Erase every membership of each chosen address, on every list, for a privacy request? {0} deletes each address for good, and it can never be imported into {0} again. This cannot be undone.", ProviderDisplayName(list.GetProviderName())];
        }

        var outside = OutsideProviders(await _lists.GetAllAsync());

        return outside is null
            ? S["Erase every membership of each chosen address, on every list, for a privacy request? This cannot be undone."]
            : S["Erase every membership of each chosen address, on every list, for a privacy request? Where an address is also on a list kept at {0}, {0} deletes it for good, and it can never be imported into {0} again. This cannot be undone.", outside];
    }

    private async Task<string> EraseConfirmationAsync(MailingListMember member)
    {
        var lists = new List<MailingList>();

        foreach (var listId in (await _members.ListByEmailAsync(member.NormalizedEmail)).Select(membership => membership.ListId).Distinct(StringComparer.Ordinal))
        {
            if (await _lists.FindByIdAsync(listId) is { } list)
            {
                lists.Add(list);
            }
        }

        var outside = OutsideProviders(lists);

        return outside is null
            ? S["Erase every membership of this address, on every list, for a privacy request? This cannot be undone."]
            : S["Erase every membership of this address, on every list, for a privacy request? {0} deletes the address for good, and it can never be imported into {0} again. This cannot be undone.", outside];
    }

    // The names of the outside providers that keep some of the lists, or null when every list is kept on the site.
    private string OutsideProviders(IEnumerable<MailingList> lists)
    {
        var names = lists
            .Where(list => !list.IsLocal())
            .Select(list => ProviderDisplayName(list.GetProviderName()))
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .Order(StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        return names.Count == 0 ? null : string.Join(", ", names);
    }

    private string ProviderDisplayName(string providerName)
        => _providers.Find(providerName)?.DisplayName?.Value ?? providerName;

    private List<SelectListItem> Sources(string selected)
    {
        var items = new List<SelectListItem>
        {
            new(S["All sources"], string.Empty),
            new(S["Sign-up widget"], MailingListMemberSources.Widget),
            new(S["Workflow"], MailingListMemberSources.Workflow),
            new(S["Added by an admin"], MailingListMemberSources.Admin),
            new(S["Import"], MailingListMemberSources.Import),
            new(S["The provider"], MailingListMemberSources.Provider),
        };

        foreach (var item in items)
        {
            item.Selected = string.Equals(item.Value, selected ?? string.Empty, StringComparison.Ordinal);
        }

        return items;
    }

    private async Task<string> UserNameAsync(string userId)
    {
        if (string.IsNullOrEmpty(userId) || HttpContext.RequestServices.GetService<UserManager<IUser>>() is not { } users)
        {
            return null;
        }

        return (await users.FindByIdAsync(userId))?.UserName;
    }

    // The member's history, oldest first, when the Timeline feature keeps one; a long history is cut at its first 1,000
    // entries.
    private async Task<List<MailingListConsentHistoryEntry>> HistoryAsync(MailingListMember member)
    {
        var entries = new List<MailingListConsentHistoryEntry>();

        if (HttpContext.RequestServices.GetService<ITimelineService>() is not { } timeline)
        {
            return entries;
        }

        var parties = HttpContext.RequestServices.GetService<IPartyDirectory>();
        var skip = 0;

        while (skip < 1_000)
        {
            var page = await timeline.ListAsync(new TimelineQuery
            {
                Subject = new RecordRef(MailingListsConstants.MemberRecordKind, member.ItemId),
                IncludeInternal = true,
                Skip = skip,
                Take = 100,
            }, HttpContext.RequestAborted);

            foreach (var entry in page.Entries)
            {
                var author = !string.IsNullOrWhiteSpace(entry.AuthorName)
                    ? entry.AuthorName
                    : !entry.Author.IsEmpty && parties is not null ? await parties.GetNameAsync(entry.Author, HttpContext.RequestAborted) : null;

                entries.Add(new MailingListConsentHistoryEntry(entry.CreatedUtc, author ?? S["The site"], entry.Body));
            }

            skip += page.Entries.Count;

            if (page.Entries.Count == 0 || skip >= page.Total)
            {
                break;
            }
        }

        return [.. entries.OrderBy(entry => entry.CreatedUtc)];
    }

    private List<SelectListItem> SourceNames(IReadOnlyList<string> names, string selected)
    {
        if (names.Count == 0)
        {
            return [];
        }

        var items = new List<SelectListItem> { new(S["All sign-up places"], string.Empty) };

        items.AddRange(names.Select(name => new SelectListItem(name, name)));

        foreach (var item in items)
        {
            item.Selected = string.Equals(item.Value, selected ?? string.Empty, StringComparison.Ordinal);
        }

        return items;
    }

    private List<SelectListItem> Statuses(string selected)
    {
        var items = new List<SelectListItem>
        {
            new(S["All members"], string.Empty),
            new(S["Subscribed"], nameof(MailingListMemberStatus.Subscribed)),
            new(S["Pending"], nameof(MailingListMemberStatus.Pending)),
            new(S["Unsubscribed"], nameof(MailingListMemberStatus.Unsubscribed)),
            new(S["Cleaned"], nameof(MailingListMemberStatus.Cleaned)),
            new(S["Not synced"], NotSyncedFilter),
        };

        foreach (var item in items)
        {
            item.Selected = string.Equals(item.Value, selected ?? string.Empty, StringComparison.Ordinal);
        }

        return items;
    }
}
