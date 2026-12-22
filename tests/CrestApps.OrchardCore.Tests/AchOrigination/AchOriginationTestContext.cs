using CrestApps.Core.Services;
using CrestApps.OrchardCore.Ach.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Core.Handlers;
using CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Services;
using CrestApps.OrchardCore.Banking.Core.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Tests.Banking;
using CrestApps.OrchardCore.Tests.Checks;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Modules;
using OrchardCore.Settings;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.AchOrigination;

/// <summary>
/// ACH Origination over in-memory stores: originators, the file registry, returns and notices of change, with the
/// library's writer, reader and banking calendar.
/// </summary>
internal sealed class AchOriginationTestContext
{
    /// <summary>
    /// The first banking day after the day the tests run on, a Monday.
    /// </summary>
    public static readonly DateOnly Arrival = new(2026, 11, 16);

    public AchOriginationTestContext(ChecksTestContext checks = null, InMemoryNumberSequence numbers = null, KeyedDistributedLock locks = null)
    {
        var localClock = (checks ??= new ChecksTestContext()).LocalClock;

        Banking = checks.Banking;
        Numbers = numbers ?? new InMemoryNumberSequence();
        Locks = locks ?? new KeyedDistributedLock();

        var clock = new Mock<IClock>();
        var site = new SiteSettings();
        var siteService = new Mock<ISiteService>();
        var session = new Mock<ISession>();

        clock.SetupGet(entry => entry.UtcNow).Returns(() => Banking.Now);
        siteService.Setup(entry => entry.GetSiteSettingsAsync()).ReturnsAsync(() =>
        {
            site.Put(Settings);

            return site;
        });
        session.Setup(entry => entry.SaveChangesAsync(It.IsAny<CancellationToken>())).Returns((CancellationToken token) =>
        {
            token.ThrowIfCancellationRequested();
            Commits++;

            return Task.CompletedTask;
        });

        var validators = new[] { new UnitedStatesBankRoutingValidator() };

        Transports = [new ManualAchFileTransport(RecipeRoundTrip.Localizer<ManualAchFileTransport>())];
        ProfileManager = new NamedCatalogManager<AchOriginatorProfile>(
            Profiles,
            [new AchOriginatorProfileHandler(Banking.Store, Profiles, validators, Transports, clock.Object, RecipeRoundTrip.Localizer<AchOriginatorProfileHandler>())],
            NullLogger<NamedCatalogManager<AchOriginatorProfile>>.Instance);
        Upgrade = new NachaOriginSettingsUpgrade(ProfileManager);
        Banking.Handlers.Add(new NachaOriginSettingsUpgradeHandler(Upgrade));
        ProfileService = new AchOriginatorProfileService(Upgrade, Banking.Manager);
        FileService = new AchFileService(
            Files,
            Entries,
            Items,
            Contents,
            Profiles,
            Banking.Manager,
            Banking.Service,
            validators,
            Numbers,
            new AchFileWriter(),
            new AchFileReader(),
            new FederalReserveBankingCalendar(),
            Transports,
            Handlers,
            Observers,
            siteService.Object,
            Banking.HttpContextAccessor,
            Locks,
            session.Object,
            localClock,
            clock.Object,
            Logger,
            RecipeRoundTrip.Localizer<AchFileService>());
        ReturnService = new AchReturnService(
            Items,
            Files,
            Entries,
            Profiles,
            Banking.Manager,
            Banking.Service,
            Banking.Protector,
            new AchFileReader(),
            new AchReturnClassifier(),
            new FederalReserveBankingCalendar(),
            Transports,
            Handlers,
            Observers,
            siteService.Object,
            Banking.HttpContextAccessor,
            Locks,
            session.Object,
            localClock,
            clock.Object,
            ReturnLog,
            RecipeRoundTrip.Localizer<AchReturnService>());
        Observers.Add(Observer);
    }

    public BankingTestContext Banking { get; }

