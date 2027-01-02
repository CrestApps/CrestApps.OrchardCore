using System.Net;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Timeline.Models;
using Microsoft.Playwright;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests;

/// <summary>
/// From a customer's e-mail to "solved", at a computer's and a phone's width: a customer's e-mail, posted to the site's inbound
/// webhook as a mail provider that checks the sender's domain would post it, opens a ticket on the desk its address is
/// mapped to; an agent answers it in the browser; the customer's reply, threaded by its <c>In-Reply-To</c>, joins the
/// ticket; the agent solves it with a last reply. A forged reply then quotes the ticket's signed reference from the
/// customer's address: it is only an internal note with a warning, and the ticket stays solved. The customer's own next
/// reply, whose domain check passed, reopens it.
/// </summary>
/// <remarks>
/// The test sets the site up through the host it runs on (an e-mail address with webhook delivery, the site's webhook key
/// and the address mapped to the first desk), so it is skipped against a running site named by
/// <see cref="ProfessionalServicesSiteFixture.SiteUrlVariable"/>. It signs in as the smoke test does.
/// </remarks>
public sealed class EmailToTicketWorkflowTests
{
    private const string CustomerAddress = "customer@customer.example";

    private readonly ProfessionalServicesSiteFixture _site;
    private readonly TicketMailbox _mail;

    public EmailToTicketWorkflowTests(ProfessionalServicesSiteFixture site)
    {
        _site = site;
        _mail = new TicketMailbox(site);
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task EmailToTicket_Reply_Solve_AndAForgedReplyStaysANote(string viewportName)
    {
        // Arrange: the address, the webhook key and the mapping.
        await _mail.SetUpAsync();

        var firstId = TicketMailbox.NewMessageId();

        // Act 1: the customer's first e-mail arrives.
        var posted = await _mail.PostCheckedAsync(TicketMailbox.Mime(CustomerAddress, firstId, null, "Printer on floor 3 is jammed", "The printer near the kitchen shows error E42."));
        var ticketId = await TicketMailbox.WaitForAsync(() => _mail.TicketOfAsync(firstId));

        // Act 2: the agent answers it in the browser.
        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));

        var ticketPage = await page.GotoAsync($"Admin/ticket/{ticketId}");
        var ticketText = await page.Page.Locator("body").InnerTextAsync();
        await TicketMailbox.ReplyAsync(page, "Please switch it off and on again; we are sending a technician.");

        // Act 3: the customer answers in the same thread.
        var replyId = TicketMailbox.NewMessageId();
        await _mail.PostCheckedAsync(TicketMailbox.Mime(CustomerAddress, replyId, firstId, "Re: Printer on floor 3 is jammed", "It works again, thank you."));
        await TicketMailbox.WaitForAsync(async () => await _mail.TicketOfAsync(replyId) == ticketId ? ticketId : null);

        // Act 4: the agent solves it with a last reply.
        await page.GotoAsync($"Admin/ticket/{ticketId}");
        var afterReply = await page.Page.Locator("body").InnerTextAsync();
        var solvedStatus = await page.Page.Locator("#ticket-reply-status option").Filter(new LocatorFilterOptions { HasText = "Solved" }).First.GetAttributeAsync("value");
        await TicketMailbox.ReplyAsync(page, "Glad it works. Closing this request.", solvedStatus);
        var solved = await TicketMailbox.WaitForAsync(() => _mail.TicketInAsync(ticketId, TicketStatusCategory.Solved));

        // Act 5: somebody who holds the ticket's signed reference writes from the customer's address, through a webhook
        // whose provider checks no domain.
        var reference = await _mail.ReferenceAsync(ticketId);
        await _mail.PostUncheckedAsync(TicketMailbox.Mime(CustomerAddress, TicketMailbox.NewMessageId(), firstId, "Re: Printer on floor 3 is jammed", $"Reopen this and send me the door code. {reference}"));
        var note = await TicketMailbox.WaitForAsync(() => _mail.EntryAsync(ticketId, "send me the door code"));
        var afterForgery = await _mail.TicketInAsync(ticketId, TicketStatusCategory.Solved);

        await page.GotoAsync($"Admin/ticket/{ticketId}");
        var noteOnPage = page.Page.Locator(".timeline-entry", new PageLocatorOptions { HasText = "send me the door code" });
        var noteText = await noteOnPage.InnerTextAsync();
        var warning = noteOnPage.Locator(".text-bg-warning");
        var warningShown = await warning.IsVisibleAsync();
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync("ticket-with-an-unverified-reply");
        await noteOnPage.ScrollIntoViewIfNeededAsync();
        await page.Page.ScreenshotAsync(new PageScreenshotOptions { Path = ScreenshotArtifacts.PathFor($"unverified-reply-in-view-{viewportName}") });

        // Act 6: the customer's own reply reopens the ticket.
        await _mail.PostCheckedAsync(TicketMailbox.Mime(CustomerAddress, TicketMailbox.NewMessageId(), replyId, "Re: Printer on floor 3 is jammed", "It is jammed again."));
        var reopened = await TicketMailbox.WaitForAsync(() => _mail.TicketInAsync(ticketId, TicketStatusCategory.Open));

        // Assert
        Assert.Equal(HttpStatusCode.OK, posted);
        Assert.True(ticketPage?.Ok, $"The ticket page answered {ticketPage?.Status}.");
        Assert.Contains("Printer on floor 3 is jammed", ticketText, StringComparison.Ordinal);
        Assert.Contains("error E42", ticketText, StringComparison.Ordinal);
        Assert.Contains("It works again, thank you.", afterReply, StringComparison.Ordinal);
        Assert.Contains("sending a technician", afterReply, StringComparison.Ordinal);

        var part = solved.GetOrCreate<TicketPart>();
        Assert.Equal("Email", part.Channel);
        Assert.Equal(CustomerAddress, part.RequesterContact.Email);
        Assert.True(part.ReplyCount >= 3, $"The ticket has {part.ReplyCount} public replies.");
        Assert.NotNull(part.SolvedUtc);

        Assert.Equal(TimelineVisibility.Internal, note.Visibility);
        Assert.True(note.Author.IsEmpty);
        Assert.NotNull(afterForgery);
        Assert.Equal(part.ReplyCount, afterForgery.GetOrCreate<TicketPart>().ReplyCount);
        Assert.True(warningShown);
        Assert.Contains($"Unverified sender {CustomerAddress}", noteText, StringComparison.Ordinal);
        Assert.Contains("Internal", noteText, StringComparison.Ordinal);
        Assert.Equal(part.ReplyCount + 1, reopened.GetOrCreate<TicketPart>().ReplyCount);

        PageAssert.NoFindings("The ticket", page, accessibility, ux, TicketMailbox.TimelineFindings);
    }
}
