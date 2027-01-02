using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Banking.DirectDeposit;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.EftOrigination;
using CrestApps.OrchardCore.Banking.EftOrigination.Core.Formats;
using CrestApps.OrchardCore.Banking.EftOrigination.Core.Handlers;
using CrestApps.OrchardCore.Banking.EftOrigination.Core.Services;
using CrestApps.OrchardCore.Banking.EftOrigination.Models;
using CrestApps.OrchardCore.Banking.EftOrigination.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Eft.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Tests.Banking;
using CrestApps.OrchardCore.Tests.Disbursements;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.EftOrigination;

/// <summary>
/// The disbursement services with the EFT bank file provider, over in-memory stores.
/// </summary>
internal sealed class EftOriginationTestContext
{
    private readonly IEftFileFormat[] _otherFormats;

    public EftOriginationTestContext(params IEftFileFormat[] otherFormats)
    {
        _otherFormats = otherFormats;

        var clock = new Mock<IClock>();

        clock.SetupGet(entry => entry.UtcNow).Returns(() => Banking.Now);

        Disbursements = new DisbursementsTestContext(context =>
        [
            new EftDisbursementProvider(Files(context), RecipeRoundTrip.Localizer<EftDisbursementProvider>()),
        ]);
        ProfileManager = new NamedCatalogManager<EftOriginatorProfile>(
            Profiles,
            [new EftOriginatorProfileHandler(Banking.Store, Profiles, FileService, clock.Object, RecipeRoundTrip.Localizer<EftOriginatorProfileHandler>())],
            NullLogger<NamedCatalogManager<EftOriginatorProfile>>.Instance);
    }

    public DisbursementsTestContext Disbursements { get; }

    /// <summary>
    /// Gets the service that makes the files.
    /// </summary>
    public EftFileService FileService { get; private set; }

    /// <summary>
    /// Gets the number sequences, which a test can make busy.
    /// </summary>
    public BusyNumberSequence Numbers { get; private set; }

    /// <summary>
    /// Gets how many times a full account number was read.
    /// </summary>
    public int Reveals => Banking.Observer.Changes.Count(change => change.Has(BankAccountChangeKind.NumberRevealed));

    public BankingTestContext Banking => Disbursements.Banking;

    public InMemoryNamedCatalog<EftOriginatorProfile> Profiles { get; } = new();

    public NamedCatalogManager<EftOriginatorProfile> ProfileManager { get; }

    /// <summary>
    /// Adds the business's Canadian account and the originator that sends from it.
    /// </summary>
    public async Task<BankAccount> OriginAsync(Action<Cpa005OriginatorSettings> change = null, string name = "Payroll", string accountNumber = "7654321", decimal? limit = null)
    {
        var account = await Banking.CreateCanadianAsync(accountNumber, name: name + " funding");
        var profile = await ProfileManager.NewAsync();

        Fill(profile, account.ItemId, change);
        profile.Name = name;
        profile.MaxFileCredits = limit;

        var validation = await ProfileManager.ValidateAsync(profile);

        Assert.True(validation.Succeeded, string.Join(" ", validation.Errors.Select(error => error.ErrorMessage)));
        await ProfileManager.CreateAsync(profile);

        return account;
    }

    /// <summary>
    /// Adds a payee's verified Canadian account.
    /// </summary>
    public async Task<BankAccount> PayeeAsync(string staffId = "pat")
    {
        var account = await Banking.CreateCanadianAsync("1234567", new PartyRef("Staff", staffId), "Pay account");

        Assert.True(await Banking.Service.ChangeStatusAsync(account, BankAccountStatus.Verified, "Void cheque"));

        return account;
    }

    public async Task<Disbursement> DisburseAsync(BankAccount origin, BankAccount payee, string sourceId, decimal amount = 1250.50m, string purpose = null, string payeeName = "Pat Doe")
    {
        var result = await Disbursements.Service.CreateAsync(new DisbursementRequest
        {
            Payee = payee.Owner,
            PayeeName = payeeName,
            Amount = amount,
            Currency = origin.Currency,
            Method = DisbursementsConstants.Methods.Eft,
            SourceBankAccountId = origin.ItemId,
            DestinationBankAccountId = payee.ItemId,
            SourceKind = "Bill",
            Purpose = purpose,
            SourceId = sourceId,
        });

        Assert.True(result.Succeeded, string.Join(" ", result.Errors));

        return result.Disbursement;
    }

    public async Task<(DisbursementBatch Batch, IReadOnlyList<string> Errors)> ReleaseAsync(params Disbursement[] disbursements)
    {
        var (batch, problems) = await Disbursements.Service.CreateBatchAsync(
            DisbursementsConstants.Providers.Eft,
            disbursements.Select(disbursement => disbursement.ItemId),
            new DateOnly(2026, 11, 16));

        Assert.Empty(problems);

        return (batch, await Disbursements.Service.ReleaseBatchAsync(batch));
    }

    /// <summary>
    /// Batches and releases one payment of an originator's account.
    /// </summary>
    public async Task<(Disbursement Payment, DisbursementBatch Batch, IReadOnlyList<string> Errors)> PayAsync(BankAccount origin, string sourceId, decimal amount = 100m)
    {
        var payment = await DisburseAsync(origin, await PayeeAsync("payee-" + sourceId), sourceId, amount);
        var (batch, errors) = await ReleaseAsync(payment);

        return (payment, batch, errors);
    }

    public static void Fill(EftOriginatorProfile profile, string bankAccountId, Action<Cpa005OriginatorSettings> change = null)
    {
        var settings = new Cpa005OriginatorSettings
        {
            OriginatorId = "CONTOSO001",
            DestinationDataCentre = "00610",
            ShortName = "CONTOSO",
            LongName = "Contoso Ltd",
        };

        change?.Invoke(settings);
        profile.Name = "Payroll";
        profile.IsEnabled = true;
        profile.BankAccountId = bankAccountId;
        profile.Format = EftOriginationConstants.Formats.Cpa005;
        profile.Put(settings);
    }

    public static Cpa005OriginatorSettings SettingsOf(EftOriginatorProfile profile)
        => profile.TryGet<Cpa005OriginatorSettings>(out var settings) ? settings : null;

    private EftFileService Files(DisbursementsTestContext context)
    {
        Numbers = new BusyNumberSequence(context.Numbers);

        return FileService = new EftFileService(
            [new Cpa005FileFormat(new Cpa005FileWriter(RecipeRoundTrip.Localizer<Cpa005FileWriter>()), RecipeRoundTrip.Localizer<Cpa005FileFormat>()), .. _otherFormats],
            Profiles,
            context.Banking.Manager,
            context.Banking.Service,
            Numbers,
            context.Checks.LocalClock,
            RecipeRoundTrip.Localizer<EftFileService>());
    }
}
