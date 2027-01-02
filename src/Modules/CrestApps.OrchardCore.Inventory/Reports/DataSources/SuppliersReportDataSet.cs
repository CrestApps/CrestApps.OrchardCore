using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.DataSources;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Inventory.Reports.DataSources;

/// <summary>
/// One row per account that is a supplier: its name, code, order e-mail, lead time and currency. The business's
/// customer number with the supplier is not exposed.
/// </summary>
public sealed class SuppliersReportDataSet : IndexedReportDataSet<ContentItem, SupplierIndex>, IInventoryReportDataSet
{
    /// <summary>
    /// The name of the field that holds the account's content item id.
    /// </summary>
    public const string AccountIdField = "AccountId";

    /// <summary>
    /// Initializes a new instance of the <see cref="SuppliersReportDataSet"/> class.
    /// </summary>
    /// <param name="session">The YesSql session the accounts are read from.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SuppliersReportDataSet(
        ISession session,
        IAuthorizationService authorizationService,
        IStringLocalizer<SuppliersReportDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(
                InventoryConstants.DataSets.Suppliers,
                stringLocalizer["Suppliers"],
                stringLocalizer["One row per account that is a supplier: its name, code, order e-mail, lead time and currency."]),
            session,
            authorizationService,
            collection: null,
            InventoryPermissions.ViewInventory)
    {
        var S = stringLocalizer;
        var supplier = S["Supplier"].Value;

        AddField(AccountIdField, S["Account ID"], DataFieldType.Text, record => record.ContentItemId, supplier).Identifier();
        AddField(nameof(SupplierIndex.Name), S["Name"], DataFieldType.Text, record => record.DisplayText, supplier);
        AddField(nameof(SupplierPart.SupplierCode), S["Supplier code"], DataFieldType.Text, record => Part(record)?.SupplierCode, supplier);
        AddField(nameof(SupplierPart.OrderEmail), S["Order e-mail"], DataFieldType.Text, record => Part(record)?.OrderEmail, supplier);
        AddField(nameof(SupplierPart.LeadTimeDays), S["Lead time (days)"], DataFieldType.Integer, record => Part(record)?.LeadTimeDays, supplier);
        AddField(nameof(SupplierPart.Currency), S["Currency"], DataFieldType.Text, record => Part(record)?.Currency, supplier);

        CompleteDescription();
    }

    private static SupplierPart Part(ContentItem item)
        => item.TryGet<SupplierPart>(out var part) ? part : null;

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, System.Linq.Expressions.Expression<Func<SupplierIndex, string>>> KeyColumns =>
        new Dictionary<string, System.Linq.Expressions.Expression<Func<SupplierIndex, string>>>(StringComparer.Ordinal)
        {
            [AccountIdField] = index => index.AccountContentItemId,
        };

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, string> GetAggregateColumns()
        => new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [AccountIdField] = nameof(SupplierIndex.AccountContentItemId),
            [nameof(SupplierIndex.Name)] = nameof(SupplierIndex.Name),
            [nameof(SupplierPart.SupplierCode)] = nameof(SupplierIndex.SupplierCode),
        };
}
