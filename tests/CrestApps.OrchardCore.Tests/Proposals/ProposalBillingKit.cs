using System.Globalization;
using System.Security.Claims;
using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Invoicing.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Proposals;
using CrestApps.OrchardCore.Proposals.Indexes;
using CrestApps.OrchardCore.Proposals.Migrations;
using CrestApps.OrchardCore.Proposals.Models;
using CrestApps.OrchardCore.Proposals.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Tests.Agreements.Billing;
using CrestApps.OrchardCore.Waivers.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Entities;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Proposals;

/// <summary>
/// Signs a proposal and bills its agreement for real: the offer is frozen by the service that freezes it, the agreement is
/// made from what was frozen, and the clock is moved through every period of its term with everything that bills running.
/// What the client signed and what was invoiced are then two lists that must be the same.
/// </summary>
internal sealed class ProposalBillingKit : IAsyncDisposable
{
    /// <summary>A product whose category has a lower rate than services have.</summary>
    public const string ReducedProduct = "product-reduced";

    public static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("en-US");

    private static readonly ClaimsPrincipal _staff = new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "staff-1")], "Test"));

    public AgreementBillingKit Billing { get; private set; }

    public static async Task<ProposalBillingKit> CreateAsync(bool isTaxed = false, bool pricesIncludeTax = false, Action<IServiceCollection> configure = null)
    {
        var kit = new ProposalBillingKit
        {
            Billing = await AgreementBillingKit.CreateAsync(configure: services =>
            {
                var parties = new Mock<IPartyDirectory>();
                parties.Setup(value => value.GetNameAsync(It.IsAny<PartyRef>(), It.IsAny<CancellationToken>())).ReturnsAsync("Fabrikam");
                services.AddSingleton(parties.Object);

                var authorization = new Mock<IAuthorizationService>();
                authorization.Setup(value => value.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>())).ReturnsAsync(AuthorizationResult.Success());
                services.AddSingleton(authorization.Object);
                services.AddSingleton(Mock.Of<ICatalog<WaiverDocument>>());

                if (isTaxed)
                {
                    services.AddSingleton<ITaxService>(new RatesByCategory());
                    services.AddSingleton(Mock.Of<IPartyTaxProfileService>());
                    services.AddScoped<IDocumentTaxProvider, TaxationDocumentTaxProvider>();
                    services.AddSingleton(Products());
                }

                services.AddScoped<ProposalScopes>();
                services.AddScoped<ProposalSenderAccess>();
                services.AddScoped<ProposalSummary>();
                services.AddScoped<AgreementPersonalDataEraser>();
                services.AddScoped<ProposalTermsRenderer>();
                services.AddScoped<ProposalDocumentWriter>();
                services.AddScoped<ProposalSigners>();
                services.AddScoped<ProposalFirstInvoice>();
                services.AddScoped<ProposalOfferBuilder>();
                services.AddScoped<ProposalRenewalService>();
                configure?.Invoke(services);
            }),
        };

        await kit.Billing.RunAsync(async services =>
        {
            var store = services.GetRequiredService<IStore>();
            store.RegisterIndexes([new ProposalIndexProvider()], InvoicingConstants.CollectionName);

            await using var connection = store.Configuration.ConnectionFactory.CreateConnection();
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            await using var transaction = await connection.BeginTransactionAsync(TestContext.Current.CancellationToken);
            await new ProposalMigrations { SchemaBuilder = new SchemaBuilder(store.Configuration, transaction) }.CreateAsync();
            await transaction.CommitAsync(TestContext.Current.CancellationToken);

            var settings = await services.GetRequiredService<ISiteService>().GetSettingsAsync<InvoicingSettings>();
            settings.PricesIncludeTax = pricesIncludeTax;
            (await services.GetRequiredService<ISiteService>().GetSiteSettingsAsync()).Put(settings);

            return true;
        });

        return kit;
    }

    public static DocumentLine Line(string name = "Support", decimal price = 750m, decimal quantity = 1m, EstimateRecurringFrequency frequency = EstimateRecurringFrequency.Month, int? months = null, Action<DocumentLine> configure = null)
    {
        var line = new DocumentLine
        {
            Id = name,
            Kind = DocumentLineKind.Recurring,
            Name = name,
            Quantity = quantity,
            UnitPrice = price,
            EstimateOptions = new EstimateLineOptions { Recurrence = new EstimateRecurrence { Frequency = frequency, TermMonths = months } },
        };
        configure?.Invoke(line);

        return line;
    }

    /// <summary>Moves the clock to nine in the morning of a day.</summary>
    /// <param name="day">The day.</param>
    public void GoTo(DateOnly day)
        => Billing.Now = day.ToDateTime(new TimeOnly(9, 0), DateTimeKind.Utc);

    /// <summary>Drafts a proposal and freezes it as sending does.</summary>
    /// <param name="terms">Its terms.</param>
    /// <param name="lines">Its lines.</param>
    /// <returns>What stopped it, and the proposal.</returns>
    public async Task<(IReadOnlyList<string> Errors, Estimate Estimate)> TrySendAsync(ProposalTerms terms, params DocumentLine[] lines)
    {
        var id = await Billing.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IEstimateManager>();
            var estimate = await manager.NewAsync();
            estimate.Currency = "USD";
            estimate.PricesIncludeTax = (await services.GetRequiredService<ISiteService>().GetSettingsAsync<InvoicingSettings>()).PricesIncludeTax;
            estimate.BillTo.Party = new PartyRef(PartyKinds.Account, AgreementBillingKit.AccountId);
            estimate.BillTo.Contact = new() { Name = "Fabrikam", Email = "ap@fabrikam.example" };
            estimate.Lines = [.. lines];
            estimate.Put(terms);
            await manager.CreateAsync(estimate);

            return estimate.ItemId;
        });

        return await FreezeAsync(id);
    }

    /// <summary>Freezes a draft as sending does.</summary>
    /// <param name="estimateId">The draft.</param>
    /// <param name="change">What staff change on it first.</param>
    /// <returns>What stopped it, and the proposal.</returns>
    public Task<(IReadOnlyList<string> Errors, Estimate Estimate)> FreezeAsync(string estimateId, Action<Estimate> change = null)
        => Billing.RunAsync(async services =>
        {
            var before = CultureInfo.CurrentCulture;
            CultureInfo.CurrentCulture = Culture;
            services.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext { User = _staff };

            try
            {
                var manager = services.GetRequiredService<IEstimateManager>();
                var estimate = await manager.FindByIdAsync(estimateId);
                change?.Invoke(estimate);
                estimate.Number = "EST-1001";
                estimate.IssueDate = Billing.Today;
                await EstimateCalculation.ApplyAsync(
                    services.GetRequiredService<IDocumentCalculator>(),
                    [],
                    estimate,
                    await services.GetRequiredService<ISiteService>().GetSettingsAsync<InvoicingSettings>(),
                    Billing.Today);

                var errors = await services.GetRequiredService<ProposalOfferBuilder>().FreezeAsync(estimate, estimate.GetProposalTerms());

                if (errors.Count == 0)
                {
                    estimate.Status = EstimateStatus.Sent;
                    await manager.UpdateAsync(estimate);
                }

                return (errors, estimate);
            }
            finally
            {
                CultureInfo.CurrentCulture = before;
                services.GetRequiredService<IHttpContextAccessor>().HttpContext = null;
            }
        });

    public async Task<Estimate> SendAsync(ProposalTerms terms, params DocumentLine[] lines)
    {
        var (errors, estimate) = await TrySendAsync(terms, lines);
        Assert.True(errors.Count == 0, string.Join(" ", errors));

        return estimate;
    }

    /// <summary>Drafts the proposal that renews an agreement, and freezes it.</summary>
    /// <param name="agreementId">The agreement.</param>
    /// <param name="change">What staff change on the draft.</param>
    /// <returns>The proposal.</returns>
    public async Task<Estimate> SendRenewalAsync(string agreementId, Action<Estimate> change = null)
    {
        var draft = await Billing.RunAsync(services => services.GetRequiredService<ProposalRenewalService>().CreateAsync(agreementId));
        Assert.True(draft.Succeeded, string.Join(" ", draft.Errors));

        var (errors, estimate) = await FreezeAsync(draft.Estimate.ItemId, item =>
        {
            var terms = item.GetProposalTerms();
            (terms.SignerName, terms.SignerEmail) = ("Pat Doe", "pat@example.com");
            item.Put(terms);
            change?.Invoke(item);
        });
        Assert.True(errors.Count == 0, string.Join(" ", errors));

        return estimate;
    }

    /// <summary>Makes the agreement of a proposal that was signed today, and starts its billing.</summary>
    /// <param name="estimate">The proposal.</param>
    /// <returns>The agreement's ID.</returns>
    public async Task<string> SignAsync(Estimate estimate)
    {
        var offer = estimate.GetProposalOffer();
        Assert.True(ProposalFingerprint.Matches(estimate, offer));

        await Billing.RunAsync(async services =>
        {
            var agreement = ProposalAgreements.Read(offer, await ProposalDays.OfAsync(services.GetRequiredService<ISiteService>(), services.GetRequiredService<IClock>(), Billing.Now), Billing.Now);

            if (offer.RenewsAgreementId is null)
            {
                await services.GetRequiredService<IAgreementManager>().CreateAsync(agreement);

                return true;
            }

            var renewed = await services.GetRequiredService<IAgreementRenewalService>().RenewWithAsync(offer.RenewsAgreementId, agreement);
            Assert.True(renewed.Succeeded, string.Join(" ", renewed.Errors));

            return true;
        });

        if ((await Billing.FindAgreementAsync(offer.AgreementId)).Status is AgreementStatus.Draft or AgreementStatus.PendingSignature)
        {
            await Billing.ApplyAsync(offer.AgreementId, AgreementAction.Activate);
        }

        var billing = await Billing.RunAsync(services => services.GetRequiredService<IAgreementBillingService>().StartAsync(offer.AgreementId));
        Assert.True(billing.Succeeded, string.Join(" ", billing.Errors));

        return offer.AgreementId;
    }

    /// <summary>Moves the clock through every day something is billed on, with everything that bills running each time.</summary>
    /// <param name="until">The last day.</param>
    /// <param name="onDay">What else happens on a day.</param>
    public async Task BillUntilAsync(DateOnly until, Func<DateOnly, Task> onDay = null)
    {
        for (var day = Billing.Today; day <= until; day = day.AddDays(1))
        {
            // The first and the last day of a month are when periods start and end; the rest of the days nothing is due
            // that the next of these doesn't bill.
            if (day != Billing.Today && day != until && day.Day != 1 && day.AddDays(1).Day != 1)
            {
                continue;
            }

            GoTo(day);

            if (onDay is not null)
            {
                await onDay(day);
            }

            await Billing.RunLifecycleAsync();
            await Billing.TellAsync();
            await Billing.RunAsync(services => services.GetRequiredService<IRecurringPlanService>().RunDueAsync(day));
            await Billing.SyncDueAsync();
        }
    }

    /// <summary>Lists what was invoiced for each line of an agreement, in the order of the days it is for.</summary>
    /// <param name="agreementIds">The agreements.</param>
    /// <returns>The lines, by the ID of the agreement's line.</returns>
    public async Task<ILookup<string, DocumentLine>> BilledAsync(params string[] agreementIds)
        => (await Billing.InvoicesAsync())
            .Where(invoice => invoice.Status != InvoiceStatus.Void)
            .SelectMany(invoice => invoice.Lines)
            .Where(line => agreementIds.Any(id => line.SourceId?.StartsWith(id + "|line:", StringComparison.Ordinal) == true))
            .OrderBy(line => line.ServiceStart)
            .ToLookup(line => line.SourceId.Split('|')[1]["line:".Length..]);

    /// <summary>Checks that what was invoiced is what the client signed: per line how often, the first, the last, without
    /// tax, the tax and together.</summary>
    /// <param name="estimate">The signed proposal.</param>
    /// <returns>What was signed and billed, for a look at it.</returns>
    public async Task<string> AssertBilledAsSignedAsync(Estimate estimate)
    {
        var offer = estimate.GetProposalOffer();
        var billed = await BilledAsync(offer.AgreementId);
        var table = new List<string>();

        foreach (var signed in offer.Charges)
        {
            var lines = billed[signed.LineId].ToList();
            table.Add($"{lines[0].Name}: signed {signed.Count}x {signed.First}..{signed.Last} = {signed.Net}+{signed.Tax}={signed.Total}; billed {lines.Count}x {lines[0].Total}..{lines[^1].Total} = {lines.Sum(line => line.Net)}+{lines.Sum(line => line.TaxAmount)}={lines.Sum(line => line.Total)}");

            Assert.Equal(
                (signed.Count, signed.First, signed.Last, signed.Net, signed.Tax, signed.Total),
                (lines.Count, lines[0].Total, lines[^1].Total, lines.Sum(line => line.Net), lines.Sum(line => line.TaxAmount), lines.Sum(line => line.Total)));

            // And the client reads them.
            Assert.Contains(offer.Summary, text => text.Contains(ProposalSummary.Money(signed.First, estimate.Currency), StringComparison.Ordinal));
            Assert.Contains(offer.Summary, text => text.Contains(ProposalSummary.Money(signed.Last, estimate.Currency), StringComparison.Ordinal));
        }

        Assert.Equal(offer.Charges.Count, billed.Count);

        var text = string.Join(Environment.NewLine, table);
        TestContext.Current.SendDiagnosticMessage(text);

        return text;
    }

    public ValueTask DisposeAsync()
        => Billing.DisposeAsync();

    private static IContentManager Products()
    {
        var product = new ContentItem { ContentItemId = ReducedProduct, ContentType = "Product", DisplayText = "Reduced" };
        product.Weld(new TaxationPart { Taxable = true, TaxCategoryCode = "REDUCED" });

        var content = new Mock<IContentManager>();
        content.Setup(value => value.GetAsync(ReducedProduct, It.IsAny<VersionOptions>())).ReturnsAsync(product);

        return content.Object;
    }

    /// <summary>
    /// A tax that depends on everything the recurring lines of an estimate and an agreement once differed in: the category
    /// of the line or its product, and whether it is a service.
    /// </summary>
    private sealed class RatesByCategory : ITaxService
    {
        public Task<TaxCalculationResult> CalculateAsync(TaxCalculationContext context, CancellationToken cancellationToken = default)
            => Task.FromResult(new TaxCalculationResult
            {
                Currency = context.Currency,
                Lines = [.. context.Items.Select(item => new TaxLine
                {
                    ItemId = item.Id,
                    TaxCode = "VAT",
                    TaxName = "VAT",
                    Rate = item.TaxCategoryCode == "REDUCED" ? 0.05m : item.Kind == TaxableItemKind.Service ? 0.0825m : 0.2m,
                })],
            });
    }
}
