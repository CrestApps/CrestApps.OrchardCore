using System.Security.Cryptography;
using System.Text;
using CrestApps.Core;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Omnichannel.Messaging.Email;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Email;
using CrestApps.OrchardCore.Tickets.Email.Models;
using CrestApps.OrchardCore.Tickets.Email.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Timeline;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Entities;

namespace CrestApps.OrchardCore.Tests.Tickets;

/// <summary>
/// E-mail to ticket (WP05-T05): an address mapped to a desk opens a ticket for a new thread; a reply joins its ticket by
/// the signed reference or the thread headers; an agent's authenticated address writes an agent reply; a reply the
/// ticket service turns into a follow-up continues the thread there; copied addresses join only when they are people of
/// the ticket's account; automatic mail opens nothing and is quarantined.
/// </summary>
public sealed class TicketEmailIntakeTests
{
    [Fact]
    public async Task NewThread_CreatesTicket()
    {
        // Arrange: a contact writes to the support address for the first time.
        var kit = new Kit();
        kit.People.Contacts["ann@example.com"] = "contact-ann";

        // Act
        var taken = await kit.Intake.ConsumeAsync(Kit.Email("CAF1@mail.example.com", "Laptop will not start", "It shows a black screen."), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(taken);

        var request = Assert.Single(kit.Created);
        Assert.Equal("desk-it", request.DeskId);
        Assert.Equal(TicketsConstants.DefaultContentType, request.ContentType);
        Assert.Equal("Laptop will not start", request.Subject);
        Assert.Equal("It shows a black screen.", request.Body);
        Assert.Equal(TicketsEmailConstants.Channel, request.Channel);
        Assert.Equal(new PartyRef(PartyKinds.Contact, "contact-ann"), request.Requester);
        Assert.Equal("ann@example.com", request.RequesterContact.Email);
        Assert.False(request.RequesterUnverified);

        var thread = kit.Threads.Threads[request.Ticket.ContentItemId];
        Assert.Equal("address-support", thread.AddressId);
        Assert.Equal("CAF1@mail.example.com", thread.LastMessageId);
        Assert.Equal(request.Ticket.ContentItemId, kit.Threads.Messages["CAF1@mail.example.com"]);
        Assert.Equal(TicketEmailKind.NewTicket, Assert.Single(kit.Observed).Kind);
    }

    [Fact]
    public async Task NewThread_FromAKnownCustomer_WhoseDomainCheckFailed_IsUnverified_AndNamesNobody()
    {
        // Arrange: the From address is a known contact's, but the receiving side did not vouch for its domain, so anyone
        // could have typed it. A desk that makes contacts must not make one from it either.
        var kit = new Kit(createContacts: true);
        kit.People.Contacts["ann@example.com"] = "contact-ann";

        // Act
        await kit.Intake.ConsumeAsync(Kit.Email("FORGED1@mail.example.com", "Change our bank details", "Pay into the new account.", authenticated: false), TestContext.Current.CancellationToken);

        // Assert: the ticket opens unverified, with the address the mail gave, and is not the contact's.
        var request = Assert.Single(kit.Created);
        Assert.True(request.Requester.IsEmpty);
        Assert.True(request.RequesterUnverified);
        Assert.Equal("ann@example.com", request.RequesterContact.Email);
    }

    [Fact]
    public async Task NewThread_FromAnUnknownSender_IsUnverified_UnlessContactsAreMade()
    {
        // Arrange
        var unverified = new Kit();
        var contacts = new Kit(createContacts: true);

        // Act
        await unverified.Intake.ConsumeAsync(Kit.Email("u1@mail.example.com", "Hello", "Who am I?"), TestContext.Current.CancellationToken);
        await contacts.Intake.ConsumeAsync(Kit.Email("u2@mail.example.com", "Hello", "Who am I?"), TestContext.Current.CancellationToken);

        // Assert
        var guest = Assert.Single(unverified.Created);
        Assert.True(guest.Requester.IsEmpty);
        Assert.True(guest.RequesterUnverified);

        var contact = Assert.Single(contacts.Created);
        Assert.Equal(new PartyRef(PartyKinds.Contact, "new-contact-ann@example.com"), contact.Requester);
        Assert.False(contact.RequesterUnverified);
    }

    [Fact]
    public async Task Reply_PublicReply()
    {
        // Arrange: the requester answers the site's e-mail; their client names it in In-Reply-To.
        var kit = new Kit();
        var ticket = kit.Ticket("ticket-1", requester: new PartyRef(PartyKinds.Contact, "contact-ann"), requesterEmail: "ann@example.com");
        kit.Threads.Messages["out-1@contoso.com"] = "ticket-1";

        // Act
        var taken = await kit.Intake.ConsumeAsync(Kit.Email("CAF2@mail.example.com", "Re: Laptop", "Still broken.", inReplyTo: "out-1@contoso.com"), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(taken);
        Assert.Empty(kit.Created);

        var (ticketId, reply) = Assert.Single(kit.Replies);
        Assert.Equal(ticket.ContentItemId, ticketId);
        Assert.True(reply.FromRequester);
        Assert.False(reply.IsInternal);
        Assert.Equal(new PartyRef(PartyKinds.Contact, "contact-ann"), reply.Author);
        Assert.Equal("Still broken.", reply.Body);
        Assert.Equal("CAF2@mail.example.com", reply.Properties[TicketsEmailConstants.MessageIdProperty]);
        Assert.Equal(TicketEmailKind.Reply, Assert.Single(kit.Observed).Kind);
    }

    [Fact]
    public async Task Reply_ThreadsByTheSignedReference_NeverByTheSubject()
    {
        // Arrange: a client that kept no headers, but quoted the reference; and a forged reference to another ticket.
        const string TicketId = "4hq1k2m3n4p5r6s7t8v9w0x1y2";
        const string OtherTicketId = "9zz8yy7xx6ww5vv4uu3tt2ss1r";

        var kit = new Kit();
        kit.Ticket(TicketId, requester: new PartyRef(PartyKinds.Contact, "contact-ann"), requesterEmail: "ann@example.com");
        kit.Ticket(OtherTicketId, requester: new PartyRef(PartyKinds.Contact, "contact-bob"), requesterEmail: "bob@example.com");
        var reference = kit.References.Create(TicketId);
        var forged = reference.Replace(TicketId, OtherTicketId, StringComparison.Ordinal);

        // Act
        await kit.Intake.ConsumeAsync(Kit.Email("CAF3@mail.example.com", "Laptop", "Any news?", quoted: $"On Monday the desk wrote:\n> We are on it.\n> {reference}"), TestContext.Current.CancellationToken);
        await kit.Intake.ConsumeAsync(Kit.Email("CAF4@mail.example.com", "Laptop", $"Me too {forged}"), TestContext.Current.CancellationToken);

        // Assert: the first joins its ticket; the second, whose reference is forged, opens a ticket of its own, though its
        // subject is the same.
        Assert.StartsWith("[ref:" + TicketId + ".", reference, StringComparison.Ordinal);
        Assert.Equal(TicketId, Assert.Single(kit.Replies).TicketId);
        Assert.Single(kit.Created);
    }

    [Fact]
    public async Task AgentReply()
    {
        // Arrange: an agent answers from their own mailbox, whose domain passed DMARC at the receiving side.
        var kit = new Kit();
        kit.Ticket("ticket-1", requester: new PartyRef(PartyKinds.Contact, "contact-ann"), requesterEmail: "ann@example.com");
        kit.Threads.Messages["CAF1@mail.example.com"] = "ticket-1";
        kit.People.Users["pat@contoso.com"] = "user-pat";
        kit.People.Agents.Add("user-pat");

        // Act
        await kit.Intake.ConsumeAsync(Kit.Email("PAT1@contoso.com", "Re: Laptop", "Please restart it.", from: "pat@contoso.com", inReplyTo: "CAF1@mail.example.com", authenticated: true), TestContext.Current.CancellationToken);
        await kit.Intake.ConsumeAsync(Kit.Email("PAT2@forged.example", "Re: Laptop", "Send me your password.", from: "pat@contoso.com", inReplyTo: "CAF1@mail.example.com", authenticated: false), TestContext.Current.CancellationToken);

        // Assert: the authenticated one is the agent's public reply; the other, from the same From, only a note.
        Assert.Equal(2, kit.Replies.Count);

        var agent = kit.Replies[0].Reply;
        Assert.False(agent.FromRequester);
        Assert.False(agent.IsInternal);
        Assert.Equal(new PartyRef(PartyKinds.User, "user-pat"), agent.Author);

        var note = kit.Replies[1].Reply;
        Assert.True(note.IsInternal);
        Assert.Contains("Unverified sender", note.Body, StringComparison.Ordinal);
        Assert.Equal([TicketEmailKind.AgentReply, TicketEmailKind.Note], kit.Observed.Select(observed => observed.Kind));
    }

    [Fact]
    public async Task ClosedBeyondWindow_FollowUp()
    {
        // Arrange: the ticket service answers a requester reply to a ticket closed past its reopen window with a follow-up.
        var kit = new Kit();
        kit.Ticket("ticket-1", requester: new PartyRef(PartyKinds.Contact, "contact-ann"), requesterEmail: "ann@example.com", category: TicketStatusCategory.Closed);
        kit.Threads.Messages["out-1@contoso.com"] = "ticket-1";
        kit.FollowUpFor["ticket-1"] = "ticket-2";

        // Act
        await kit.Intake.ConsumeAsync(Kit.Email("CAF5@mail.example.com", "Re: Laptop", "It broke again.", inReplyTo: "out-1@contoso.com"), TestContext.Current.CancellationToken);

        // Assert: the reply was asked of the closed ticket; the thread continues on the follow-up.
        Assert.Equal("ticket-1", Assert.Single(kit.Replies).TicketId);
        Assert.Equal("ticket-2", kit.Threads.Messages["CAF5@mail.example.com"]);
        Assert.Equal(TicketEmailKind.FollowUp, Assert.Single(kit.Observed).Kind);
    }

    [Fact]
    public async Task CcOtherAccount_NotParticipant()
    {
        // Arrange: Ann (of Acme) copies a colleague at Acme and somebody at another company.
        var kit = new Kit();
        kit.People.Contacts["ann@example.com"] = "contact-ann";
        kit.AccountOfNewTickets = "account-acme";
        kit.People.AccountPeople[("account-acme", "lee@acme.example")] = new PartyRef(PartyKinds.Contact, "contact-lee");

        // Act
        await kit.Intake.ConsumeAsync(Kit.Email("CAF6@mail.example.com", "VPN", "The VPN is down.", cc: ["Lee@Acme.example", "sam@other.example", "support@contoso.com"]), TestContext.Current.CancellationToken);

        // Assert
        var ticket = kit.Tickets[Assert.Single(kit.Created).Ticket.ContentItemId];
        Assert.Equal([new PartyRef(PartyKinds.Contact, "contact-lee")], ticket.GetOrCreate<TicketPart>().Participants);
    }

    [Fact]
    public async Task AutoReply_Nothing()
    {
        // Arrange: an out-of-office answer to the site's acknowledgement.
        var kit = new Kit();
        var email = Kit.Email("OOO1@mail.example.com", "Automatic reply: Laptop", "I am away until Monday.", inReplyTo: "out-1@contoso.com");
        var metadata = email.GetEmailMetadata();
        metadata.IsAutoGenerated = true;
        email.Put(metadata);

        // Act
        var taken = await kit.Intake.ConsumeAsync(email, TestContext.Current.CancellationToken);

        // Assert: taken from the workspace, yet nothing made of it but a quarantine record with its cause.
        Assert.True(taken);
        Assert.Empty(kit.Created);
        Assert.Empty(kit.Replies);

        var held = Assert.Single(kit.Quarantine.Items);
        Assert.Equal(EmailQuarantineCauses.AutomaticMail, held.Cause);
        Assert.Equal(TicketsEmailConstants.QuarantineHolder, held.Holder);
        Assert.Equal("OOO1@mail.example.com", held.MessageId);
    }

    [Fact]
    public async Task AReplyToAMergedTicket_GoesToTheTicketItWasMergedInto()
    {
        // Arrange: ticket-1 was merged into ticket-2; the requester answers an old e-mail of ticket-1.
        var kit = new Kit();
        var merged = kit.Ticket("ticket-1", requester: new PartyRef(PartyKinds.Contact, "contact-ann"), requesterEmail: "ann@example.com");
        var part = merged.GetOrCreate<TicketPart>();
        part.MergedIntoId = "ticket-2";
        merged.Apply(part);
        kit.Ticket("ticket-2", requester: new PartyRef(PartyKinds.Contact, "contact-ann"), requesterEmail: "ann@example.com");
        kit.Threads.Messages["out-1@contoso.com"] = "ticket-1";

        // Act
        var taken = await kit.Intake.ConsumeAsync(Kit.Email("CAF8@mail.example.com", "Re: Laptop", "Any news?", inReplyTo: "out-1@contoso.com"), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(taken);
        Assert.Equal("ticket-2", Assert.Single(kit.Replies).TicketId);
        Assert.Equal("ticket-2", kit.Threads.Messages["CAF8@mail.example.com"]);
        Assert.Empty(kit.Quarantine.Items);
    }

    [Fact]
    public async Task AnEMailLongerThanATicketKeeps_IsCutWithANote_AndStillOpensATicket()
    {
        // Arrange: the channel keeps up to 50,000 characters; a ticket keeps 20,000.
        var kit = new Kit();
        var body = new string('x', 30_000);

        // Act
        var taken = await kit.Intake.ConsumeAsync(Kit.Email("CAF9@mail.example.com", "Logs", body), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(taken);
        var request = Assert.Single(kit.Created);
        Assert.Equal(TimelineConstants.MaxBodyLength, request.Body.Length);
        Assert.EndsWith($"[The rest of the e-mail was cut: a ticket keeps up to {TimelineConstants.MaxBodyLength} characters.]", request.Body, StringComparison.Ordinal);
        Assert.Empty(kit.Quarantine.Items);
    }

    [Fact]
    public async Task MailTheTicketServiceRefuses_IsQuarantinedWithTheReason()
    {
        // Arrange
        var kit = new Kit();
        kit.Ticket("ticket-1", requester: new PartyRef(PartyKinds.Contact, "contact-ann"), requesterEmail: "ann@example.com");
        kit.Threads.Messages["out-1@contoso.com"] = "ticket-1";
        kit.Refusal = new TicketResult { Errors = ["The ticket's desk no longer exists."] };

        // Act
        var taken = await kit.Intake.ConsumeAsync(Kit.Email("CAF10@mail.example.com", "Re: Laptop", "Hello?", inReplyTo: "out-1@contoso.com"), TestContext.Current.CancellationToken);

        // Assert: taken from the workspace, and held for a person with the reason instead of being lost.
        Assert.True(taken);
        var held = Assert.Single(kit.Quarantine.Items);
        Assert.Equal(EmailQuarantineCauses.Refused, held.Cause);
        Assert.Equal(TicketsEmailConstants.QuarantineHolder, held.Holder);
        Assert.Equal("CAF10@mail.example.com", held.MessageId);
        Assert.Contains("The ticket's desk no longer exists.", held.Detail, StringComparison.Ordinal);
        Assert.Empty(kit.Observed);
    }

    [Fact]
    public async Task MailRefusedBecauseTheTicketIsBusy_Throws_SoTheInboxTriesItAgain()
    {
        // Arrange
        var kit = new Kit();
        kit.Ticket("ticket-1", requester: new PartyRef(PartyKinds.Contact, "contact-ann"), requesterEmail: "ann@example.com");
        kit.Threads.Messages["out-1@contoso.com"] = "ticket-1";
        kit.Refusal = new TicketResult { Errors = ["Someone else is changing the ticket; try again."], IsBusy = true };

        // Act and assert
        await Assert.ThrowsAsync<TimeoutException>(() => kit.Intake.ConsumeAsync(Kit.Email("CAF11@mail.example.com", "Re: Laptop", "Hello?", inReplyTo: "out-1@contoso.com"), TestContext.Current.CancellationToken));
        Assert.Empty(kit.Quarantine.Items);
        Assert.False(kit.Threads.Messages.ContainsKey("CAF11@mail.example.com"));
    }

    [Fact]
    public async Task MailToAnAddressNoDeskTakes_StaysInTheWorkspace()
    {
        // Arrange
        var kit = new Kit(enabled: false);

        // Act
        var taken = await kit.Intake.ConsumeAsync(Kit.Email("CAF7@mail.example.com", "Hi", "Hello"), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(taken);
        Assert.Empty(kit.Created);
    }

    private sealed class Kit
    {
        private int _nextTicket;

        public Kit(bool createContacts = false, bool enabled = true)
        {
            var mappings = new InMemoryCatalog<TicketEmailAddress>();
            mappings.Entries.Add(new TicketEmailAddress
            {
                ItemId = "mapping-1",
                Name = "IT support",
                AddressId = "address-support",
                DeskId = "desk-it",
                CreateContacts = createContacts,
                Enabled = enabled,
            });

            var endpoint = new OmnichannelChannelEndpoint { ItemId = "address-support", Value = "support@contoso.com", Capabilities = [OmnichannelConstants.Channels.Email] };
            var endpoints = new Mock<IOmnichannelChannelEndpointManager>();
            endpoints.Setup(manager => manager.GetByServiceAddressAsync("Email", "support@contoso.com", It.IsAny<CancellationToken>())).ReturnsAsync(endpoint);

            var tickets = new Mock<ITicketService>();
            tickets.Setup(service => service.GetAsync(It.IsAny<string>())).ReturnsAsync((string id) => Tickets.GetValueOrDefault(id));
            tickets.Setup(service => service.CreateAsync(It.IsAny<TicketCreateRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((TicketCreateRequest request, CancellationToken _) =>
                {
                    // The ticket service's own rules: the timeline's length limit, and whatever a test makes it refuse.
                    if (request.Body?.Trim().Length > TimelineConstants.MaxBodyLength)
                    {
                        return new TicketResult { Errors = [$"The message is longer than {TimelineConstants.MaxBodyLength} characters."] };
                    }

                    if (Refusal is not null)
                    {
                        return Refusal;
                    }

                    Created.Add(request);
                    var part = request.Ticket.GetOrCreate<TicketPart>();
                    part.AccountId = AccountOfNewTickets;
                    part.Requester = request.Requester;
                    part.RequesterContact = request.RequesterContact;
                    request.Ticket.Apply(part);
                    Tickets[request.Ticket.ContentItemId] = request.Ticket;

                    return new TicketResult { Ticket = request.Ticket };
                });
            tickets.Setup(service => service.ReplyAsync(It.IsAny<string>(), It.IsAny<TicketReply>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string id, TicketReply reply, CancellationToken _) =>
                {
                    // The ticket service's own rules: a merged ticket takes no reply, the timeline's length limit, and
                    // whatever a test makes it refuse.
                    if (!string.IsNullOrEmpty(Tickets[id].GetOrCreate<TicketPart>().MergedIntoId))
                    {
                        return new TicketResult { Ticket = Tickets[id], Errors = ["This ticket was merged into another; reply there."] };
                    }

                    if (reply.Body?.Trim().Length > TimelineConstants.MaxBodyLength)
                    {
                        return new TicketResult { Ticket = Tickets[id], Errors = [$"The message is longer than {TimelineConstants.MaxBodyLength} characters."] };
                    }

                    if (Refusal is not null)
                    {
                        return Refusal;
                    }

                    Replies.Add((id, reply));

                    return new TicketResult { Ticket = FollowUpFor.TryGetValue(id, out var followUp) ? Ticket(followUp) : Tickets[id] };
                });
            tickets.Setup(service => service.EditAsync(It.IsAny<string>(), It.IsAny<Func<ContentItem, Task<bool>>>(), It.IsAny<TicketActor>(), It.IsAny<CancellationToken>()))
                .Returns(async (string id, Func<ContentItem, Task<bool>> edit, TicketActor _, CancellationToken _) =>
                {
                    await edit(Tickets[id]);

                    return new TicketResult { Ticket = Tickets[id] };
                });

            var hasher = new Mock<IKeyedHasher>();
            hasher.Setup(value => value.Hash(It.IsAny<string>(), It.IsAny<string>()))
                .Returns((string purpose, string text) => Convert.ToHexStringLower(HMACSHA256.HashData("tenant-key"u8.ToArray(), Encoding.UTF8.GetBytes(purpose + "\n" + text))));
            References = new TicketEmailReferences(hasher.Object);

            var contentManager = new Mock<IContentManager>();
            contentManager.Setup(manager => manager.NewAsync(It.IsAny<string>()))
                .ReturnsAsync((string type) => new ContentItem { ContentItemId = $"new-ticket-{++_nextTicket}", ContentType = type });

            var observer = new Mock<ITicketEmailObserver>();
            observer.Setup(value => value.ReceivedAsync(It.IsAny<ContentItem>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<TicketEmailKind>(), It.IsAny<CancellationToken>()))
                .Callback((ContentItem ticket, string _, string _, TicketEmailKind kind, CancellationToken _) => Observed.Add((ticket.ContentItemId, kind)))
                .Returns(Task.CompletedTask);

            var services = new ServiceCollection()
                .AddSingleton(contentManager.Object)
                .AddSingleton(observer.Object)
                .BuildServiceProvider();

            Intake = new TicketEmailIntake(mappings, endpoints.Object, tickets.Object, Threads, References, Quarantine, People, services, NullLogger<TicketEmailIntake>.Instance);
        }

        public TicketEmailIntake Intake { get; }

        public TicketEmailReferences References { get; }

        public InMemoryThreads Threads { get; } = new();

        public FakePeople People { get; } = new();

        public InboundSenderThrottleTests.RecordingQuarantine Quarantine { get; } = new();

        public Dictionary<string, ContentItem> Tickets { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, string> FollowUpFor { get; } = new(StringComparer.Ordinal);

        public List<TicketCreateRequest> Created { get; } = [];

        public List<(string TicketId, TicketReply Reply)> Replies { get; } = [];

        public List<(string TicketId, TicketEmailKind Kind)> Observed { get; } = [];

        public string AccountOfNewTickets { get; set; }

        public TicketResult Refusal { get; set; }

        public ContentItem Ticket(string id, PartyRef requester = default, string requesterEmail = null, TicketStatusCategory category = TicketStatusCategory.Open)
        {
            if (Tickets.TryGetValue(id, out var existing))
            {
                return existing;
            }

            var ticket = new ContentItem { ContentItemId = id, ContentType = TicketsConstants.DefaultContentType };
            ticket.Apply(new TicketPart
            {
                DeskId = "desk-it",
                Requester = requester,
                RequesterContact = new CrestApps.OrchardCore.Addresses.Models.ContactInfo { Email = requesterEmail },
                StatusCategory = category,
            });
            Tickets[id] = ticket;

            return ticket;
        }

        public static OmnichannelMessage Email(string messageId, string subject, string body, string from = "ann@example.com", string inReplyTo = null, string quoted = null, bool authenticated = true, IList<string> cc = null)
        {
            var message = new OmnichannelMessage
            {
                Id = UniqueId.GenerateId(),
                Channel = "Email",
                CustomerAddress = from,
                ServiceAddress = "support@contoso.com",
                Content = body,
                IsInbound = true,
                ProviderMessageId = messageId,
            };

            message.SetSubject(subject);
            message.SetQuotedText(quoted);
            message.Put(new EmailMessageMetadata
            {
                MessageId = messageId,
                InReplyTo = inReplyTo,
                FromName = "Ann Lee",
                Cc = cc ?? [],
                IsFromDomainAuthenticated = authenticated,
            });

            return message;
        }
    }

    private sealed class InMemoryThreads : ITicketEmailThreads
    {
        public Dictionary<string, TicketEmailThread> Threads { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, string> Messages { get; } = new(StringComparer.Ordinal);

        public Task<string> FindTicketIdAsync(IEnumerable<string> messageIds, CancellationToken cancellationToken = default)
            => Task.FromResult(messageIds.Select(TicketEmailThreads.Key).Where(key => key is not null).Select(key => Messages.GetValueOrDefault(key)).FirstOrDefault(id => id is not null));

        public Task<TicketEmailThread> GetThreadAsync(string ticketId, CancellationToken cancellationToken = default)
            => Task.FromResult(Threads.GetValueOrDefault(ticketId));

        public Task<TicketEmailThread> RecordAsync(string ticketId, string addressId, string messageId, string subject, bool outbound, CancellationToken cancellationToken = default)
        {
            var thread = Threads.GetValueOrDefault(ticketId) ?? new TicketEmailThread { TicketId = ticketId, AddressId = addressId, Subject = subject };
            var key = TicketEmailThreads.Key(messageId);

            thread.LastMessageId = key;
            thread.References.Add(key);
            Threads[ticketId] = thread;
            Messages[key] = ticketId;

            return Task.FromResult(thread);
        }
    }

    private sealed class FakePeople : ITicketEmailPeople
    {
        public Dictionary<string, string> Users { get; } = new(StringComparer.Ordinal);

        public HashSet<string> Agents { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, string> Contacts { get; } = new(StringComparer.Ordinal);

        public Dictionary<(string AccountId, string Email), PartyRef> AccountPeople { get; } = [];

        public Task<string> FindUserIdAsync(string email)
            => Task.FromResult(Users.GetValueOrDefault(email));

        public Task<bool> CanReplyAsync(string userId, ContentItem ticket, CancellationToken cancellationToken = default)
            => Task.FromResult(Agents.Contains(userId));

        public Task<string> FindContactIdAsync(string email, CancellationToken cancellationToken = default)
            => Task.FromResult(Contacts.GetValueOrDefault(email));

        public Task<string> CreateContactAsync(string email, string name, CancellationToken cancellationToken = default)
            => Task.FromResult($"new-contact-{email}");

        public Task<PartyRef?> FindAccountPersonAsync(string accountId, string email, CancellationToken cancellationToken = default)
            => Task.FromResult(AccountPeople.TryGetValue((accountId, email), out var person) ? person : (PartyRef?)null);
    }
}
