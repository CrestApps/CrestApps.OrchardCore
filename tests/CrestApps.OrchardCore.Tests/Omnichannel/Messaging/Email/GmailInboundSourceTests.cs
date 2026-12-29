using System.Net;
using System.Text;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Push;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace CrestApps.OrchardCore.Tests.Omnichannel.Messaging.Email;

/// <summary>
/// The Gmail source (WP05-T04), against recorded Gmail API and Pub/Sub payloads (the push message, history and raw
/// message shapes of the Gmail API v1 documentation): a push only asks for a read of the mailbox it names, when one of
/// the addresses receives from it; the read takes the Inbox's added messages from the stored history id, hands each to
/// the inbound receiver, and moves the history id only once they are committed.
/// </summary>
public sealed class GmailInboundSourceTests
{
    private const string Mailbox = "support@contoso.com";
    private const string MessageId = "18c1f0a2b3c4d5e6";

    [Fact]
    public async Task DuplicateNotification_OnceOnly()
    {
        // Arrange: Pub/Sub delivers the same push twice (it redelivers until it is acknowledged in time).
        var kit = Kit(out var source, out var notifications, out var state);
        kit.Http.Answer(History("9876"), $$$"""{"history":[{"id":"9877","messages":[{"id":"{{{MessageId}}}","threadId":"{{{MessageId}}}"}],"messagesAdded":[{"message":{"id":"{{{MessageId}}}","threadId":"{{{MessageId}}}","labelIds":["INBOX","UNREAD"]}}]}],"historyId":"9880"}""");
        kit.Http.Answer(History("9880"), """{"historyId":"9880"}""");
        kit.Http.Answer($"{GmailInboundSource.GmailRoot}/messages/{MessageId}?format=raw", Raw(EmailPushSourceKit.Mime("CAF2@mail.example.com", "Printer")));
        var push = Push(Mailbox, "9878");

        // Act
        var reads = new List<IReadOnlyList<string>>();

        for (var i = 0; i < 2; i++)
        {
            var addresses = await notifications.ValidateAsync(push, TestContext.Current.CancellationToken);
            reads.Add(addresses);

            foreach (var _ in addresses)
            {
                await source.ReadAsync(kit.Address, kit.Settings, state, TestContext.Current.CancellationToken);
            }
        }

        // Assert
        Assert.All(reads, addresses => Assert.Equal(["address-push"], addresses));

        var received = Assert.Single(kit.Received);
        Assert.Equal("gmail", received.Source);
        Assert.Equal("CAF2@mail.example.com", received.Email.MessageId);
        Assert.Equal("Printer", received.Email.Subject);
        Assert.Equal("9880", state.Cursor);
        Assert.All(kit.Http.Requests, request => Assert.Equal("Bearer access-token-1", request.Authorization));
    }

