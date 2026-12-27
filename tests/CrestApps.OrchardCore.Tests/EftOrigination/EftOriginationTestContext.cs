using CrestApps.Core.Services;
using CrestApps.OrchardCore.Banking.DirectDeposit;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.EftOrigination.Core.Handlers;
using CrestApps.OrchardCore.Banking.EftOrigination.Models;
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
/// The disbursement services with the Canadian bank file provider, over in-memory stores.
/// </summary>
internal sealed class EftOriginationTestContext
{
    public EftOriginationTestContext()
    {
        var clock = new Mock<IClock>();

        clock.SetupGet(entry => entry.UtcNow).Returns(() => Banking.Now);

        Disbursements = new DisbursementsTestContext(context =>
        [
            new Cpa005DisbursementProvider(
                context.Banking.Manager,
                context.Banking.Service,
                Profiles,
                new EftFileWriter(RecipeRoundTrip.Localizer<EftFileWriter>()),
                context.Numbers,
                context.Checks.LocalClock,
                RecipeRoundTrip.Localizer<Cpa005DisbursementProvider>()),
        ]);
        ProfileManager = new NamedCatalogManager<EftOriginatorProfile>(
            Profiles,
            [new EftOriginatorProfileHandler(Banking.Store, Profiles, clock.Object, RecipeRoundTrip.Localizer<EftOriginatorProfileHandler>())],
            NullLogger<NamedCatalogManager<EftOriginatorProfile>>.Instance);
    }

    public DisbursementsTestContext Disbursements { get; }

    public BankingTestContext Banking => Disbursements.Banking;

    public InMemoryNamedCatalog<EftOriginatorProfile> Profiles { get; } = new();

    public NamedCatalogManager<EftOriginatorProfile> ProfileManager { get; }

    /// <summary>
    /// Adds the business's Canadian account and the originator that sends from it.
    /// </summary>
    public async Task<BankAccount> OriginAsync(Action<EftOriginatorProfile> change = null)
    {
        var account = await Banking.CreateCanadianAsync("7654321", name: "Payroll funding");
        var profile = await ProfileManager.NewAsync();

        Fill(profile, account.ItemId);
        change?.Invoke(profile);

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

    public async Task<Disbursement> DisburseAsync(BankAccount origin, BankAccount payee, string sourceKind, string sourceId, decimal amount = 1250.50m)
    {
        var result = await Disbursements.Service.CreateAsync(new DisbursementRequest
        {
            Payee = payee.Owner,
            PayeeName = "Pat Doe",
            Amount = amount,
            Currency = "CAD",
            Method = DisbursementsConstants.Methods.Ach,
            SourceBankAccountId = origin.ItemId,
            DestinationBankAccountId = payee.ItemId,
            SourceKind = sourceKind,
            SourceId = sourceId,
        });

        Assert.True(result.Succeeded, string.Join(" ", result.Errors));

        return result.Disbursement;
    }

    public async Task<(DisbursementBatch Batch, IReadOnlyList<string> Errors)> ReleaseAsync(params Disbursement[] disbursements)
    {
        var (batch, problems) = await Disbursements.Service.CreateBatchAsync(
            DisbursementsConstants.Providers.Cpa005,
            disbursements.Select(disbursement => disbursement.ItemId),
            new DateOnly(2026, 11, 16));

        Assert.Empty(problems);

        return (batch, await Disbursements.Service.ReleaseBatchAsync(batch));
    }

    public static void Fill(EftOriginatorProfile profile, string bankAccountId)
    {
        profile.Name = "Payroll";
        profile.IsEnabled = true;
        profile.BankAccountId = bankAccountId;
        profile.OriginatorId = "CONTOSO001";
        profile.DestinationDataCentre = "00610";
        profile.ShortName = "CONTOSO";
        profile.LongName = "Contoso Ltd";
    }
}
