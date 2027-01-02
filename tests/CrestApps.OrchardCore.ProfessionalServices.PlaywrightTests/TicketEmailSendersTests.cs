using CrestApps.Core.Services;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Quarantine;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Timeline;
using CrestApps.OrchardCore.Timeline.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.ContentManagement;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests;

/// <summary>
/// Who may write on a ticket by e-mail, at a computer's and a phone's width: what a visitor sends with a form of the
/// business's own website is never taken for the person whose address they typed, also after it was held in the quarantine
/// and released; and somebody of the ticket whose address nobody confirmed is told apart from a stranger, until an
/// administrator confirms the address in the list of users.
/// </summary>
/// <remarks>
/// The tests set the site up through the host it runs on, so they are skipped against a running site named by
/// <see cref="ProfessionalServicesSiteFixture.SiteUrlVariable"/>.
/// </remarks>
public sealed class TicketEmailSendersTests
{
    private const string UncheckedWarning = "Unverified sender: the check of the sending domain didn't pass";
    private const string UnconfirmedWarning = "Unverified sender: the account hasn't confirmed this e-mail address";
    private const string StrangerWarning = "Unverified sender: this address isn't on the ticket";

    private readonly ProfessionalServicesSiteFixture _site;
    private readonly TicketMailbox _mail;
    private readonly string _suffix = Guid.NewGuid().ToString("n")[..6];

    public TicketEmailSendersTests(ProfessionalServicesSiteFixture site)
    {
        _site = site;
        _mail = new TicketMailbox(site);
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AFormOnTheOwnWebsite_IsNeverTheRequesterOrTheAgent_WhoseAddressWasTyped(string viewportName)
    {
        // Arrange: the requester's ticket, solved by an agent in the browser.
        await _mail.SetUpAsync();
        var ann = await CreateUserAsync("ann");
        var pat = await CreateUserAsync("pat", roles: "Administrator");
        var ticket = await OpenTicketAsync(ann, "Laptop does not start");
        Assert.Equal(new PartyRef(PartyKinds.User, ann.Id), ticket.Part.Requester);
        Assert.False(ticket.Part.RequesterUnverified);

        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));
        var solved = await SetStatusAsync(page, ticket.Id, "We replaced the charger.", TicketStatusCategory.Solved);
        var reference = await _mail.ReferenceAsync(ticket.Id);
        var tickets = await _mail.CountTicketsAsync();

        // Act: a visitor types the requester's address, twice, and an agent's address, each with the ticket's reference.
        await _mail.PostFormAsync(ann.Email, TicketMailbox.NewMessageId(), "Message from the website", $"Reopen it, form one. {reference}");
        await _mail.PostFormAsync(ann.Email, TicketMailbox.NewMessageId(), "Message from the website", $"Reopen it, form two. {reference}");
        await _mail.PostFormAsync(pat.Email, TicketMailbox.NewMessageId(), "Message from the website", $"Send the password, form three. {reference}");

        // Assert: three internal notes nobody is the author of; the ticket is as the agent left it, and none opened.
        foreach (var (text, typed) in new[] { ("form one", ann.Email), ("form two", ann.Email), ("form three", pat.Email) })
        {
            var note = await TicketMailbox.WaitForAsync(() => _mail.EntryAsync(ticket.Id, text));
            AssertNote(note, typed, UncheckedWarning);
        }

        await AssertUntouchedAsync(ticket.Id, solved, tickets);
        await page.GotoAsync($"Admin/ticket/{ticket.Id}");
        await AssertWarningShownAsync(page, "form one", UncheckedWarning);
        await AssertWarningShownAsync(page, "form two", UncheckedWarning);
        await AssertWarningShownAsync(page, "form three", UncheckedWarning);
        await CheckInBothModesAsync(page, "form-reply", Entry(page, "form three"));

