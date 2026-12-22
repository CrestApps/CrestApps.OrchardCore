using CrestApps.OrchardCore.FollowUps.Core.Models;
using CrestApps.OrchardCore.FollowUps.Core.Services;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.PersonalData;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.WorkQueues;
using Microsoft.Extensions.DependencyInjection;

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
            services.AddScoped<IPartySource>(_ => new EmailSource(PartyKinds.Customer, "customer-1"));
            services.AddScoped<IPartySource>(_ => new EmailSource(PartyKinds.Account, "account-1"));
        });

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
