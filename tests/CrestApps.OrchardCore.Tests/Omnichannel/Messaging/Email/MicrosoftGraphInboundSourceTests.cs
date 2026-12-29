using System.Net;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Push;
using Microsoft.Extensions.Logging.Abstractions;

namespace CrestApps.OrchardCore.Tests.Omnichannel.Messaging.Email;

/// <summary>
/// The Microsoft Graph source (WP05-T03), against recorded Graph payloads (the change notification and delta query
/// shapes of the Graph v1.0 documentation): a notification only asks for a read once its client state is checked; the
/// read takes the new messages of the Inbox from the delta link as MIME, hands each to the inbound receiver, and moves
/// the delta link only once its page is committed.
/// </summary>
public sealed class MicrosoftGraphInboundSourceTests
{
    private const string MessageId = "AAMkAGUwNjQ4ZjIxAAA=";
    private const string SubscriptionId = "7f105c7d-2dc5-4530-97cd-4e7ae6534c07";
    private const string ClientState = "client-state-5f0e2b";
    private const string DeltaLink1 = "https://graph.microsoft.com/v1.0/me/mailFolders/inbox/messages/delta?$deltatoken=delta-1";
    private const string DeltaLink2 = "https://graph.microsoft.com/v1.0/me/mailFolders/inbox/messages/delta?$deltatoken=delta-2";

    // A change notification as Graph posts it for a new message (resource data trimmed to the documented fields).
    private const string Notification = $$"""
        {"value":[{"subscriptionId":"{{SubscriptionId}}","subscriptionExpirationDateTime":"2026-11-19T11:00:00.0000000Z","changeType":"created",
        "resource":"Users/7a3b4c5d-0000-0000-0000-000000000001/Messages/{{MessageId}}",
        "resourceData":{"@odata.type":"#Microsoft.Graph.Message","@odata.id":"Users/7a3b4c5d-0000-0000-0000-000000000001/Messages/{{MessageId}}","@odata.etag":"W/\"CQAAABYAAADkrWGo7bouTKlsgTZMr9KwAAAUWRHf\"","id":"{{MessageId}}"},
        "clientState":"{{ClientState}}","tenantId":"84bd8158-6d4d-4958-8b9f-9d6445542f95"}]}
        """;

    [Fact]
    public async Task DuplicateNotification_OnceOnly()
    {
        // Arrange: Graph sends the same notification twice (it retries when an answer is slow).
        var kit = Kit(out var source, out var notifications, out var state);
        kit.Http.Answer(DeltaLink1, DeltaPage(DeltaLink2, MessageId));
        kit.Http.Answer(DeltaLink2, DeltaPage(DeltaLink2));
        kit.Http.Answer($"{MicrosoftGraphInboundSource.GraphRoot}/me/messages/{Uri.EscapeDataString(MessageId)}/$value", EmailPushSourceKit.Mime("CAF1@mail.example.com", "Laptop"));

        // Act
        var reads = new List<IReadOnlyList<string>>();

        for (var i = 0; i < 2; i++)
        {
            var addresses = await notifications.ValidateAsync(Notification, TestContext.Current.CancellationToken);
            reads.Add(addresses);

            foreach (var _ in addresses)
            {
                await source.ReadAsync(kit.Address, kit.Settings, state, TestContext.Current.CancellationToken);
            }
        }

        // Assert: both notifications are genuine, the message is received once, the cursor is past it.
        Assert.All(reads, addresses => Assert.Equal(["address-push"], addresses));

        var received = Assert.Single(kit.Received);
        Assert.Equal("graph", received.Source);
        Assert.Equal("CAF1@mail.example.com", received.Email.MessageId);
        Assert.Equal("Laptop", received.Email.Subject);
        Assert.Contains("support@contoso.com", received.Email.DeliveredTo);
        Assert.Equal(DeltaLink2, state.Cursor);
        Assert.All(kit.Http.Requests, request => Assert.Equal("Bearer access-token-1", request.Authorization));
    }