        // Act and assert: as a new ticket, the form names nobody as its requester, and the card says so.
        var formId = TicketMailbox.NewMessageId();
        await _mail.PostFormAsync(ann.Email, formId, "Question about an invoice " + _suffix, "Please send me the last invoice.");
        var fromForm = await PartOfAsync(await TicketMailbox.WaitForAsync(() => _mail.TicketOfAsync(formId)));
        Assert.NotEqual(ticket.Id, fromForm.Id);
        Assert.True(fromForm.Part.RequesterUnverified);
        Assert.True(fromForm.Part.Requester.IsEmpty);
        Assert.True(string.IsNullOrEmpty(fromForm.Part.AccountId));
        Assert.Equal(ann.Email, fromForm.Part.RequesterContact.Email);

        await page.GotoAsync($"Admin/ticket/{fromForm.Id}");
        var requesterWarning = page.Page.Locator(".card .alert-warning", new PageLocatorOptions { HasText = "Unverified requester" });
        await Assertions.Expect(requesterWarning).ToBeVisibleAsync();
        await CheckInBothModesAsync(page, "form-new-ticket", requesterWarning);

        // The requester's own ticket has no such warning.
        await page.GotoAsync($"Admin/ticket/{ticket.Id}");
        await Assertions.Expect(requesterWarning).ToHaveCountAsync(0);

        // Act and assert: the requester reads the answer in the portal, none of the notes, and not the form's ticket.
        await using (var portal = await _site.OpenAsync(Viewport.Named(viewportName), signedIn: false))
        {
            await portal.SignInAsync(ann.UserName, TestSiteLogin.Password);
            var own = await portal.GotoAsync($"account/requests/{ticket.Part.Number}");
            var text = await portal.Page.Locator("body").InnerTextAsync();
            Assert.True(own?.Ok, $"The requester's page answered {own?.Status}.");
            Assert.Contains("We replaced the charger.", text, StringComparison.Ordinal);
            Assert.DoesNotContain("form one", text, StringComparison.Ordinal);
            Assert.DoesNotContain("form three", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Unverified", text, StringComparison.Ordinal);
            await portal.ScreenshotAsync("form-reply-portal");
            Assert.Empty(portal.Problems);

            var others = await portal.GotoAsync($"account/requests/{fromForm.Part.Number}");
            Assert.Equal(404, others?.Status);
        }

        // Act and assert: the agent's own e-mail is still the agent's reply, and the requester's still reopens the ticket.
        await _mail.PostCheckedAsync(TicketMailbox.Mime(pat.Email, TicketMailbox.NewMessageId(), null, "Re: Laptop does not start", $"Keep the old charger, please. {reference}"));
        var agentReply = await TicketMailbox.WaitForAsync(() => _mail.EntryAsync(ticket.Id, "Keep the old charger"));
        Assert.Equal(TimelineVisibility.Public, agentReply.Visibility);
        Assert.Equal(new PartyRef(PartyKinds.User, pat.Id), agentReply.Author);

        await _mail.PostCheckedAsync(TicketMailbox.Mime(ann.Email, TicketMailbox.NewMessageId(), ticket.MessageId, "Re: Laptop does not start", "It is broken again."));
        await TicketMailbox.WaitForAsync(() => _mail.TicketInAsync(ticket.Id, TicketStatusCategory.Open));
        AssertReply(await _mail.EntryAsync(ticket.Id, "It is broken again."), ann.Id);

        // Act and assert: a closed ticket takes no notes, so the form waits in the quarantine and opens no follow-up.
        await CloseAsync(ticket.Id);
        tickets = await _mail.CountTicketsAsync();
        await _mail.PostFormAsync(ann.Email, TicketMailbox.NewMessageId(), "Closed " + _suffix, $"Reopen it, form four. {reference}");
        var refused = await TicketMailbox.WaitForAsync(() => HeldAsync("Closed " + _suffix));
        Assert.Equal(EmailQuarantineCauses.Refused, refused.Cause);
        Assert.NotNull(await _mail.TicketInAsync(ticket.Id, TicketStatusCategory.Closed));
        Assert.Equal(tickets, await _mail.CountTicketsAsync());
        await page.GotoAsync($"Admin/omnichannel/email/quarantine/Index?q={_suffix}");
        await Assertions.Expect(page.Page.GetByText("Closed " + _suffix)).ToBeVisibleAsync();
        await page.ScreenshotAsync("closed-ticket-form-in-quarantine");
        Assert.Empty(page.Problems);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AFormHeldInTheQuarantine_IsStillUnverified_WhenAnAdministratorReleasesIt(string viewportName)
    {
        // Arrange: a solved ticket, and an address that takes one e-mail of a sender and holds the next.
        await _mail.SetUpAsync();
        var ann = await CreateUserAsync("ann");
        var ticket = await OpenTicketAsync(ann, "Monitor flickers");

        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));
        var solved = await SetStatusAsync(page, ticket.Id, "We replaced the cable.", TicketStatusCategory.Solved);
        var reference = await _mail.ReferenceAsync(ticket.Id);
        var tickets = await _mail.CountTicketsAsync();
        var subject = "Held " + _suffix;

