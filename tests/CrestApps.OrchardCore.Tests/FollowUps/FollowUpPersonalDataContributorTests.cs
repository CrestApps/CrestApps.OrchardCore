using CrestApps.OrchardCore.Customers.Core.Models;
using CrestApps.OrchardCore.Customers.Core.Services;
using CrestApps.OrchardCore.Customers.Handlers;
using CrestApps.OrchardCore.FollowUps;
using CrestApps.OrchardCore.FollowUps.Core.Models;
using CrestApps.OrchardCore.FollowUps.Core.Services;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.Omnichannel.Managements.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.PersonalData;
using CrestApps.OrchardCore.PersonalData.Core.Services;
using CrestApps.OrchardCore.PhoneNumbers.Core.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.Customers;
using CrestApps.OrchardCore.Tests.Modules.Omnichannel;
using CrestApps.OrchardCore.Tests.Modules.Omnichannel.Managements;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.FollowUps;

/// <summary>
/// What a personal data request finds in follow-ups, and what an erasure leaves of them.
/// </summary>
public sealed class FollowUpPersonalDataContributorTests
{
    private const string UserId = "user-1";
    private const string Email = "ana@example.com";

    [Fact]
    public async Task Export_ListsWhatIsKept_ForTheAccountAndForTheirCustomerRecord()
    {
        // Arrange
        await using var store = await CreateStoreAsync();
        await store.SaveAsync(
            Create("to-user", new PartyRef(PartyKinds.User, UserId), FollowUpState.Active),
            Create("to-customer", new PartyRef(PartyKinds.Customer, "customer-1"), FollowUpState.Canceled),
            Create("to-account", new PartyRef(PartyKinds.Account, "account-1"), FollowUpState.Active),
            Create("to-other", new PartyRef(PartyKinds.User, "user-2"), FollowUpState.Active),
            Create("to-nobody", default, FollowUpState.Active));

        // Act
        var records = await ExportAsync(store, new PersonalDataSubject(UserId, Email));

        // Assert: not the account's, whose address the person shares.
        Assert.Equal(["to-customer", "to-user"], records.Select(record => record.Id).Order());

        var fields = records.Single(record => record.Id == "to-user").Fields;
        Assert.Equal("Proposal:to-user", fields["Subject"]);
        Assert.Equal($"User:{UserId}", fields["Recipient"]);
        Assert.Equal("Active", fields["State"]);
        Assert.Equal("Ana asked to wait.", fields["StateReason"]);
        Assert.Equal("Ana", fields["Data.Name"]);
        Assert.Equal("Sent", fields["Step1.Status"]);
        Assert.Equal("Ana was called.", fields["Step1.Note"]);
    }

    [Fact]
    public async Task Export_FindsAPersonWithoutAnAccount_ByEmail()
    {
        // Arrange
        await using var store = await CreateStoreAsync();
        await store.SaveAsync(
            Create("to-customer", new PartyRef(PartyKinds.Customer, "customer-1"), FollowUpState.Active),
            Create("to-other", new PartyRef(PartyKinds.Customer, "customer-2"), FollowUpState.Active));

        // Act
        var records = await ExportAsync(store, new PersonalDataSubject(email: Email));

        // Assert
        Assert.Equal("to-customer", Assert.Single(records).Id);
    }