    [Fact]
    public async Task ForgedNotification_ReadsNothing()
    {
        // Arrange: the right subscription with a wrong client state, and a subscription the site never made.
        var kit = Kit(out _, out var notifications, out _);
        var wrongState = Notification.Replace(ClientState, "guessed-state", StringComparison.Ordinal);
        var unknownSubscription = Notification.Replace(SubscriptionId, "00000000-0000-0000-0000-000000000000", StringComparison.Ordinal);

        // Act
        var forged = await notifications.ValidateAsync(wrongState, TestContext.Current.CancellationToken);
        var unknown = await notifications.ValidateAsync(unknownSubscription, TestContext.Current.CancellationToken);
        var garbage = await notifications.ValidateAsync("not json", TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(forged);
        Assert.Empty(unknown);
        Assert.Empty(garbage);
        Assert.Empty(kit.Http.Requests);
        Assert.Empty(kit.Received);
    }

    [Fact]
    public async Task TheCursor_MovesOnlyAfterTheCommit()
    {
        // Arrange: the message is listed but Graph fails to give its MIME.
        var kit = Kit(out var source, out _, out var state);
        kit.Http.Answer(DeltaLink1, DeltaPage(DeltaLink2, MessageId));
        kit.Http.Answer($"{MicrosoftGraphInboundSource.GraphRoot}/me/messages/{Uri.EscapeDataString(MessageId)}/$value", """{"error":{"code":"ServiceUnavailable"}}""", HttpStatusCode.ServiceUnavailable);

        // Act
        var result = await source.ReadAsync(kit.Address, kit.Settings, state, TestContext.Current.CancellationToken);

        // Assert: nothing received, the delta link kept, the failure recorded for the poller's back-off.
        Assert.False(result.Succeeded);
        Assert.Empty(kit.Received);
        Assert.Equal(DeltaLink1, state.Cursor);
        Assert.Equal(1, state.ConsecutiveFailures);
    }

    [Fact]
    public async Task AnEmailThatCantBeRead_HoldsUpNoOtherMail_AndIsPassedOverAfterFiveReads()
    {
        // Arrange: a page of three messages, the first of which isn't an email that can be parsed.
        var kit = Kit(out var source, out _, out var state);
        kit.Http.Answer(DeltaLink1, DeltaPage(DeltaLink2, "bad-1", "good-2", "good-3"));
        kit.Http.Answer(DeltaLink2, DeltaPage(DeltaLink2));
        kit.Http.Answer($"{MicrosoftGraphInboundSource.GraphRoot}/me/messages/bad-1/$value", "This is not an email.");
        kit.Http.Answer($"{MicrosoftGraphInboundSource.GraphRoot}/me/messages/good-2/$value", EmailPushSourceKit.Mime("m2@mail.example.com", "Second"));
        kit.Http.Answer($"{MicrosoftGraphInboundSource.GraphRoot}/me/messages/good-3/$value", EmailPushSourceKit.Mime("m3@mail.example.com", "Third"));

        // Act
        var first = await source.ReadAsync(kit.Address, kit.Settings, state, TestContext.Current.CancellationToken);
        var cursorAfterFirst = state.Cursor;

        for (var read = 0; read < 9; read++)
        {
            await source.ReadAsync(kit.Address, kit.Settings, state, TestContext.Current.CancellationToken);
        }

        // Assert: the other mail arrives at once and only once, and the bad email is tried five times.
        Assert.True(first.Succeeded, first.Error);
        Assert.Equal(DeltaLink2, cursorAfterFirst);
        Assert.Equal(["Second", "Third"], kit.Received.Select(received => received.Email.Subject));
        Assert.Equal(5, kit.Http.Requests.Count(request => request.Url.Contains("/bad-1/", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task TheFirstRead_StartsFromNow_AndRemovedMessagesAreSkipped()
    {
        // Arrange: a mailbox read for the first time; Graph also reports a removed message.
        var kit = Kit(out var source, out _, out var state);
        state.Cursor = null;
        state.CursorSource = null;
        var first = MicrosoftGraphInboundSource.InitialDeltaUrl(0, EmailPushSourceKit.Noon);
        kit.Http.Answer(first, $$$"""{"@odata.deltaLink":"{{{DeltaLink2}}}","value":[{"id":"gone-1","@removed":{"reason":"deleted"}}]}""");

        // Act
        var result = await source.ReadAsync(kit.Address, kit.Settings, state, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded);
        Assert.Contains("receivedDateTime+ge+2026-11-16T17:00:00Z", first, StringComparison.Ordinal);
        Assert.Empty(kit.Received);
        Assert.Equal(DeltaLink2, state.Cursor);
        Assert.Equal("graph", state.CursorSource);
    }

    [Fact]
    public async Task TheSubscription_IsMadeWithASecretClientState_OnlyOnHttps()
    {
        // Arrange
        var kit = Kit(out _, out _, out var state);
        state.SubscriptionId = null;
        state.SubscriptionSecret = null;
        kit.Http.Answer($"{MicrosoftGraphInboundSource.GraphRoot}/subscriptions", """{"id":"sub-new","expirationDateTime":"2026-11-19T11:00:00Z"}""", HttpStatusCode.Created);
        var httpsSource = new MicrosoftGraphInboundSource(kit.Receiver.Object, kit.Tokens.Object, kit.HttpFactory.Object, kit.Protector, EmailPushSourceKit.Urls("https://support.example"), kit.Clock.Object, NullLogger<MicrosoftGraphInboundSource>.Instance);
        var httpSource = new MicrosoftGraphInboundSource(kit.Receiver.Object, kit.Tokens.Object, kit.HttpFactory.Object, kit.Protector, EmailPushSourceKit.Urls("http://localhost:5000"), kit.Clock.Object, NullLogger<MicrosoftGraphInboundSource>.Instance);

        // Act
        await httpSource.EnsureSubscriptionAsync(kit.Address, kit.Settings, state, TestContext.Current.CancellationToken);
        var requestsWithoutHttps = kit.Http.Requests.Count;
        await httpsSource.EnsureSubscriptionAsync(kit.Address, kit.Settings, state, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(0, requestsWithoutHttps);

        var request = Assert.Single(kit.Http.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Contains("\"changeType\":\"created\"", request.Body, StringComparison.Ordinal);
        Assert.Contains($"\"notificationUrl\":\"https://support.example/{MicrosoftGraphInboundSource.NotificationsRoute}\"", request.Body, StringComparison.Ordinal);
        Assert.Equal("sub-new", state.SubscriptionId);
        Assert.StartsWith("protected:", state.SubscriptionSecret, StringComparison.Ordinal);
        Assert.Contains(kit.Protector.Unprotect(state.SubscriptionSecret), request.Body, StringComparison.Ordinal);
        Assert.Equal(EmailPushSourceKit.Noon.Add(MicrosoftGraphInboundSource.SubscriptionLifetime), state.SubscriptionExpiresUtc);
    }

    private static EmailPushSourceKit Kit(out MicrosoftGraphInboundSource source, out MicrosoftGraphNotifications notifications, out EmailMailboxSyncState state)
    {
        var kit = new EmailPushSourceKit(EmailInboundMode.MicrosoftGraph, "support@contoso.com");

        state = new EmailMailboxSyncState
        {
            ItemId = "address-push",
            Cursor = DeltaLink1,
            CursorSource = "graph",
            SubscriptionId = SubscriptionId,
            SubscriptionSecret = kit.Protector.Protect(ClientState),
            SubscriptionExpiresUtc = EmailPushSourceKit.Noon.AddDays(2),
        };

        kit.States.Entries.Add(state);

        source = new MicrosoftGraphInboundSource(kit.Receiver.Object, kit.Tokens.Object, kit.HttpFactory.Object, kit.Protector, EmailPushSourceKit.Urls(null), kit.Clock.Object, NullLogger<MicrosoftGraphInboundSource>.Instance);
        notifications = new MicrosoftGraphNotifications(kit.States, kit.Protector, NullLogger<MicrosoftGraphNotifications>.Instance);

        return kit;
    }

    private static string DeltaPage(string deltaLink, params string[] messageIds)
        => $$"""
            {"@odata.context":"https://graph.microsoft.com/v1.0/$metadata#Collection(message)","@odata.deltaLink":"{{deltaLink}}",
            "value":[{{string.Join(',', messageIds.Select(id => $$"""{"@odata.type":"#microsoft.graph.message","@odata.etag":"W/\"CQAAABYAAADkrWGo\"","id":"{{id}}"}"""))}}]}
            """;
}