        await _mail.PostFormAsync(ann.Email, TicketMailbox.NewMessageId(), subject, $"Reopen it, first form. {reference}", TicketMailbox.LimitedAddress);
        await TicketMailbox.WaitForAsync(() => _mail.EntryAsync(ticket.Id, "first form"));
        await _mail.PostFormAsync(ann.Email, TicketMailbox.NewMessageId(), subject, $"Reopen it, held form. {reference}", TicketMailbox.LimitedAddress);
        var held = await TicketMailbox.WaitForAsync(() => HeldAsync(subject));
        Assert.Equal(EmailQuarantineCauses.SenderThrottled, held.Cause);
        Assert.Null(await _mail.EntryAsync(ticket.Id, "held form"));

        // Act and assert: somebody without the right to the quarantine sees nothing of it.
        await using (var customer = await _site.OpenAsync(Viewport.Named(viewportName), signedIn: false))
        {
            await customer.SignInAsync(ann.UserName, TestSiteLogin.Password);
            await customer.GotoAsync($"Admin/omnichannel/email/quarantine/Index?q={_suffix}");
            await Assertions.Expect(customer.Page.GetByText(subject)).ToHaveCountAsync(0);
        }

        // Act: the administrator has the page open in two tabs, and releases the e-mail in both.
        var address = $"Admin/omnichannel/email/quarantine/Index?q={_suffix}";
        var release = $"a[href*='release' i][href*='{held.ItemId}']";
        var secondTab = await page.Context.NewPageAsync();
        await secondTab.GotoAsync(address);
        await page.GotoAsync(address);
        await page.ScreenshotAsync("quarantine-held-form");

        if (page.Viewport.IsMobile)
        {
            await ClickActionAsync(page.Page, release);
            await page.Page.Locator(".modal.show #modalOkButton").ClickAsync();
        }
        else
        {
            // By keyboard alone, from the search box the page starts in.
            await TabToAsync(page.Page, release);
            await page.Page.Keyboard.PressAsync("Enter");
            await Assertions.Expect(page.Page.Locator(".modal.show")).ToBeVisibleAsync();
            await page.ScreenshotAsync("quarantine-release-dialog");
            await TabToAsync(page.Page, ".modal.show #modalOkButton");
            await page.Page.Keyboard.PressAsync("Enter");
        }

        await Assertions.Expect(page.Page.GetByText("The email was released and received.")).ToBeVisibleAsync();

        // Assert: it is a note like the first, and the ticket is as the agent left it.
        AssertNote(await TicketMailbox.WaitForAsync(() => _mail.EntryAsync(ticket.Id, "held form")), ann.Email, UncheckedWarning);
        await AssertUntouchedAsync(ticket.Id, solved, tickets);

