using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Psa.IntegrationTests;

/// <summary>
/// Billing review posting on a real tenant: postings run at the same time put each
/// approved item on one draft invoice line, once, and an item reversed before issue is posted again once.
/// </summary>
[Collection(PsaCollection.Name)]
public sealed class BillingReviewPostingTests
{
    private const int ItemCount = 24;

    private static readonly PartyRef[] _accounts = [new(PartyKinds.Account, "acc-post-a"), new(PartyKinds.Account, "acc-post-b")];

    private readonly PsaTestHost _host;

    public BillingReviewPostingTests(PsaTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task Post_Twice_Once()
    {
        // Arrange: 24 approved items of two accounts.
        var tenant = await _host.CreateTenantAsync(InvoicingConstants.Features.Billing);
        var ids = await ApprovedItemsAsync(tenant);

        // Act: four postings at once, then one more.
        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => PostAsync(tenant)));
        var last = await PostAsync(tenant);
        var lines = await LinesAsync(tenant);

        // Assert: every item on exactly one line, posted by exactly one posting.
        var posted = results.SelectMany(result => result.PostedItemIds).ToList();
        Assert.All(results, result => Assert.True(result.Succeeded, string.Join(" ", result.Errors)));
        Assert.Equal(ids.Order(StringComparer.Ordinal), posted.Order(StringComparer.Ordinal));
        Assert.Empty(last.PostedItemIds);
        Assert.Equal(ids.Order(StringComparer.Ordinal), lines.Select(line => line.SourceId).Order(StringComparer.Ordinal));
        Assert.Equal(2, lines.Select(line => line.InvoiceId).Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public async Task ReverseThenRepost_StillOnce()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(InvoicingConstants.Features.Billing);
        var ids = await ApprovedItemsAsync(tenant);
        await PostAsync(tenant);

        // Act: one item reversed, then two postings at once.
        var reversed = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IBillingReviewService>().ReverseAsync([ids[0]], "Wrong day", null, TestContext.Current.CancellationToken));
        var results = await Task.WhenAll(PostAsync(tenant), PostAsync(tenant));
        var lines = await LinesAsync(tenant);

        // Assert
        Assert.True(reversed.Succeeded, string.Join(" ", reversed.Errors));
        Assert.Equal([ids[0]], results.SelectMany(result => result.PostedItemIds));
        Assert.Equal(ids.Order(StringComparer.Ordinal), lines.Select(line => line.SourceId).Order(StringComparer.Ordinal));
    }

    private async Task<List<string>> ApprovedItemsAsync(TestTenant tenant)
    {
        var ids = await _host.InTenantAsync(tenant, async services =>
        {
            var manager = services.GetRequiredService<IBillableItemManager>();
            var made = new List<string>();

            for (var index = 0; index < ItemCount; index++)
            {
                var item = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

                item.Party = _accounts[index % 2];
                item.PartyName = item.Party.Id;
                item.Kind = DocumentLineKind.Time;
                item.Date = new DateOnly(2026, 11, 2).AddDays(index % 10);
                item.Description = $"Work {index}";
                item.Quantity = 1.5m;
                item.UnitCost = 100m + index;
                item.Currency = "USD";
                await manager.CreateAsync(item, TestContext.Current.CancellationToken);
                made.Add(item.ItemId);
            }

            return made;
        });

        var approved = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IBillingReviewService>().ApproveAsync(ids, new BillingReviewer("reviewer", "Reviewer"), TestContext.Current.CancellationToken));

        Assert.True(approved.Succeeded, string.Join(" ", approved.Errors));

        return ids;
    }

    private Task<BillingPostResult> PostAsync(TestTenant tenant)
        => _host.InTenantAsync(tenant, services => services.GetRequiredService<IBillingReviewService>().PostAsync(new BillingPostRequest { CutOffDate = new DateOnly(2026, 11, 30) }, TestContext.Current.CancellationToken));

    // Every billable line of every invoice billing review made, with its invoice.
    private Task<List<(string InvoiceId, string SourceId)>> LinesAsync(TestTenant tenant)
        => _host.InTenantAsync(tenant, async services =>
        {
            var invoices = await services.GetRequiredService<IInvoiceManager>().GetAllAsync(TestContext.Current.CancellationToken);

            return invoices
                .Where(invoice => invoice.SourceType == InvoicingConstants.BillingReview.InvoiceSourceType)
                .SelectMany(invoice => invoice.Lines.Select(line => (invoice.ItemId, line.SourceId)))
                .ToList();
        });
}