    public RecordingLogger<AchReturnService> ReturnLog { get; } = new();

    public AchOriginationSettings Settings { get; } = new();

    public InMemoryNumberSequence Numbers { get; }

    public KeyedDistributedLock Locks { get; }

    public InMemoryNamedCatalog<AchOriginatorProfile> Profiles { get; } = new();

    public NamedCatalogManager<AchOriginatorProfile> ProfileManager { get; }

    public NachaOriginSettingsUpgrade Upgrade { get; }

    public AchOriginatorProfileService ProfileService { get; }

    public InMemoryAchOriginatedFileStore Files { get; } = new();

    public InMemoryAchOriginatedEntryStore Entries { get; } = new();

    public InMemoryAchFileContentStore Contents { get; } = new();

    public InMemoryAchReturnItemStore Items { get; } = new();

    public List<IAchFileTransport> Transports { get; }

    public List<IAchEntryHandler> Handlers { get; } = [];

    public List<IAchOriginationObserver> Observers { get; } = [];

    public RecordingAchOriginationObserver Observer { get; } = new();

    public RecordingLogger<AchFileService> Logger { get; } = new();

    public AchFileService FileService { get; }

    public AchReturnService ReturnService { get; }

    /// <summary>
    /// Gets how many times the services saved their unit of work.
    /// </summary>
    public int Commits { get; private set; }

    /// <summary>
    /// Adds an originator to an account of the business, a new one unless the test gives it.
    /// </summary>
    public async Task<AchOriginatorProfile> OriginatorAsync(BankAccount account = null, bool offset = false, Action<AchOriginatorProfile> change = null)
    {
        account ??= await Banking.CreateAsync("900000001", name: "Payroll funding");

        var profile = await ProfileManager.NewAsync();

        profile.Name = account.Name;
        profile.IsEnabled = true;
        profile.BankAccountId = account.ItemId;
        profile.ImmediateDestinationName = "FIRST BANK";
        profile.ImmediateOrigin = "1123456789";
        profile.ImmediateOriginName = "CONTOSO LTD";
        profile.CompanyName = "CONTOSO LTD";
        profile.CompanyIdentification = "1123456789";
        profile.CompanyEntryDescription = "PAYROLL";
        profile.IncludeOffset = offset;
        change?.Invoke(profile);

        var validation = await ProfileManager.ValidateAsync(profile);

        Assert.True(validation.Succeeded, string.Join(" ", validation.Errors.Select(error => error.ErrorMessage)));
        await ProfileManager.CreateAsync(profile);

        return profile;
    }

    /// <summary>
    /// Adds a payee's or a customer's verified account.
    /// </summary>
    public async Task<BankAccount> AccountAsync(string accountNumber = "123456789", string ownerId = "pat")
    {
        var account = await Banking.CreateAsync(accountNumber, new PartyRef("Contact", ownerId), "Account of " + ownerId);

        Assert.True(await Banking.Service.ChangeStatusAsync(account, BankAccountStatus.Verified, "Called the bank"));

        return account;
    }

    /// <summary>
    /// Asks for a file with one batch of entries of the test's own kind.
    /// </summary>
    public static AchFileCreateRequest Request(AchOriginatorProfile profile, string groupId, params AchFileCreateEntry[] entries)
        => new()
        {
            Profile = profile,
            OwnerKind = RecordingAchEntryHandler.Kind,
            GroupId = groupId,
            Batches =
            {
                new AchFileCreateBatch { SecCode = "PPD", EntryDescription = "PAYROLL", EffectiveDate = Arrival, Entries = [.. entries] },
            },
        };

    public static AchFileCreateEntry Entry(BankAccount account, string ownerId, decimal amount, bool debit = false)
        => new() { OwnerId = ownerId, BankAccountId = account.ItemId, Name = "Pat Doe", IndividualId = ownerId, Amount = amount, IsDebit = debit };
}