    [Fact]
    public async Task ForgedNotification_ReadsNothing()
    {
        // Arrange: a push naming a mailbox no address reads, and pushes that are not Pub/Sub messages.
        var kit = Kit(out _, out var notifications, out _);

        // Act
        var otherMailbox = await notifications.ValidateAsync(Push("someone@else.example", "1"), TestContext.Current.CancellationToken);
        var notBase64 = await notifications.ValidateAsync("""{"message":{"data":"***"}}""", TestContext.Current.CancellationToken);
        var notJson = await notifications.ValidateAsync("forged", TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(otherMailbox);
        Assert.Empty(notBase64);
        Assert.Empty(notJson);
        Assert.Empty(kit.Http.Requests);
        Assert.Empty(kit.Received);
    }

    [Fact]
    public async Task TheCursor_MovesOnlyAfterTheCommit()
    {
        // Arrange: the message is listed but Gmail fails to give it.
        var kit = Kit(out var source, out _, out var state);
        kit.Http.Answer(History("9876"), $$$"""{"history":[{"id":"9877","messagesAdded":[{"message":{"id":"{{{MessageId}}}"}}]}],"historyId":"9880"}""");
        kit.Http.Answer($"{GmailInboundSource.GmailRoot}/messages/{MessageId}?format=raw", """{"error":{"code":503,"status":"UNAVAILABLE"}}""", HttpStatusCode.ServiceUnavailable);

        // Act
        var result = await source.ReadAsync(kit.Address, kit.Settings, state, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Empty(kit.Received);
        Assert.Equal("9876", state.Cursor);
        Assert.Equal(1, state.ConsecutiveFailures);
    }

    [Fact]
    public async Task ADeletedMessage_IsSkipped_AndTheOtherMailIsReceived()
    {
        // Arrange: three messages were added; the second was deleted for good before the read, so Gmail answers 404 for it.
        var kit = Kit(out var source, out _, out var state);
        kit.Http.Answer(History("9876"), """{"history":[{"id":"9877","messagesAdded":[{"message":{"id":"m1"}}]},{"id":"9878","messagesAdded":[{"message":{"id":"m2"}}]},{"id":"9879","messagesAdded":[{"message":{"id":"m3"}}]}],"historyId":"9880"}""");
        kit.Http.Answer($"{GmailInboundSource.GmailRoot}/messages/m1?format=raw", Raw(EmailPushSourceKit.Mime("m1@mail.example.com", "First")));
        kit.Http.Answer($"{GmailInboundSource.GmailRoot}/messages/m2?format=raw", """{"error":{"code":404,"message":"Requested entity was not found.","status":"NOT_FOUND"}}""", HttpStatusCode.NotFound);
        kit.Http.Answer($"{GmailInboundSource.GmailRoot}/messages/m3?format=raw", Raw(EmailPushSourceKit.Mime("m3@mail.example.com", "Third")));

        // Act
        var result = await source.ReadAsync(kit.Address, kit.Settings, state, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded, result.Error);
        Assert.Equal(["First", "Third"], kit.Received.Select(received => received.Email.Subject));
        Assert.Equal("9880", state.Cursor);
        Assert.Equal(0, state.ConsecutiveFailures);
    }

    [Fact]
    public async Task AnEmailThatCantBeRead_HoldsUpNoOtherMail_AndIsPassedOverAfterFiveReads()
    {
        // Arrange: three messages were added; the second isn't an email that can be parsed.
        var kit = Kit(out var source, out _, out var state);
        kit.Http.Answer(History("9876"), """{"history":[{"id":"9877","messagesAdded":[{"message":{"id":"m1"}}]},{"id":"9878","messagesAdded":[{"message":{"id":"m2"}}]},{"id":"9879","messagesAdded":[{"message":{"id":"m3"}}]}],"historyId":"9880"}""");
        kit.Http.Answer(History("9880"), """{"historyId":"9880"}""");
        kit.Http.Answer($"{GmailInboundSource.GmailRoot}/messages/m1?format=raw", Raw(EmailPushSourceKit.Mime("m1@mail.example.com", "First")));
        kit.Http.Answer($"{GmailInboundSource.GmailRoot}/messages/m2?format=raw", Raw("This is not an email."));
        kit.Http.Answer($"{GmailInboundSource.GmailRoot}/messages/m3?format=raw", Raw(EmailPushSourceKit.Mime("m3@mail.example.com", "Third")));

        // Act
        var first = await source.ReadAsync(kit.Address, kit.Settings, state, TestContext.Current.CancellationToken);
        var cursorAfterFirst = state.Cursor;

        for (var read = 0; read < 9; read++)
        {
            await source.ReadAsync(kit.Address, kit.Settings, state, TestContext.Current.CancellationToken);
        }

        // Assert: the other mail arrives at once and only once, and the bad email is tried five times.
        Assert.True(first.Succeeded, first.Error);
        Assert.Equal("9880", cursorAfterFirst);
        Assert.Equal(["First", "Third"], kit.Received.Select(received => received.Email.Subject));
        Assert.Equal(5, kit.Http.Requests.Count(request => request.Url.Contains("/messages/m2", StringComparison.Ordinal)));
        Assert.Equal(0, state.ConsecutiveFailures);
    }

    [Fact]
    public async Task AnEmailTheReceiverFailsOnOnce_IsReceivedByTheNextRead()
    {
        // Arrange: the database is briefly out of reach while the first message is stored.
        var kit = Kit(out var source, out _, out var state);
        kit.Http.Answer(History("9876"), """{"history":[{"id":"9877","messagesAdded":[{"message":{"id":"m1"}}]},{"id":"9878","messagesAdded":[{"message":{"id":"m2"}}]}],"historyId":"9880"}""");
        kit.Http.Answer(History("9880"), """{"historyId":"9880"}""");
        kit.Http.Answer($"{GmailInboundSource.GmailRoot}/messages/m1?format=raw", Raw(EmailPushSourceKit.Mime("m1@mail.example.com", "First")));
        kit.Http.Answer($"{GmailInboundSource.GmailRoot}/messages/m2?format=raw", Raw(EmailPushSourceKit.Mime("m2@mail.example.com", "Second")));
        kit.FailOnce("m1@mail.example.com");

        // Act
        await source.ReadAsync(kit.Address, kit.Settings, state, TestContext.Current.CancellationToken);
        await source.ReadAsync(kit.Address, kit.Settings, state, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["Second", "First"], kit.Received.Select(received => received.Email.Subject));
        Assert.Equal("9880", state.Cursor);
    }

    [Fact]
    public async Task ABacklogLongerThanOneRead_MovesTheCursorToTheLastRecordRead_AndTheNextReadGoesOn()
    {
        // Arrange: more history pages than one read takes. Each page holds one record with one message.
        var kit = Kit(out var source, out _, out var state);

        for (var page = 0; page < 7; page++)
        {
            var url = History("9876") + (page == 0 ? string.Empty : $"&pageToken=p{page}");
            var next = page < 6 ? $",\"nextPageToken\":\"p{page + 1}\"" : string.Empty;

            kit.Http.Answer(url, $$$"""{"history":[{"id":"{{{9877 + page}}}","messagesAdded":[{"message":{"id":"m{{{page}}}"}}]}],"historyId":"9990"{{{next}}}}""");
            kit.Http.Answer($"{GmailInboundSource.GmailRoot}/messages/m{page}?format=raw", Raw(EmailPushSourceKit.Mime($"m{page}@mail.example.com", $"Message {page}")));
        }

        // The read after the first goes on from the last record the first one read (9881, the fifth page's).
        kit.Http.Answer(History("9881"), """{"history":[{"id":"9882","messagesAdded":[{"message":{"id":"m5"}}]},{"id":"9883","messagesAdded":[{"message":{"id":"m6"}}]}],"historyId":"9990"}""");

        // Act
        var first = await source.ReadAsync(kit.Address, kit.Settings, state, TestContext.Current.CancellationToken);
        var cursorAfterFirst = state.Cursor;
        var second = await source.ReadAsync(kit.Address, kit.Settings, state, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(first.HasMore);
        Assert.Equal("9881", cursorAfterFirst);
        Assert.True(second.Succeeded, second.Error);
        Assert.False(second.HasMore);
        Assert.Equal("9990", state.Cursor);
        Assert.Equal(Enumerable.Range(0, 7).Select(page => $"Message {page}"), kit.Received.Select(received => received.Email.Subject));
    }

    [Fact]
    public async Task TheFirstRead_OnlyLearnsWhereTheMailboxIs()
    {
        // Arrange
        var kit = Kit(out var source, out _, out var state);
        state.Cursor = null;
        state.CursorSource = null;
        kit.Http.Answer($"{GmailInboundSource.GmailRoot}/profile", """{"emailAddress":"support@contoso.com","messagesTotal":4210,"threadsTotal":3900,"historyId":"9999"}""");

        // Act
        var result = await source.ReadAsync(kit.Address, kit.Settings, state, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded);
        Assert.Empty(kit.Received);
        Assert.Equal("9999", state.Cursor);
        Assert.Equal("gmail", state.CursorSource);
    }

    [Fact]
    public async Task AnExpiredHistory_StartsAfresh()
    {
        // Arrange: Gmail answers 404 for a history id it no longer keeps.
        var kit = Kit(out var source, out _, out var state);
        kit.Http.Answer(History("9876"), """{"error":{"code":404,"message":"Requested entity was not found.","status":"NOT_FOUND"}}""", HttpStatusCode.NotFound);

        // Act
        await source.ReadAsync(kit.Address, kit.Settings, state, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(state.Cursor);
        Assert.Empty(kit.Received);
    }

    [Fact]
    public async Task TheWatch_IsMadeOnTheAddressesTopic_AndRenewedOnlyWhenDue()
    {
        // Arrange
        var kit = Kit(out var source, out _, out var state);
        state.SubscriptionId = null;
        state.SubscriptionExpiresUtc = null;
        var expires = new DateTimeOffset(EmailPushSourceKit.Noon.AddDays(7)).ToUnixTimeMilliseconds();
        kit.Http.Answer($"{GmailInboundSource.GmailRoot}/watch", $$"""{"historyId":"9876","expiration":"{{expires}}"}""");

        // Act
        await source.EnsureSubscriptionAsync(kit.Address, kit.Settings, state, TestContext.Current.CancellationToken);
        await source.EnsureSubscriptionAsync(kit.Address, kit.Settings, state, TestContext.Current.CancellationToken);

        // Assert
        var request = Assert.Single(kit.Http.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Contains("\"topicName\":\"projects/contoso-mail/topics/support-inbox\"", request.Body, StringComparison.Ordinal);
        Assert.Contains("\"INBOX\"", request.Body, StringComparison.Ordinal);
        Assert.Equal(EmailPushSourceKit.Noon.AddDays(7), state.SubscriptionExpiresUtc);
    }

    private static EmailPushSourceKit Kit(out GmailInboundSource source, out GmailPushNotifications notifications, out EmailMailboxSyncState state)
    {
        var kit = new EmailPushSourceKit(EmailInboundMode.Gmail, Mailbox);

        state = new EmailMailboxSyncState
        {
            ItemId = "address-push",
            Cursor = "9876",
            CursorSource = "gmail",
            SubscriptionId = "projects/contoso-mail/topics/support-inbox",
            SubscriptionExpiresUtc = EmailPushSourceKit.Noon.AddDays(7),
        };

        var endpoints = new Mock<IOmnichannelChannelEndpointManager>();
        endpoints.Setup(manager => manager.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new[] { kit.Address });

        source = new GmailInboundSource(kit.Receiver.Object, kit.Tokens.Object, kit.HttpFactory.Object, kit.Clock.Object, NullLogger<GmailInboundSource>.Instance);
        notifications = new GmailPushNotifications(endpoints.Object, NullLogger<GmailPushNotifications>.Instance);

        return kit;
    }

    private static string History(string startHistoryId)
        => $"{GmailInboundSource.GmailRoot}/history?startHistoryId={startHistoryId}&historyTypes=messageAdded&labelId=INBOX";

    // A Pub/Sub push as the push subscription posts it, the Gmail notice standard base64 in its data.
    private static string Push(string mailbox, string historyId)
    {
        var data = Convert.ToBase64String(Encoding.UTF8.GetBytes($$$"""{"emailAddress":"{{{mailbox}}}","historyId":{{{historyId}}}}"""));

        return $$"""
            {"message":{"data":"{{data}}","messageId":"2070443601311540","message_id":"2070443601311540","publishTime":"2026-11-16T17:00:01.749Z","publish_time":"2026-11-16T17:00:01.749Z"},
            "subscription":"projects/contoso-mail/subscriptions/support-inbox-push"}
            """;
    }

    private static string Raw(string mime)
        => $$"""{"id":"{{MessageId}}","threadId":"{{MessageId}}","labelIds":["INBOX","UNREAD"],"sizeEstimate":512,"historyId":"9878","raw":"{{WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(mime))}}"}""";
}
