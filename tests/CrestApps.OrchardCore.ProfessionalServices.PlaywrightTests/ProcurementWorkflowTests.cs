using CrestApps.Core;
using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests;

/// <summary>
/// The procurement workflow in the browser: the requisition an accepted quote's hardware section became is
/// listed under Commerce › Requisitions; purchasing picks the supplier and creates the purchase order, marks it ordered,
/// receives the routers with their serial numbers and delivers them, and the customer gets the routers as assets.
/// </summary>
public sealed class ProcurementWorkflowTests
{
    private readonly ProfessionalServicesSiteFixture _site;

    public ProcurementWorkflowTests(ProfessionalServicesSiteFixture site)
    {
        _site = site;
    }

    [Fact]
    public async Task QuoteHardware_RequisitionPurchaseOrderReceiptAssets()
    {
        _site.SkipWhenUnavailable();

        if (_site.Host is null)
        {
            Assert.Skip("The quote is seeded through the hosted site; a running site named by PROFESSIONAL_SERVICES_SITE_URL can't be seeded.");
        }

        // Arrange: a serialized router whose delivered units become assets, and an accepted quote whose hardware section
        // was turned into a requisition.
        var suffix = Guid.NewGuid().ToString("n")[..6];
        var accountId = "acc-ui-" + suffix;
        var sku = "RTR-" + suffix;
        var serials = new[] { $"SN-{suffix}-1", $"SN-{suffix}-2" };
        var requisitionId = await SeedAsync(accountId, sku);

        await using var staff = await _site.Browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = _site.SiteUrl.ToString() });
        var page = await staff.NewPageAsync();
        await SignInAsync(page);

        // Act: the list, then the requisition: pick the supplier and create the purchase order.
        var list = await page.GotoAsync("Admin/requisitions");
        Assert.True(list?.Ok, $"Commerce › Requisitions answered {list?.Status}.");
        var listText = await page.Locator("body").InnerTextAsync();

        var editor = await page.GotoAsync($"Admin/requisitions/{requisitionId}");
        Assert.True(editor?.Ok, $"The requisition page answered {editor?.Status}.");
        await page.Locator("input[name='Lines[0].Supplier']").FillAsync("Northwind Traders");
        await page.Locator("button:has-text('Create purchase orders')").ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // The purchase order: mark it ordered, then receive the routers with their serial numbers.
        await page.Locator("a[href*='/purchase-orders/']").First.ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await page.Locator("button:has-text('Mark as ordered')").ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await page.Locator("input[name='Lines[0].Receive']").FillAsync("2");
        await page.Locator("textarea[name='Lines[0].SerialNumbers']").FillAsync(string.Join('\n', serials));
        await page.Locator("button:has-text('Receive what arrived')").ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var orderText = await page.Locator("body").InnerTextAsync();

        // Back on the requisition: deliver the routers to the customer.
        await page.GotoAsync($"Admin/requisitions/{requisitionId}");
        await page.Locator("textarea[name='Lines[0].SerialNumbers']").FillAsync(string.Join('\n', serials));
        await page.Locator("button:has-text(\"Deliver What's Ready\")").ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var requisitionText = await page.Locator("body").InnerTextAsync();

        await page.GotoAsync($"Admin/serial-numbers?Options.Search={serials[0]}");
        var serialsText = await page.Locator("body").InnerTextAsync();

        var assets = await _site.Host.InTenantAsync(_site.Tenant, services => services.GetRequiredService<AssetStore>().ListByOwnerAsync(AssetOwnerKind.Account, accountId, 10, TestContext.Current.CancellationToken));

        // Assert
        Assert.Contains("Hardware", listText, StringComparison.Ordinal);
        Assert.Contains("Received", orderText, StringComparison.Ordinal);
        Assert.Contains("Delivered", requisitionText, StringComparison.Ordinal);
        Assert.Contains(serials[0], serialsText, StringComparison.Ordinal);
        Assert.Equal(serials, assets.Select(asset => asset.SerialNumber).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task SerializedPart_UsedOnAWorkOrder_LeavesWithItsSerialNumber_AndBecomesTheCustomersAsset()
    {
        _site.SkipWhenUnavailable();

        if (_site.Host is null)
        {
            Assert.Skip("The stock and the work order are seeded through the hosted site.");
        }

        // Arrange: two serialized routers received at the default location, and an open work order of an account with
        // a router line.
        var suffix = Guid.NewGuid().ToString("n")[..6];
        var serials = new[] { $"SN-{suffix}-1", $"SN-{suffix}-2" };
        var (stockItemId, workOrderId, accountId) = await SeedWorkOrderAsync(suffix, serials);

        await using var staff = await _site.Browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = _site.SiteUrl.ToString() });
        var page = await staff.NewPageAsync();
        await SignInAsync(page);

        // Act: the picker's search, then record one router used without choosing: the unit received first goes.
        var search = await page.APIRequest.GetAsync($"Admin/api/crestapps/inventory/serial-numbers/search?stockItemId={stockItemId}&query=SN-{suffix}");
        var searchText = await search.TextAsync();

        var details = await page.GotoAsync($"Admin/work-orders/view/{workOrderId}");
        Assert.True(details?.Ok, $"The work order page answered {details?.Status}.");
        var picker = await page.Locator("select[id^='work-order-serials-']").CountAsync();
        var form = page.Locator("form[action*='/use']").First;
        await form.Locator("input[name='quantity']").FillAsync("1");
        await form.Locator("select[name='locationId']").SelectOptionAsync(InventoryConstants.DefaultLocationId);
        await form.Locator("button[type='submit']").ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var pageText = await page.Locator("body").InnerTextAsync();

        var assets = await _site.Host.InTenantAsync(_site.Tenant, services => services.GetRequiredService<AssetStore>().ListByOwnerAsync(AssetOwnerKind.Account, accountId, 10, TestContext.Current.CancellationToken));

        // Assert
        Assert.True(search.Ok, $"The serial number search answered {search.Status}.");
        Assert.Contains(serials[0], searchText, StringComparison.Ordinal);
        Assert.Contains(serials[1], searchText, StringComparison.Ordinal);
        Assert.True(picker > 0, "The work order page has no serial number picker for the router line.");
        Assert.Contains(serials[0], pageText, StringComparison.Ordinal);
        Assert.Equal([serials[0]], assets.Select(asset => asset.SerialNumber));
    }

    [Fact]
    public async Task SupplierPriceList_PricesThePurchaseOrder()
    {
        _site.SkipWhenUnavailable();

        if (_site.Host is null)
        {
            Assert.Skip("The supplier and its price list are seeded through the hosted site.");
        }

        // Arrange: a supplier account with a price list for a switch (95 each, 90 from five), and a submitted
        // requisition for six switches that names no supplier.
        var suffix = Guid.NewGuid().ToString("n")[..6];
        var sku = "SW-" + suffix;
        var (supplierId, requisitionId) = await _site.Host.InTenantAsync(_site.Tenant, async services =>
        {
            var item = new StockItem { ItemId = UniqueId.GenerateId(), ContentItemId = "product-" + sku, Title = "Switch " + sku, Sku = sku };
            await services.GetRequiredService<IStockItemStore>().CreateAsync(item, TestContext.Current.CancellationToken);

            var contentManager = services.GetRequiredService<global::OrchardCore.ContentManagement.IContentManager>();
            var account = await contentManager.NewAsync(CrestApps.OrchardCore.Accounts.AccountsConstants.ContentTypes.Account);
            account.DisplayText = "Supplier " + suffix;
            global::OrchardCore.ContentManagement.ContentExtensions.Alter<SupplierPart>(account, nameof(SupplierPart), part =>
            {
                part.IsSupplier = true;
                part.Currency = "USD";
            });
            await contentManager.CreateAsync(account, global::OrchardCore.ContentManagement.VersionOptions.Published);

            var lists = services.GetRequiredService<SupplierPriceListManager>();
            var list = await lists.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            list.SupplierAccountId = account.ContentItemId;
            list.Currency = "USD";
            list.Prices =
            [
                new SupplierPrice { ProductId = item.ContentItemId, MinQuantity = 1, UnitCost = 95m },
                new SupplierPrice { ProductId = item.ContentItemId, MinQuantity = 5, UnitCost = 90m },
            ];
            Assert.True((await lists.ValidateAsync(list, TestContext.Current.CancellationToken)).Succeeded);
            await lists.CreateAsync(list, TestContext.Current.CancellationToken);

            var requisitions = services.GetRequiredService<PurchaseRequisitionManager>();
            var requisition = await requisitions.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            requisition.Title = "Switches " + suffix;
            requisition.Status = PurchaseRequisitionStatus.Submitted;
            requisition.Currency = "USD";
            requisition.Lines = [new PurchaseRequisitionLine { StockItemId = item.ItemId, Quantity = 6, UnitCost = 100m }];
            await requisitions.CreateAsync(requisition, TestContext.Current.CancellationToken);

            return (account.ContentItemId, requisition.ItemId);
        });

        // The supplier is removed afterwards: other tests in the site type a supplier's name, which the requisition
        // page only offers while no supplier account exists.
        try
        {
            await using var staff = await _site.Browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = _site.SiteUrl.ToString() });
            var page = await staff.NewPageAsync();
            await SignInAsync(page);

            // Act: the supplier's editor shows its price list; the requisition becomes a purchase order.
            var editor = await page.GotoAsync($"Admin/Contents/ContentItems/{supplierId}/Edit");
            Assert.True(editor?.Ok, $"The supplier's editor answered {editor?.Status}.");
            var listedCosts = new[]
            {
                await page.Locator("input[name='SupplierPart.Prices[0].UnitCost']").InputValueAsync(),
                await page.Locator("input[name='SupplierPart.Prices[1].UnitCost']").InputValueAsync(),
            };

            await page.GotoAsync($"Admin/requisitions/{requisitionId}");
            await page.Locator("button:has-text('Create purchase orders')").ClickAsync();
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            await page.Locator("a[href*='/purchase-orders/']").First.ClickAsync();
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            var cost = await page.Locator("input[name='Lines[0].UnitCost']").InputValueAsync();
            var supplierOfLine = await _site.Host.InTenantAsync(_site.Tenant, async services =>
                (await services.GetRequiredService<PurchaseRequisitionManager>().FindByIdAsync(requisitionId, TestContext.Current.CancellationToken)).Lines[0].SupplierAccountId);

            // Assert: the supplier was picked for the line, at the price from five units.
            Assert.Equal(["95", "90"], listedCosts);
            Assert.Equal(supplierId, supplierOfLine);
            Assert.Equal("90", cost);
        }
        finally
        {
            await _site.Host.InTenantAsync(_site.Tenant, async services =>
            {
                var contentManager = services.GetRequiredService<global::OrchardCore.ContentManagement.IContentManager>();
                var account = await contentManager.GetAsync(supplierId, global::OrchardCore.ContentManagement.VersionOptions.Latest);

                if (account is not null)
                {
                    await contentManager.RemoveAsync(account);
                }
            });
        }
    }

    [Fact]
    public async Task ProcurementPages_RenderInBothListLayouts()
    {
        _site.SkipWhenUnavailable();

        if (_site.Host is null)
        {
            Assert.Skip("The layouts are switched through the hosted site's settings.");
        }

        // Arrange: a requisition to list.
        var suffix = Guid.NewGuid().ToString("n")[..6];
        var requisitionId = await SeedAsync("acc-ui-" + suffix, "RTR-" + suffix);
        var number = await _site.Host.InTenantAsync(_site.Tenant, async services => (await services.GetRequiredService<PurchaseRequisitionManager>().FindByIdAsync(requisitionId, TestContext.Current.CancellationToken)).Number);

        await using var staff = await _site.Browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = _site.SiteUrl.ToString() });
        var page = await staff.NewPageAsync();
        await SignInAsync(page);

        var failures = new List<string>();

        try
        {
            // Act: every procurement list in the List layout with Buttons, then the Grid layout with a Menu.
            foreach (var (listLayout, actionsLayout) in new[] { ("List", "Buttons"), ("Grid", "Menu") })
            {
                await SetLayoutAsync(listLayout, actionsLayout);

                foreach (var path in new[] { "Admin/requisitions?Options.Show=all", "Admin/purchase-orders?Options.Show=all", "Admin/serial-numbers", $"Admin/requisitions/{requisitionId}" })
                {
                    var response = await page.GotoAsync(path);
                    var text = await page.Locator("body").InnerTextAsync();

                    if (response?.Ok != true || (path.StartsWith("Admin/requisitions?", StringComparison.Ordinal) && !text.Contains(number, StringComparison.Ordinal)))
                    {
                        failures.Add($"{listLayout}/{actionsLayout} {path}: {response?.Status}");
                    }
                }
            }
        }
        finally
        {
            await SetLayoutAsync("List", "Buttons");
        }

        // Assert
        Assert.Empty(failures);
    }

    private Task SetLayoutAsync(string listLayout, string actionsLayout)
        => _site.Host.InTenantAsync(_site.Tenant, async services =>
        {
            var siteService = services.GetRequiredService<global::OrchardCore.Settings.ISiteService>();
            var site = await siteService.LoadSiteSettingsAsync();
            if (site.Properties["AdminSettings"] is not System.Text.Json.Nodes.JsonObject settings)
            {
                settings = new System.Text.Json.Nodes.JsonObject();
                site.Properties["AdminSettings"] = settings;
            }

            settings["ListLayout"] = listLayout;
            settings["ActionsLayout"] = actionsLayout;
            await siteService.UpdateSiteSettingsAsync(site);
        });

    // A serialized router with an asset type, its serial numbers received at the default location, and an open work
    // order of a new account with a line for one router.
    private Task<(string StockItemId, string WorkOrderId, string AccountId)> SeedWorkOrderAsync(string suffix, string[] serials)
        => _site.Host.InTenantAsync(_site.Tenant, async services =>
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var types = services.GetRequiredService<AssetTypeManager>();
            var type = await types.NewAsync(cancellationToken: cancellationToken);

            type.Name = "Router " + suffix;
            type.Category = AssetCategory.CustomerUnit;
            await types.CreateAsync(type, cancellationToken);

            var item = new StockItem
            {
                ItemId = UniqueId.GenerateId(),
                ContentItemId = "product-wo-" + suffix,
                Title = "Router " + suffix,
                Sku = "RTR-WO-" + suffix,
                Tracking = StockTracking.Serial,
                AssetTypeId = type.ItemId,
            };

            await services.GetRequiredService<IStockItemStore>().CreateAsync(item, cancellationToken);

            var order = new PurchaseOrder
            {
                ItemId = UniqueId.GenerateId(),
                Number = "PO-" + suffix,
                Supplier = "Northwind Traders",
                Currency = "USD",
                Status = PurchaseOrderStatus.Ordered,
                Lines = [new PurchaseOrderLine { LineId = UniqueId.GenerateId(), StockItemId = item.ItemId, Title = item.Title, Ordered = serials.Length, UnitCost = 180m }],
            };

            await services.GetRequiredService<IPurchaseOrderStore>().CreateAsync(order, cancellationToken);

            var received = await services.GetRequiredService<PurchaseOrderReceiver>().ReceiveAsync(
                order,
                [new PurchaseOrderReceiptLine { LineId = order.Lines[0].LineId, Quantity = serials.Length, SerialNumbers = serials }],
                new StockActor(null, "Receiving"),
                cancellationToken);

            Assert.False(received.Refused, string.Join(" ", received.Errors));

            var contentManager = services.GetRequiredService<global::OrchardCore.ContentManagement.IContentManager>();
            var account = await contentManager.NewAsync("Account");

            account.DisplayText = "Branch " + suffix;
            account.Alter<global::OrchardCore.Title.Models.TitlePart>("TitlePart", part => part.Title = account.DisplayText);
            await contentManager.CreateAsync(account, global::OrchardCore.ContentManagement.VersionOptions.Published);

            var workOrderTypes = services.GetRequiredService<CrestApps.Core.Services.ICatalogManager<CrestApps.OrchardCore.WorkOrders.Models.WorkOrderType>>();
            var workOrderType = await workOrderTypes.NewAsync(cancellationToken: cancellationToken);

            workOrderType.Name = "Install " + suffix;
            workOrderType.BillingMode = CrestApps.OrchardCore.WorkOrders.Models.WorkOrderBillingMode.NotBillable;
            await workOrderTypes.CreateAsync(workOrderType, cancellationToken);

            var workOrders = services.GetRequiredService<CrestApps.OrchardCore.WorkOrders.Core.Services.WorkOrderService>();
            var created = await workOrders.CreateAsync(new CrestApps.OrchardCore.WorkOrders.Models.WorkOrder
            {
                TypeId = workOrderType.ItemId,
                AccountId = account.ContentItemId,
                Summary = "Fit the branch router",
                Lines = [new CrestApps.OrchardCore.WorkOrders.Models.WorkOrderLine { Id = "router-line", Kind = CrestApps.OrchardCore.WorkOrders.Models.WorkOrderLineKind.Product, StockItemId = item.ItemId, Description = item.Title, QuantityEstimated = 1m }],
            }, "tester", cancellationToken);

            Assert.True(created.Succeeded, string.Join(" ", created.Errors));

            var started = await workOrders.ChangeStatusAsync(created.WorkOrder.ItemId, CrestApps.OrchardCore.WorkOrders.Models.WorkOrderStatus.InProgress, null, null, "tester", cancellationToken);

            Assert.True(started.Succeeded, string.Join(" ", started.Errors));

            return (item.ItemId, created.WorkOrder.ItemId, account.ContentItemId);
        });

    // A router with an asset type, and an accepted quote for two of them converted into a requisition.
    private async Task<string> SeedAsync(string accountId, string sku)
    {
        var estimateId = await _site.Host.InTenantAsync(_site.Tenant, async services =>
        {
            var types = services.GetRequiredService<AssetTypeManager>();
            var type = await types.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            type.Name = "Router " + sku;
            type.Category = AssetCategory.CustomerUnit;
            await types.CreateAsync(type, TestContext.Current.CancellationToken);

            await services.GetRequiredService<IStockItemStore>().CreateAsync(new StockItem
            {
                ItemId = UniqueId.GenerateId(),
                ContentItemId = "product-" + sku,
                Title = "Router " + sku,
                Sku = sku,
                Tracking = StockTracking.Serial,
                AssetTypeId = type.ItemId,
            }, TestContext.Current.CancellationToken);

            var manager = services.GetRequiredService<IEstimateManager>();
            var quote = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            quote.Currency = "USD";
            quote.BillTo = new DocumentParty { Party = new PartyRef(PartyKinds.Account, accountId), Contact = new() { Name = "Fabrikam Ltd." } };
            quote.Lines =
            [
                new DocumentLine { Id = "hardware", Kind = DocumentLineKind.Section, Name = "Hardware", Quantity = 0m },
                new DocumentLine { Id = "router", Kind = DocumentLineKind.Item, Sku = sku, Name = "Router", Quantity = 2m, UnitPrice = 249m, EstimateOptions = new EstimateLineOptions { UnitCost = 180m } },
            ];

            await manager.CreateAsync(quote, TestContext.Current.CancellationToken);

            return quote.ItemId;
        });

        await _site.Host.InTenantAsync(_site.Tenant, services => services.GetRequiredService<IEstimateCommandService>().SendAsync(estimateId, TestContext.Current.CancellationToken));
        await _site.Host.InTenantAsync(_site.Tenant, async services => await services.GetRequiredService<IEstimateCommandService>().AcceptAsync(estimateId, new EstimateAcceptanceRequest
        {
            Name = "Pat Doe",
            IpAddress = "203.0.113.9",
            Today = DateOnly.FromDateTime(services.GetRequiredService<global::OrchardCore.Modules.IClock>().UtcNow),
        }, TestContext.Current.CancellationToken));

        var converted = await _site.Host.InTenantAsync(_site.Tenant, services => services.GetRequiredService<IEstimateCommandService>().ConvertSectionAsync(estimateId, "hardware", InventoryConstants.RecordKinds.PurchaseRequisition, TestContext.Current.CancellationToken));

        Assert.True(converted.Succeeded, string.Join(" ", converted.Errors));
        Assert.True(RecordRef.TryParse(converted.Conversion.TargetRef, out var requisition));

        return requisition.Id;
    }

    private async Task SignInAsync(IPage page)
    {
        await page.GotoAsync("Login");
        await page.Locator("input[name='LoginForm.UserName']").FillAsync(_site.UserName);
        await page.Locator("input[name='LoginForm.Password']").FillAsync(_site.Password);
        await page.Locator("form:has(input[name='LoginForm.UserName']) button[type='submit']").First.ClickAsync();
        await page.WaitForURLAsync(url => !url.Contains("/Login", StringComparison.OrdinalIgnoreCase));
    }
}
