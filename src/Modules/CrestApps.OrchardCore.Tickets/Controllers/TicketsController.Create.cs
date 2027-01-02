using CrestApps.Core;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Attachments.Services;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets.Categories;
using CrestApps.OrchardCore.Tickets.Core.Services;
using CrestApps.OrchardCore.Tickets.Drivers;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Tickets.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.DisplayManagement.Notify;

namespace CrestApps.OrchardCore.Tickets.Controllers;

/// <content>
/// The new-ticket form: its type, its choices, and the ticket made from it.
/// </content>
public sealed partial class TicketsController
{
    /// <summary>
    /// Shows the new-ticket page for a ticket type.
    /// </summary>
    /// <param name="contentType">The ticket type, or none for the default one.</param>
    /// <param name="requester">The requester, as <c>Kind:Id</c>, when started from a contact or a user.</param>
    /// <param name="accountId">The account, when started from an account.</param>
    /// <returns>The page.</returns>
    [Admin("tickets/new/{contentType?}", "TicketsCreate")]
    public async Task<IActionResult> Create(string contentType = null, string requester = null, string accountId = null, string conversation = null, string templateId = null)
    {
        var model = new TicketCreateViewModel { ContentType = contentType, Requester = requester, AccountId = accountId };

        // Opened from a ticket template (Ticket Templates feature): the form is the template's ticket type, filled from it.
        var templates = _serviceProvider.GetService<ITicketTemplateService>();
        var template = templates is null ? null : await templates.FindAsync(templateId, HttpContext.RequestAborted);

        if (template is not null && (string.IsNullOrEmpty(contentType) || string.Equals(contentType, template.TicketType, StringComparison.OrdinalIgnoreCase)))
        {
            contentType = model.ContentType = template.TicketType;
            model.TemplateId = template.ItemId;
            model.Body = template.Body;
            model.PriorityId = template.PriorityId;
            model.DeskId = template.DeskId;
            model.CategoryId = template.CategoryId;
        }

        // The type is chosen once, before the form: the form is that type's, and it can't change there.
        if (string.IsNullOrEmpty(contentType))
        {
            var offered = await OfferedTypesAsync();

            if (offered.Count == 0)
            {
                return Forbid();
            }

            if (offered.Count > 1)
            {
                return View("ChooseType", new TicketTypeChoiceViewModel
                {
                    Types = offered,
                    Requester = requester,
                    AccountId = accountId,
                    Conversation = conversation,
                });
            }

            model.ContentType = offered[0].Value;
        }

        if (!await PrepareCreateAsync(model))
        {
            return model.Desks.Count == 0 ? Forbid() : NotFound();
        }

        var ticket = await _contentManager.NewAsync(model.ContentType);

        if (template is not null && templates.ApplyFields(template, ticket) && !string.IsNullOrWhiteSpace(template.Subject))
        {
            model.Subject = template.Subject;
            ticket.Alter<global::OrchardCore.Title.Models.TitlePart>(title => title.Title = template.Subject);
        }

        // Started from a messaging conversation: the customer, a subject and the latest messages are filled in.
        if (!string.IsNullOrEmpty(conversation)
            && _serviceProvider.GetService<Messaging.TicketConversationSource>() is { } conversations
            && await conversations.GetAsync(User, conversation, HttpContext.RequestAborted) is { } seed)
        {
            model.ConversationId = seed.ConversationId;
            model.Body = seed.Body;

            if (!seed.Requester.IsEmpty)
            {
                model.Requester = seed.Requester.ToString();
            }
            else
            {
                model.RequesterName = seed.CustomerName;
            }

            ticket.DisplayText = seed.Subject;
            ticket.Alter<global::OrchardCore.Title.Models.TitlePart>(title => title.Title = seed.Subject);
        }

        model.Editor = await _contentItemDisplayManager.BuildEditorAsync(ticket, _updateModelAccessor.ModelUpdater, isNew: true);
        await BuildCreateCardsAsync(model);

        return View(model);
    }