    [Theory]
    [InlineData("customer", "customer-1", "Customer:customer-1")]
    [InlineData("user", UserId, "User:user-1")]
    [InlineData("Vendor", "vendor-1", "Vendor:vendor-1")]
    public async Task Schedule_StoresTheRecipientsKind_AsItsSourceSpellsIt(string kind, string id, string stored)
    {
        // Arrange: a caller, such as a workflow, types the kind in another case. No source knows vendors.
        await using var store = await CreateStoreAsync();

        // Act
        var followUp = await store.InScopeAsync(services => services.GetRequiredService<IFollowUpService>().ScheduleAsync(
            new FollowUpRequest
            {
                Kind = "ProposalFollowUp",
                Subject = new RecordRef("Proposal", "1"),
                AnchorUtc = store.UtcNow,
                Recipient = new PartyRef(kind, id),
            },
            TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(stored, (await store.LoadAllAsync())[followUp.ItemId].Recipient.ToString());

        if (kind != "Vendor")
        {
            Assert.Equal(followUp.ItemId, Assert.Single(await ExportAsync(store, new PersonalDataSubject(UserId, Email))).Id);
        }
    }

    [Fact]
    public async Task ACustomerKnownOnlyByPhone_IsExportedAndErased_FromTheirRecord()
    {
        // Arrange
        await using var store = await CreateStoreAsync();
        await store.SaveAsync(
            Create("to-customer", new PartyRef(PartyKinds.Customer, "customer-9"), FollowUpState.Active),
            Create("to-other", new PartyRef(PartyKinds.Customer, "customer-8"), FollowUpState.Active));
        var customer = new Customer { ItemId = "customer-9", DisplayName = "Ana", Phone = "+17025550100" };

        // Act
        var export = await store.InScopeAsync(services => CreatePrivacyService(services).ExportAsync(customer, "admin", TestContext.Current.CancellationToken));
        await store.InScopeAsync(async services =>
        {
            await CreatePrivacyService(services).EraseAsync(customer, "admin", TestContext.Current.CancellationToken);

            return true;
        });

        // Assert
        Assert.Equal("to-customer", Assert.Single(export["personalData"]["records"].AsArray())["id"].GetValue<string>());

        var stored = await store.LoadAllAsync();
        Assert.Equal(FollowUpState.Canceled, stored["to-customer"].State);
        Assert.True(stored["to-customer"].Recipient.IsEmpty);
        Assert.Equal(FollowUpState.Active, stored["to-other"].State);
    }

    [Fact]
    public async Task AContactKnownOnlyByPhone_IsFound_ThroughTheCrm()
    {
        // Arrange
        var (connectionString, databasePath) = ContactPhoneTestStore.CreateDatabase("follow-ups-crm");
        var contacts = await ContactPhoneTestStore.CreateAsync(connectionString);

        try
        {
            var contact = ContactPhoneTestStore.CreateRecord(ContactPhoneTestStore.ContactContentType, ("Cell", "+17025550100"));
            var other = ContactPhoneTestStore.CreateRecord(ContactPhoneTestStore.ContactContentType, ("Cell", "+17025550199"));
            await ContactPhoneTestStore.SaveAsync(contacts, contact, other);

            await using var store = await CreateStoreAsync();
            await store.SaveAsync(
                Create("to-contact", new PartyRef(PartyKinds.Contact, contact.ContentItemId), FollowUpState.Active),
                Create("to-other", new PartyRef(PartyKinds.Contact, other.ContentItemId), FollowUpState.Active));

            await using var session = contacts.CreateSession();
            var crm = new CrmContactPersonalDataContributor(
                new CrmPersonalDataContacts(session, new DefaultPhoneNumberService()),
                TestContactMethods.Accessor,
                Mock.Of<IContentManager>(),
                new PassThroughStringLocalizer<CrmContactPersonalDataContributor>(),
                []);

            // Act
            var export = await store.InScopeAsync(services => new DefaultPersonalDataService([CreateContributor(services), crm], services.GetRequiredService<IClock>())
                .ExportAsync(new PersonalDataSubject(phoneNumber: "+1 (702) 555-0100"), TestContext.Current.CancellationToken));

            // Assert
            Assert.Equal("to-contact", Assert.Single(export.Records, record => record.Kind == "FollowUp").Id);
        }
        finally
        {
            TemporarySqliteDatabase.DisposeAndDelete(contacts, databasePath);
        }
    }

    [Fact]
    public async Task Anonymize_CancelsAnOpenFollowUp_AndRemovesWhatItKeepsAboutThePerson()
    {
        // Arrange
        await using var store = await CreateStoreAsync();
        await store.SaveAsync(
            Create("open", new PartyRef(PartyKinds.User, UserId), FollowUpState.Active),
            Create("ended", new PartyRef(PartyKinds.User, UserId), FollowUpState.Completed),
            Create("to-other", new PartyRef(PartyKinds.User, "user-2"), FollowUpState.Active));

        // Act
        var result = await AnonymizeAsync(store, new PersonalDataSubject(UserId));

        // Assert
        Assert.Equal(2, result.Records["FollowUp"]);

        var stored = await store.LoadAllAsync();
        Assert.All([stored["open"], stored["ended"]], followUp =>
        {
            Assert.True(followUp.Recipient.IsEmpty);
            Assert.Empty(followUp.Data);
            Assert.Null(followUp.LastError);
            Assert.Null(followUp.Steps[0].Note);
            Assert.Equal(FollowUpStepStatus.Sent, followUp.Steps[0].Status);
            Assert.Equal("Proposal", followUp.Subject.Kind);
        });
        Assert.Equal(FollowUpState.Canceled, stored["open"].State);
        Assert.Equal(FollowUpStepStatus.Canceled, stored["open"].Steps[1].Status);
        Assert.Equal(LeasedWorkItemStatus.Completed, stored["open"].Status);
        Assert.Equal(FollowUpState.Completed, stored["ended"].State);
        Assert.Null(stored["ended"].StateReason);
        Assert.Equal("Ana", stored["to-other"].Data["Name"]);
        Assert.Equal(FollowUpState.Active, stored["to-other"].State);
        Assert.Empty(await ExportAsync(store, new PersonalDataSubject(UserId)));
    }

    [Fact]
    public async Task Anonymize_ChangesNothing_WhenTheRequestIsNotSaved()
    {
        // Arrange
        await using var store = await CreateStoreAsync();
        await store.SaveAsync(Create("open", new PartyRef(PartyKinds.User, UserId), FollowUpState.Active));

        // Act: the erasure fails later on, so its session is never saved.
        await using (var scope = store.Services.CreateAsyncScope())
        {
            await CreateContributor(scope.ServiceProvider).AnonymizeAsync(CreateContext(new PersonalDataSubject(UserId)), TestContext.Current.CancellationToken);
            await scope.ServiceProvider.GetRequiredService<global::YesSql.ISession>().CancelAsync();
        }

        await store.InScopeAsync(_ => Task.FromResult(true));

        // Assert
        var stored = (await store.LoadAllAsync())["open"];
        Assert.Equal(FollowUpState.Active, stored.State);
        Assert.Equal("Ana", stored.Data["Name"]);
    }

    [Fact]
    public void RecordStep_AfterAnErasure_KeepsNoNoteOfTheStepThatWasOnItsWay()
    {
        // Arrange: the handler was sending step 2 while the person's data was erased.
        var followUp = Create("open", new PartyRef(PartyKinds.User, UserId), FollowUpState.Active);
        var now = new DateTime(2026, 1, 15, 18, 0, 0, DateTimeKind.Utc);
        FollowUpTransitions.Apply(followUp, new FollowUpRequestedChange { ItemId = "change", Kind = FollowUpChangeKind.Canceled, ErasesPersonalData = true, RequestedUtc = now });

        // Act
        FollowUpTransitions.RecordStep(followUp, 2, FollowUpStepResult.Sent("Sent to ana@example.com."), now.AddMinutes(1));

        // Assert
        Assert.Equal(FollowUpStepStatus.Sent, followUp.Steps[1].Status);
        Assert.Null(followUp.Steps[1].Note);
    }

    private static Task<FollowUpStoreFixture> CreateStoreAsync()
        => FollowUpStoreFixture.CreateAsync(services =>
        {
            services.AddFollowUpKind("ProposalFollowUp", kind => kind.DefaultOffsets = [TimeSpan.FromDays(2)]);
            services.AddScoped<IPartySource>(_ => new EmailSource(PartyKinds.Customer, "customer-1"));
            services.AddScoped<IPartySource>(_ => new EmailSource(PartyKinds.Account, "account-1"));
        });

    private static DefaultCustomerPrivacyService CreatePrivacyService(IServiceProvider services)
    {
        var clock = services.GetRequiredService<IClock>();

        return new DefaultCustomerPrivacyService(
            new InMemoryCustomerStore(),
            [new PersonalDataCustomerPrivacyHandler(new DefaultPersonalDataService([CreateContributor(services)], clock))],
            clock);
    }

    private static Task<IList<PersonalDataRecord>> ExportAsync(FollowUpStoreFixture store, PersonalDataSubject subject)
        => store.InScopeAsync(async services =>
        {
            var export = new PersonalDataExport();

            await CreateContributor(services).ExportAsync(new PersonalDataExportContext(subject, export), TestContext.Current.CancellationToken);

            return export.Records;
        });

    private static Task<PersonalDataAnonymizeResult> AnonymizeAsync(FollowUpStoreFixture store, PersonalDataSubject subject)
        => store.InScopeAsync(async services =>
        {
            var context = CreateContext(subject);

            await CreateContributor(services).AnonymizeAsync(context, TestContext.Current.CancellationToken);

            return context.Result;
        });

    private static PersonalDataAnonymizeContext CreateContext(PersonalDataSubject subject)
        => new(subject, replacementText: null, new PersonalDataAnonymizeResult());

    private static FollowUpPersonalDataContributor CreateContributor(IServiceProvider services)
        => ActivatorUtilities.CreateInstance<FollowUpPersonalDataContributor>(services);

    private static FollowUp Create(string id, PartyRef recipient, FollowUpState state)
    {
        var createdUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var open = state is FollowUpState.Active or FollowUpState.Paused;

        return new FollowUp
        {
            ItemId = id,
            Kind = "ProposalFollowUp",
            Subject = new RecordRef("Proposal", id),
            Recipient = recipient,
            State = state,
            StateReason = "Ana asked to wait.",
            LastError = "ana@example.com was refused.",
            Data = new Dictionary<string, string> { ["Name"] = "Ana" },
            AnchorUtc = createdUtc,
            CreatedUtc = createdUtc,
            ClosedUtc = open ? null : createdUtc,
            NextAttemptUtc = createdUtc.AddDays(60),
            Status = open ? LeasedWorkItemStatus.Pending : LeasedWorkItemStatus.Completed,
            Steps =
            [
                new FollowUpStep { Number = 1, DueUtc = createdUtc, CompletedUtc = createdUtc, Status = FollowUpStepStatus.Sent, Note = "Ana was called." },
                new FollowUpStep { Number = 2, DueUtc = createdUtc.AddDays(60), Status = open ? FollowUpStepStatus.Scheduled : FollowUpStepStatus.Skipped },
            ],
        };
    }

    // A source with one party, at the person's address.
    private sealed class EmailSource(string kind, string id) : IPartySource
    {
        public string Kind { get; } = kind;

        public Task<IReadOnlyList<PartyOption>> SearchAsync(string query, int count, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<PartyOption>>([]);

        public Task<IReadOnlyDictionary<string, string>> GetNamesAsync(IReadOnlyCollection<string> ids, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>());

        public Task<IReadOnlyList<string>> FindIdsByEmailAsync(string email, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<string>>(email == Email ? [id] : []);
    }
}
