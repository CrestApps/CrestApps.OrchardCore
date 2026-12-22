using System.Globalization;
using System.Text;
using CrestApps.Core;
using CrestApps.OrchardCore.Ach.Models;
using CrestApps.OrchardCore.Ach.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.BankDebits.Core.Handlers;
using CrestApps.OrchardCore.Banking.BankDebits.Core.Services;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.BankDebits.Services;
using CrestApps.OrchardCore.Banking.Core.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PaymentAuthorizations;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.AchOrigination;
using CrestApps.OrchardCore.Tests.Checks;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Modules;
using OrchardCore.Settings;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.BankDebits;

/// <summary>
/// Bank debits over in-memory stores, on top of the real file registry and the real rules of authorizations.
/// </summary>
internal sealed class BankDebitsTestContext
{
    public const string MethodId = "method-1";

    public static readonly PartyRef Payer = new("Contact", "pat");

    private int _returns;

    public BankDebitsTestContext()
    {
        var checks = new ChecksTestContext();
        var clock = new Mock<IClock>();
        var siteService = new Mock<ISiteService>();
        var session = new Mock<ISession>();
        var validators = new[] { new UnitedStatesBankRoutingValidator() };

        Ach = new AchOriginationTestContext(checks);
        clock.SetupGet(entry => entry.UtcNow).Returns(() => Ach.Banking.Now);
        siteService.Setup(entry => entry.GetSiteSettingsAsync()).ReturnsAsync(() =>
        {
            // A site keeps the settings it read, and saving them gives a new one.
            var site = new SiteSettings();

            site.Put(Settings);

            return site;
        });

        Authorizations = new InMemoryPaymentAuthorizationService(() => DateOnly.FromDateTime(Ach.Banking.Now));

        var rules = new BankDebitRules(Store, Ach.Banking.Manager, Authorizations, Sources, validators, siteService.Object, RecipeRoundTrip.Localizer<BankDebitRules>());
        var changes = new BankDebitChanges(Store, Mock.Of<ILeasedWorkQueue<BankDebitWork>>(), new ServiceCollection().BuildServiceProvider(), Ach.Banking.HttpContextAccessor, clock.Object);

        Sources.Add(Balances);
        EntryHandler = new BankDebitAchEntryHandler(
            Store,
            rules,
            changes,
            new AchReturnClassifier(),
            new FederalReserveBankingCalendar(),
            siteService.Object,
            checks.LocalClock,
            clock.Object,
            RecipeRoundTrip.Localizer<BankDebitAchEntryHandler>());
        var transmissions = new BankDebitTransmissions(Store, changes, new FederalReserveBankingCalendar(), siteService.Object, checks.LocalClock, clock.Object);

        FileObserver = new BankDebitFileObserver(transmissions);
        Ach.Handlers.Add(EntryHandler);
        Ach.Observers.Add(FileObserver);
        Service = new BankDebitService(
            Store,
            rules,
            changes,
            transmissions,
            [new NachaBankDebitProvider(Ach.FileService, Ach.Items, siteService.Object, RecipeRoundTrip.Localizer<NachaBankDebitProvider>())],
            Ach.Banking.Manager,
            Authorizations,
            Ach.Profiles,
            Ach.FileService,
            new FederalReserveBankingCalendar(),
            siteService.Object,
            Ach.Banking.HttpContextAccessor,
            Ach.Locks,
            session.Object,
            checks.LocalClock,
            clock.Object,
            RecipeRoundTrip.Localizer<BankDebitService>());
    }

    public AchOriginationTestContext Ach { get; }

    public BankDebitSettings Settings { get; } = new();

    public InMemoryBankDebitStore Store { get; } = new();

    public InMemoryPaymentAuthorizationService Authorizations { get; }

    public BankDebitService Service { get; }

    public BankDebitAchEntryHandler EntryHandler { get; }

    public BankDebitFileObserver FileObserver { get; }

    /// <summary>
    /// What is still owed for each balance.
    /// </summary>
    public InMemoryBankDebitSource Balances { get; } = new();

    /// <summary>
    /// What answers for the balances. Emptied, it is a site whose feature that asked for the debits is off.
    /// </summary>
    public List<IBankDebitSource> Sources { get; } = [];