    /// <summary>
    /// Creates a ticket on behalf of a requester.
    /// </summary>
    /// <param name="model">The ticket's values.</param>
    /// <param name="files">The files of the first message.</param>
    /// <returns>The new ticket's page, or the form with what's wrong.</returns>
    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("tickets/new/{contentType?}", "TicketsCreate")]
    public async Task<IActionResult> CreatePost(TicketCreateViewModel model, List<IFormFile> files)
    {
        if (!await PrepareCreateAsync(model))
        {
            return model.Desks.Count == 0 ? Forbid() : NotFound();
        }

        var cancellationToken = HttpContext.RequestAborted;
        var ticket = await _contentManager.NewAsync(model.ContentType);

        // The fields of the form's own cards are read first, so what other modules add to them is validated with them.
        model.RequestEditor = await _createDisplayManager.UpdateEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: true, TicketCreateEditDisplayDriver.RequestGroup, string.Empty);
        model.MessageEditor = await _createDisplayManager.UpdateEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: true, TicketCreateEditDisplayDriver.MessageGroup, string.Empty);

        // The category goes on the item before its editor is read, so the type's field rules on the category apply.
        var category = await TicketCategoryForm.ApplyAsync(_serviceProvider.GetService<ITicketCategoryService>(), ticket, model.CategoryId, customersOnly: false);

        if (!string.IsNullOrWhiteSpace(model.CategoryId) && category is null)
        {
            ModelState.AddModelError(nameof(model.CategoryId), S["Choose one of this ticket type's categories."]);
        }
        else if (category is null && model.CategoryRequired)
        {
            ModelState.AddModelError(nameof(model.CategoryId), S["Choose a category."]);
        }

        // A desk left to the category: the category's, then the ticket type's, then the first the user may use.
        if (string.IsNullOrEmpty(model.DeskId))
        {
            var settings = await TypeSettingsAsync(model.ContentType);

            model.DeskId = new[] { category?.DeskId, settings.DefaultDeskId }.FirstOrDefault(id => model.Desks.Any(desk => desk.Value == id))
                ?? model.Desks.FirstOrDefault()?.Value;
        }

        if (!model.Desks.Any(desk => desk.Value == model.DeskId))
        {
            ModelState.AddModelError(nameof(model.DeskId), S["Choose a desk you may create tickets in."]);
        }

        model.Editor = await _contentItemDisplayManager.UpdateEditorAsync(ticket, _updateModelAccessor.ModelUpdater, isNew: true);

        if (!string.IsNullOrWhiteSpace(model.Subject))
        {
            ticket.DisplayText = model.Subject.Trim();
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        if (!PartyRef.TryParse(model.Requester, out var requester))
        {
            requester = default;
        }

        if (!await CheckCustomerAsync(model, requester))
        {
            return View(model);
        }

        var entryId = UniqueId.GenerateId();
        var (attached, uploadError) = await StoreFilesAsync(files, entryId, cancellationToken);

        if (uploadError)
        {
            return View(model);
        }

        var request = new TicketCreateRequest
        {
            Ticket = ticket,
            ContentType = model.ContentType,
            Subject = model.Subject,
            Body = model.Body,
            EntryId = entryId,
            AttachmentIds = attached,
            DeskId = model.DeskId,
            CategoryId = category?.Id,
            PriorityId = model.PriorityId,
            Requester = requester,
            RequesterContact = requester.IsEmpty && (!string.IsNullOrWhiteSpace(model.RequesterName) || !string.IsNullOrWhiteSpace(model.RequesterEmail))
                ? new ContactInfo { Name = model.RequesterName?.Trim(), Email = model.RequesterEmail?.Trim() }
                : null,
            AccountId = model.AccountId,
            Channel = TicketsConstants.Channels.Agent,
            CreatedBy = CurrentParty(),
        };

        // A ticket opened from a template gets its starting status, checklist and child tickets too.
        var templates = string.IsNullOrEmpty(model.TemplateId) ? null : _serviceProvider.GetService<ITicketTemplateService>();
        var template = templates is null ? null : await templates.FindAsync(model.TemplateId, cancellationToken);
        TicketResult result;

        if (template is not null)
        {
            var fromTemplate = await templates.ApplyAsync(template, request, Actor(), cancellationToken);

            result = new TicketResult { Ticket = fromTemplate.Ticket, Errors = fromTemplate.Errors };

            foreach (var warning in fromTemplate.Warnings)
            {
                await _notifier.WarningAsync(new LocalizedHtmlString(warning, "{0}", false, warning));
            }
        }
        else
        {
            result = await _tickets.CreateAsync(request, cancellationToken);
        }

        if (!result.Succeeded)
        {
            await DeleteFilesAsync(attached);

            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error);
            }

            return View(model);
        }

        await AddExtrasAsync(model, result.Ticket, cancellationToken);

        await _notifier.SuccessAsync(H["Ticket {0} was created.", result.Ticket.GetOrCreate<TicketPart>().Number]);

        return RedirectToAction(nameof(Display), new { id = result.Ticket.ContentItemId });
    }

    // Whether the user may open a ticket for the requester and account they chose; the form says why not.
    private async Task<bool> CheckCustomerAsync(TicketCreateViewModel model, PartyRef requester)
    {
        // A requester is only taken from a kind of party the user may search (as the party picker allows), so a posted id
        // can't be used to read someone's contact details; an account only if the user may view it.
        if (!requester.IsEmpty
            && !(_serviceProvider.GetService<IOptions<PartySourceOptions>>()?.Value.Kinds.TryGetValue(requester.Kind, out var descriptor) == true
                && descriptor.SearchPermission is not null
                && await _authorizationService.AuthorizeAsync(User, descriptor.SearchPermission)))
        {
            ModelState.AddModelError(nameof(model.Requester), S["You may not choose that requester."]);

            return false;
        }

        if (!string.IsNullOrEmpty(model.AccountId)
            && (await _contentManager.GetAsync(model.AccountId, VersionOptions.Latest) is not { } account
                || !await _authorizationService.AuthorizeAsync(User, CommonPermissions.ViewContent, account)))
        {
            ModelState.AddModelError(nameof(model.AccountId), S["You may not open a ticket for that account."]);

            return false;
        }

        return true;
    }

    // Adds what the form gave besides the ticket: the conversation it follows up, and a protected item.
    private async Task AddExtrasAsync(TicketCreateViewModel model, ContentItem ticket, CancellationToken cancellationToken)
    {
        // A ticket that follows up a conversation links to it, once the agent may still read it.
        if (!string.IsNullOrEmpty(model.ConversationId)
            && _serviceProvider.GetService<Messaging.TicketConversationSource>() is { } conversations
            && await conversations.GetAsync(User, model.ConversationId, cancellationToken) is not null)
        {
            await _tickets.LinkAsync(ticket.ContentItemId, new RecordRef(Messaging.TicketConversationSource.RecordKind, model.ConversationId), TicketLinkKinds.Related, Actor(), cancellationToken);
        }

        // A protected item given with the ticket is kept encrypted, apart from it.
        if (!string.IsNullOrWhiteSpace(model.ProtectedValue)
            && _serviceProvider.GetService<ITicketProtectedInformation>() is { } protectedInformation
            && await protectedInformation.AddAsync(ticket.ContentItemId, model.ProtectedLabel, model.ProtectedValue, Actor(), cancellationToken: cancellationToken) is null)
        {
            await _notifier.WarningAsync(H["The protected information wasn't kept: give it a label (up to {0} characters) and a value (up to {1}).", ITicketProtectedInformation.MaxLabelLength, ITicketProtectedInformation.MaxValueLength]);
        }
    }

    // The cards of the new-ticket form that sit above and below the ticket type's own editor.
    private async Task BuildCreateCardsAsync(TicketCreateViewModel model)
    {
        model.RequestEditor = await _createDisplayManager.BuildEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: true, TicketCreateEditDisplayDriver.RequestGroup, string.Empty);
        model.MessageEditor = await _createDisplayManager.BuildEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: true, TicketCreateEditDisplayDriver.MessageGroup, string.Empty);
    }

    // Fills the new-ticket form's choices; false when the type isn't a ticket type or the user may create in no desk.
    private async Task<bool> PrepareCreateAsync(TicketCreateViewModel model)
    {
        var cancellationToken = HttpContext.RequestAborted;
        var desks = await _serviceProvider.GetRequiredService<TicketCreateDesks>().GetAsync(User, cancellationToken);

        var types = await TicketTypesAsync();

        model.ContentType = string.IsNullOrEmpty(model.ContentType) ? types.FirstOrDefault()?.Value : model.ContentType;
        model.Types = [.. types.Select(type => new SelectListItem(type.Text, type.Value, type.Value == model.ContentType))];

        var offered = desks.Where(desk => TicketCreateDesks.Takes(desk, model.ContentType)).ToList();
        var settings = await TypeSettingsAsync(model.ContentType);

        model.Categories = await TicketCategoryForm.ItemsAsync(_serviceProvider.GetService<ITicketCategoryService>(), model.ContentType, settings.CategoryLeavesOnly, cancellationToken);
        model.CategoryRequired = settings.CategoryRequired && model.Categories.Count > 0;

        // With categories, the desk can be left to the category (then the ticket type); otherwise it is chosen.
        if (model.Categories.Count == 0)
        {
            model.DeskId ??= offered.FirstOrDefault()?.ItemId;
        }

        model.Desks = [.. offered.Select(desk => new SelectListItem(desk.Name, desk.ItemId, desk.ItemId == model.DeskId))];
        model.Priorities = await _priorities.GetSelectListAsync(priority => priority.Name, model.PriorityId, order: priority => -priority.Rank, cancellationToken: cancellationToken);
        model.CanAttach = _serviceProvider.GetService<IAttachmentService>() is not null;

        return desks.Count > 0 && types.Any(type => type.Value == model.ContentType);
    }

    // The ticket types a desk the user may create tickets on (reply on) takes, with their descriptions.
    private async Task<List<TicketTypeChoice>> OfferedTypesAsync()
    {
        var desks = await _serviceProvider.GetRequiredService<TicketCreateDesks>().GetAsync(User, HttpContext.RequestAborted);

        var choices = new List<TicketTypeChoice>();

        foreach (var type in await TicketTypesAsync())
        {
            if (desks.Any(desk => TicketCreateDesks.Takes(desk, type.Value)))
            {
                choices.Add(new TicketTypeChoice(type.Value, type.Text, (await TypeSettingsAsync(type.Value)).PortalDescription));
            }
        }

        return choices;
    }
}
