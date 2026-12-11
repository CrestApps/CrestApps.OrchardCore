using CrestApps.Core.AI;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.Marketplace.AI;
using CrestApps.OrchardCore.Marketplace.Models;
using CrestApps.OrchardCore.Marketplace.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Marketplace;

/// <summary>
/// Registers the marketplace AI tools when the Orchard Core AI Agent feature is on: <c>getVendor</c>, and vendors as a read-only kind of the
/// generic record tools (<c>listRecords</c>, <c>getRecord</c>). Vendors are not saved through the record tools: their
/// editor is the vendors controller's own form, not a display driver the tools can replay.
/// </summary>
[Feature(MarketplaceConstants.Feature)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIToolsStartup(IStringLocalizer<AIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<GetVendorTool>(GetVendorTool.TheName)
            .WithTitle(S["Get Vendor"])
            .WithDescription(S["Returns one vendor with its totals per currency (held, available, paid out), its recent earnings per order and its payouts with any failure message. Use it to answer what the store owes a vendor."])
            .WithCategory(S["Marketplace"])
            .Selectable();

        services.AddAIRecordKind<Vendor>("vendor", kind => kind
            .WithTitle(S["Vendor"])
            .WithDescription(S["a marketplace vendor that sells through the store: name, email, status (active or suspended), commission percent (empty uses the store's), country, the user names that manage it and whether its payout account is set up; search matches the start of the name. saveRecord adds or changes a vendor as its page does; a vendor is never deleted here, suspend it instead"])
            .WithPermission(MarketplacePermissions.ManageMarketplace)
            .NewUsing((serviceProvider, cancellationToken) =>
            {
                var now = serviceProvider.GetRequiredService<IClock>().UtcNow;

                return ValueTask.FromResult(new Vendor { ItemId = IdGenerator.GenerateId(), CreatedUtc = now, ModifiedUtc = now });
            })
            .WithEditorPrefix("Vendor")
            // The display driver validates the submitted fields. This kind uses a store without a catalog manager.
            .ValidateUsing((_, _, _) => ValueTask.FromResult(new ValidationResultDetails()))
            .SaveUsing(SaveVendorAsync)

            // The vendors page has no delete: a vendor's earnings and payouts stay on its record.
            .WithInUseCheck((serviceProvider, vendor, cancellationToken) => ValueTask.FromResult("A vendor is never deleted: its earnings and payouts stay on its record. Suspend it instead with saveRecord and the status Suspended."))
            .DeleteUsing((serviceProvider, vendor, cancellationToken) => ValueTask.FromResult(false))
            .UseEditorReplay()
            .FindUsing((serviceProvider, id, cancellationToken) => serviceProvider.GetRequiredService<IVendorStore>().FindByIdAsync(id, cancellationToken))
            .ListUsing(ListVendorsAsync)
            .WithProjection(GetVendorTool.Describe));
    }

    // As the vendor page's Save: a new vendor is added, a changed one is stamped and updated.
    private static async ValueTask SaveVendorAsync(IServiceProvider services, Vendor vendor, bool isNew, CancellationToken cancellationToken)
    {
        var vendors = services.GetRequiredService<IVendorStore>();

        if (isNew)
        {
            await vendors.CreateAsync(vendor, cancellationToken);

            return;
        }

        vendor.ModifiedUtc = services.GetRequiredService<IClock>().UtcNow;
        await vendors.UpdateAsync(vendor, cancellationToken);
    }

    // As the vendors page lists them: by name, the search matching the start of the name.
    private static async ValueTask<PageResult<Vendor>> ListVendorsAsync(IServiceProvider services, AIRecordQuery query, CancellationToken cancellationToken)
    {
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Max(1, query.PageSize);
        var (count, vendors) = await services.GetRequiredService<IVendorStore>().PageAsync(query.Text, (page - 1) * pageSize, pageSize, cancellationToken);

        return new PageResult<Vendor>
        {
            Count = count,
            Entries = vendors,
        };
    }
}

/// <summary>
/// Registers <c>setProductVendor</c> when the Marketplace and AI Agent features are on. It needs <c>ManageMarketplace</c>
/// and <c>EditContent</c> on the product, and publishes the change unless asked to save a draft.
/// </summary>
[Feature(MarketplaceConstants.Feature)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class ProductVendorAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProductVendorAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ProductVendorAIToolsStartup(IStringLocalizer<ProductVendorAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SetProductVendorTool>(SetProductVendorTool.TheName)
            .WithTitle(S["Set Product Vendor"])
            .WithDescription(S["Sets the marketplace vendor a product is sold for, as the product's Vendor card does, or makes it the store's own again; its sales then earn that vendor its share after the store's commission. The product's type needs the Vendor part. Publishes the change unless asked to save a draft. Find the vendor with listRecords (kind vendor) and the product with listProducts."])
            .WithCategory(S["Marketplace"])
            .Selectable();
    }
}