    /// <summary>
    /// Adds an active authorization of the payer for their payment method, with the last digits the test gives.
    /// </summary>
    public PaymentAuthorization Authorize(string last4, decimal maxAmount = 5_000m, PaymentAuthorizationSourceScope sourceScope = PaymentAuthorizationSourceScope.Any)
    {
        var authorization = new PaymentAuthorization
        {
            ItemId = "authorization-" + (Authorizations.Authorizations.Count + 1),
            Payer = Payer,
            PayerName = "Pat Doe",
            Rail = PaymentAuthorizationsConstants.Rails.BankDebit,
            MethodReference = MethodId,
            MethodLabel = "Bank account",
            Last4 = last4,
            Status = PaymentAuthorizationStatus.Active,
            CreatedUtc = Ach.Banking.Now,
            GrantedUtc = Ach.Banking.Now,
            Scope = new PaymentAuthorizationScope
            {
                SourceScope = sourceScope,
                Source = sourceScope == PaymentAuthorizationSourceScope.Record ? Source("1") : default,
                Frequency = PaymentAuthorizationFrequency.AsNeeded,
                MaxAmount = maxAmount,
                Currency = "USD",
                StartDate = DateOnly.FromDateTime(Ach.Banking.Now),
            },
        };

        authorization.Put(new BankDebitAuthorizationDetails { HolderType = BankAccountHolderType.Business });
        Authorizations.Authorizations.Add(authorization);

        return authorization;
    }

    /// <summary>
    /// Asks for a debit of an account for one balance.
    /// </summary>
    public static BankDebitRequest Request(BankAccount account, string sourceId = "1", decimal amount = 125.50m)
        => new()
        {
            IdempotencyKey = "payment-" + sourceId,
            Payer = Payer,
            PayerName = "Pat Doe",
            AccountOwners = [Payer],
            Amount = amount,
            Currency = "USD",
            BankAccountId = account.ItemId,
            MethodReference = MethodId,
            Source = Source(sourceId),
            CoveredBy = [Source(sourceId)],
            Description = "Invoice " + sourceId,
        };

    public static RecordRef Source(string id)
        => new("Transaction", id);

    /// <summary>
    /// Puts every waiting debit in a file, which has to take them all, and returns its ID.
    /// </summary>
    public async Task<string> FileAsync(AchOriginatorProfile originator)
    {
        var result = await Service.CreateFileAsync(new BankDebitFileRequest { OriginatorId = originator.ItemId }, TestContext.Current.CancellationToken);

        Assert.True(result.FileId is not null, string.Join(' ', result.Problems));

        return result.FileId;
    }

    /// <summary>
    /// Records that a person uploaded the file on the bank's site.
    /// </summary>
    public async Task SendAsync(string fileId)
    {
        var result = await Ach.FileService.MarkTransmittedAsync(fileId, "pat");

        Assert.True(result.Succeeded, result.Message);
    }

    /// <summary>
    /// Imports and applies the bank's correction of the account of a debit.
    /// </summary>
    public async Task CorrectAsync(BankDebit debit, string code, string correctedData, bool isImportedByHand = false)
    {
        var content = AchReturnFiles.Build(AchReturnFiles.Notice(Ach.Entries.Entries.Single(entry => entry.TraceNumber == debit.Current.TraceNumber), code, correctedData));

        if (isImportedByHand)
        {
            await Ach.ReturnService.ImportAsync(new AchReturnImportRequest { Content = content, FileName = "corrections.txt", ApplyNotices = true }, TestContext.Current.CancellationToken);

            return;
        }

        var transport = new StubAchFileTransport();
        var profile = Ach.Profiles.Entries.Single();
        var transportName = profile.TransportName;

        transport.Waiting.Add(new AchIncomingFile { Key = "corrections", FileName = "corrections.txt", Content = Encoding.ASCII.GetBytes(content) });
        Ach.Transports.Add(transport);
        profile.TransportName = transport.Name;
        await Ach.ReturnService.ReceiveAsync(applyNotices: true, TestContext.Current.CancellationToken);
        profile.TransportName = transportName;
        Ach.Transports.Remove(transport);
    }

    /// <summary>
    /// Imports the bank's return of the debit as it was last presented.
    /// </summary>
    public async Task ReturnAsync(BankDebit debit, string code)
    {
        var trace = debit.Current.TraceNumber;
        var entry = Ach.Entries.Entries.Single(candidate => candidate.TraceNumber == trace);

        _returns++;
        await Ach.ReturnService.ImportAsync(new AchReturnImportRequest
        {
            Content = AchReturnFiles.Build(AchReturnFiles.Return(entry, code) with { BankTrace = "02100002" + _returns.ToString("D7", CultureInfo.InvariantCulture) }),
            FileName = "returns-" + _returns.ToString(CultureInfo.InvariantCulture) + ".txt",
        }, TestContext.Current.CancellationToken);
    }
}