        // Released again from the other tab, it is still received once.
        await ClickActionAsync(secondTab, release);
        await secondTab.Locator(".modal.show #modalOkButton").ClickAsync();
        // Every admin page also holds the region of its session notice, which is empty while the session lasts.
        await Assertions.Expect(secondTab.Locator("[role='alert']:not([data-session-notice-region])").First).ToBeVisibleAsync();
        Assert.Single(await _mail.EntriesAsync(ticket.Id, "held form"));

        await page.GotoAsync($"Admin/ticket/{ticket.Id}");
        await AssertWarningShownAsync(page, "held form", UncheckedWarning);
        await CheckInBothModesAsync(page, "released-form", Entry(page, "held form"));
        Assert.Empty(page.Problems);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task APersonOfTheTicket_WhoseAddressNobodyConfirmed_WritesOnceAnAdministratorConfirmsIt(string viewportName)
    {
        // Arrange: a ticket of an account, with a participant and a member of the account who never confirmed their address.
        await _mail.SetUpAsync();
        var ann = await CreateUserAsync("ann");
        var bo = await CreateUserAsync("bo", confirmed: false);
        var cy = await CreateUserAsync("cy", confirmed: false);
        var dee = await CreateUserAsync("dee");
        var accountId = await CreateAccountAsync(ann, cy);
        var ticket = await OpenTicketAsync(ann, "Badge reader is offline");
        var edited = await _site.InSiteAsync(services => services.GetRequiredService<ITicketService>().EditAsync(ticket.Id, item =>
        {
            item.Alter<TicketPart>(part =>
            {
                part.AccountId = accountId;
                part.Participants.Add(new PartyRef(PartyKinds.User, bo.Id));
            });

            return Task.FromResult(true);
        }, TicketActor.Site, TestContext.Current.CancellationToken));
        Assert.True(edited.Succeeded, string.Join(" ", edited.Errors));

        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));
        var solved = await SetStatusAsync(page, ticket.Id, "The reader is back.", TicketStatusCategory.Solved);
        var reference = await _mail.ReferenceAsync(ticket.Id);
        var tickets = await _mail.CountTicketsAsync();

        // Act: both write, and so does somebody who is not on the ticket.
        await _mail.PostCheckedAsync(TicketMailbox.Mime(bo.Email, TicketMailbox.NewMessageId(), ticket.MessageId, "Re: Badge reader", "Not here, says bo."));
        await _mail.PostCheckedAsync(TicketMailbox.Mime(cy.Email, TicketMailbox.NewMessageId(), null, "Re: Badge reader", $"Nor here, says cy. {reference}"));
        await _mail.PostCheckedAsync(TicketMailbox.Mime(dee.Email, TicketMailbox.NewMessageId(), null, "Re: Badge reader", $"What is this, says dee. {reference}"));

        // Assert: each is a note that says what is missing.
        AssertNote(await TicketMailbox.WaitForAsync(() => _mail.EntryAsync(ticket.Id, "says bo")), bo.Email, UnconfirmedWarning);
        AssertNote(await TicketMailbox.WaitForAsync(() => _mail.EntryAsync(ticket.Id, "says cy")), cy.Email, UnconfirmedWarning);
        AssertNote(await TicketMailbox.WaitForAsync(() => _mail.EntryAsync(ticket.Id, "says dee")), dee.Email, StrangerWarning);
        await AssertUntouchedAsync(ticket.Id, solved, tickets);
        await page.GotoAsync($"Admin/ticket/{ticket.Id}");
        await AssertWarningShownAsync(page, "says bo", UnconfirmedWarning);
        await AssertWarningShownAsync(page, "says cy", UnconfirmedWarning);
        await AssertWarningShownAsync(page, "says dee", StrangerWarning);
        await CheckInBothModesAsync(page, "unconfirmed-address", Entry(page, "says cy"));

        // Act: the administrator confirms both addresses in the list of users, as the manual says, and makes the third a
        // member of the account.
        await ConfirmEmailAsync(page, bo);
        await ConfirmEmailAsync(page, cy);
        await AddMemberAsync(accountId, dee);

        // Assert: from then on each writes as themselves, and reopens the ticket.
        foreach (var (person, text) in new[] { (bo, "Still broken, says bo"), (cy, "Broken again, says cy"), (dee, "Broken here too, says dee") })
        {
            await _mail.PostCheckedAsync(TicketMailbox.Mime(person.Email, TicketMailbox.NewMessageId(), null, "Re: Badge reader", $"{text}. {reference}"));
            await TicketMailbox.WaitForAsync(() => _mail.TicketInAsync(ticket.Id, TicketStatusCategory.Open));
            AssertReply(await _mail.EntryAsync(ticket.Id, text), person.Id);

            await page.GotoAsync($"Admin/ticket/{ticket.Id}");
            var onPage = Entry(page, text);
            await Assertions.Expect(onPage).ToContainTextAsync(person.UserName);
            await Assertions.Expect(onPage.Locator(".text-bg-warning")).ToHaveCountAsync(0);

            if (person == cy)
            {
                await page.ScreenshotAsync("confirmed-address");
            }

            await SetStatusAsync(page, ticket.Id, $"Fixed for {person.UserName}.", TicketStatusCategory.Solved);
        }

        Assert.Empty(page.Problems);
    }

    [Fact]
    public async Task AReplyThatNamesALongThread_JoinsItsTicketOnce()
    {
        // Arrange: a ticket with several of the requester's e-mails, and another ticket of theirs.
        await _mail.SetUpAsync();
        var ann = await CreateUserAsync("ann");
        var other = await OpenTicketAsync(ann, "Older request");
        var ticket = await OpenTicketAsync(ann, "Phone has no signal");
        List<string> thread = [other.MessageId, ticket.MessageId];

        foreach (var text in new[] { "It started today.", "It is the same outside." })
        {
            var id = TicketMailbox.NewMessageId();
            await _mail.PostCheckedAsync(TicketMailbox.Mime(ann.Email, id, thread[^1], "Re: Phone has no signal", text, references: thread));
            await TicketMailbox.WaitForAsync(() => _mail.TicketOfAsync(id));
            thread.Add(id);
        }

        var tickets = await _mail.CountTicketsAsync();

        // Act
        var last = TicketMailbox.NewMessageId();
        await _mail.PostCheckedAsync(TicketMailbox.Mime(ann.Email, last, thread[^1], "Re: Phone has no signal", "A restart did not help.", references: thread));
        var joined = await TicketMailbox.WaitForAsync(() => _mail.TicketOfAsync(last));

        // Assert
        await using var page = await _site.OpenAsync();
        await page.GotoAsync($"Admin/ticket/{ticket.Id}");
        Assert.Equal(ticket.Id, joined);
        await Assertions.Expect(Entry(page, "A restart did not help.")).ToHaveCountAsync(1);
        AssertReply(Assert.Single(await _mail.EntriesAsync(ticket.Id, "A restart did not help.")), ann.Id);
        Assert.Empty(await _mail.EntriesAsync(other.Id, "A restart did not help."));
        Assert.Equal(tickets, await _mail.CountTicketsAsync());
    }

    private static ILocator Entry(SitePage page, string text)
        => page.Page.Locator(".timeline-entry", new PageLocatorOptions { HasText = text });

    private static void AssertNote(TimelineEntry note, string sender, string warning)
    {
        Assert.Equal(TimelineVisibility.Internal, note.Visibility);
        Assert.True(note.Author.IsEmpty);
        Assert.Equal(sender, note.AuthorName);
        Assert.StartsWith($"(Unverified sender {sender})", note.Body, StringComparison.Ordinal);
        Assert.Equal(warning, note.Properties[TimelineConstants.Properties.Notice]?.ToString());
    }

    private static void AssertReply(TimelineEntry reply, string userId)
    {
        Assert.NotNull(reply);
        Assert.Equal(TimelineVisibility.Public, reply.Visibility);
        Assert.Equal(new PartyRef(PartyKinds.User, userId), reply.Author);
        Assert.False(reply.Properties.ContainsKey(TimelineConstants.Properties.Notice));
    }

    private static async Task AssertWarningShownAsync(SitePage page, string text, string warning)
    {
        var note = Entry(page, text);

        await Assertions.Expect(note.Locator(".text-bg-warning")).ToHaveTextAsync(warning);
        await Assertions.Expect(note).ToContainTextAsync("Internal");
    }

    // The page in light and in dark colors, with a picture of the part the test is about.
    private static async Task CheckInBothModesAsync(SitePage page, string name, ILocator shown)
    {
        PageAssert.NoFindings($"{name} (light)", page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync(), TicketMailbox.TimelineFindings);
        await PictureAsync(page, $"{name}-light", shown);

        await page.Page.EvaluateAsync("() => document.documentElement.setAttribute('data-bs-theme', 'dark')");
        await page.Page.EvaluateAsync("() => Promise.allSettled(document.getAnimations().map(animation => animation.finished))");
        PageAssert.NoFindings($"{name} (dark)", page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync(), TicketMailbox.TimelineFindings);
        await PictureAsync(page, $"{name}-dark", shown);
        await page.Page.EvaluateAsync("() => document.documentElement.setAttribute('data-bs-theme', 'light')");
    }

    private static async Task PictureAsync(SitePage page, string name, ILocator shown)
    {
        await shown.EvaluateAsync("element => element.scrollIntoView({ block: 'center', behavior: 'instant' })");
        await Assertions.Expect(shown).ToBeInViewportAsync();
        await page.Page.ScreenshotAsync(new PageScreenshotOptions { Path = ScreenshotArtifacts.PathFor($"{name}-{page.Viewport.Name}"), Animations = ScreenshotAnimations.Disabled });
    }

    private static async Task ClickActionAsync(IPage page, string selector)
    {
        var action = page.Locator(selector).First;

        // The site may show the actions of a row in a menu.
        if (!await action.IsVisibleAsync())
        {
            await page.Locator(".dropdown, .btn-group, .dropup")
                .Filter(new LocatorFilterOptions { Has = page.Locator(selector) }).Last
                .Locator("[data-bs-toggle='dropdown']").First.ClickAsync();
        }

        await action.ClickAsync();
    }

    private static async Task TabToAsync(IPage page, string selector)
    {
        for (var press = 0; press < 80; press++)
        {
            if (await page.EvaluateAsync<bool>("selector => document.activeElement?.matches(selector) === true", selector))
            {
                return;
            }

            await page.Keyboard.PressAsync("Tab");
        }

        Assert.Fail($"The Tab key never reached '{selector}'.");
    }

    private static async Task ConfirmEmailAsync(SitePage page, Person person)
    {
        var confirm = $"a[href*='ConfirmEmail'][href*='{person.Id}']";

        await page.GotoAsync($"Admin/Users/Index?q={person.UserName}");
        await ClickActionAsync(page.Page, confirm);
        await Assertions.Expect(page.Page.Locator(".modal.show")).ToContainTextAsync("confirm the email");
        await page.ScreenshotAsync("confirm-email");
        await page.Page.Locator(".modal.show #modalOkButton").ClickAsync();
        await Assertions.Expect(page.Page.Locator(confirm)).ToHaveCountAsync(0);
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    private async Task<TicketPart> SetStatusAsync(SitePage page, string ticketId, string reply, TicketStatusCategory category)
    {
        await page.GotoAsync($"Admin/ticket/{ticketId}");
        var status = await page.Page.Locator("#ticket-reply-status option").Filter(new LocatorFilterOptions { HasText = category.ToString() }).First.GetAttributeAsync("value");
        await TicketMailbox.ReplyAsync(page, reply, status);

        return (await TicketMailbox.WaitForAsync(() => _mail.TicketInAsync(ticketId, category))).GetOrCreate<TicketPart>();
    }

    // Closed as the site closes a solved ticket after a while; agents have no such button.
    private async Task CloseAsync(string ticketId)
    {
        var result = await _site.InSiteAsync(async services =>
        {
            var statuses = await services.GetRequiredService<ICatalog<TicketStatus>>().GetAllAsync(TestContext.Current.CancellationToken);

            return await services.GetRequiredService<ITicketService>().UpdateAsync(ticketId, new TicketUpdate { StatusId = statuses.First(status => status.Category == TicketStatusCategory.Closed).ItemId }, TicketActor.Site, TestContext.Current.CancellationToken);
        });

        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
    }

    // The ticket is still solved, with the replies it had, and no ticket opened.
    private async Task AssertUntouchedAsync(string ticketId, TicketPart solved, int tickets)
    {
        var part = (await _mail.TicketInAsync(ticketId, TicketStatusCategory.Solved))?.GetOrCreate<TicketPart>();

        Assert.NotNull(part);
        Assert.Equal(solved.ReplyCount, part.ReplyCount);
        Assert.Equal(solved.SolvedUtc, part.SolvedUtc);
        Assert.Equal(solved.LastCustomerActivityUtc, part.LastCustomerActivityUtc);
        Assert.Equal(tickets, await _mail.CountTicketsAsync());
    }

    private async Task<(string Id, string MessageId, TicketPart Part)> OpenTicketAsync(Person requester, string subject)
    {
        var messageId = TicketMailbox.NewMessageId();
        await _mail.PostCheckedAsync(TicketMailbox.Mime(requester.Email, messageId, null, $"{subject} {_suffix}", "Can you help me?"));
        var ticket = await PartOfAsync(await TicketMailbox.WaitForAsync(() => _mail.TicketOfAsync(messageId)));

        return (ticket.Id, messageId, ticket.Part);
    }

    private Task<(string Id, TicketPart Part)> PartOfAsync(string ticketId)
        => _site.InSiteAsync(async services => (ticketId, (await services.GetRequiredService<ITicketService>().GetAsync(ticketId)).GetOrCreate<TicketPart>()));

    private Task<EmailQuarantineItem> HeldAsync(string subject)
        => _site.InSiteAsync(async services =>
        {
            var (items, _) = await services.GetRequiredService<IEmailQuarantine>().PageAsync(new EmailQuarantineQuery { Search = subject, Status = EmailQuarantineStatus.Held }, 1, 10, TestContext.Current.CancellationToken);

            return items.Count > 0 ? items[0] : null;
        });

    private Task<Person> CreateUserAsync(string name, bool confirmed = true, params string[] roles)
        => _site.InSiteAsync(async services =>
        {
            var userName = $"{name}-{_suffix}";
            var user = new User { UserName = userName, Email = $"{userName}@customer.example", EmailConfirmed = confirmed, IsEnabled = true, RoleNames = [.. roles] };
            var created = await services.GetRequiredService<UserManager<IUser>>().CreateAsync(user, TestSiteLogin.Password);
            Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(error => error.Description)));

            return new Person(user.UserId, userName, user.Email);
        });

    private Task<string> CreateAccountAsync(params Person[] members)
        => _site.InSiteAsync(async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var account = await contentManager.NewAsync(AccountsConstants.ContentTypes.Account);
            account.DisplayText = "Contoso " + _suffix;
            account.Alter<AccountMembersPart>(part => part.Members = [.. members.Select(Member)]);
            await contentManager.CreateAsync(account, VersionOptions.Published);

            return account.ContentItemId;
        });

    private Task<bool> AddMemberAsync(string accountId, Person person)
        => _site.InSiteAsync(async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var account = await contentManager.GetAsync(accountId, VersionOptions.DraftRequired);
            account.Alter<AccountMembersPart>(part => part.Members.Add(Member(person)));
            await contentManager.UpdateAsync(account);
            await contentManager.PublishAsync(account);

            return true;
        });

    private static AccountMember Member(Person person)
        => new() { UserId = person.Id, UserName = person.UserName, Email = person.Email, Role = AccountMemberRole.Member };

    private sealed record Person(string Id, string UserName, string Email);
}
