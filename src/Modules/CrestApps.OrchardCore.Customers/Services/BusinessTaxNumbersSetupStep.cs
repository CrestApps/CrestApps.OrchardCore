using CrestApps.Core.Services;
using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.Customers.Core.Models;
using CrestApps.OrchardCore.Customers.Core.Services;
using CrestApps.OrchardCore.Customers.ViewModels;
using CrestApps.OrchardCore.Taxation.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Customers.Services;

/// <summary>
/// The setup guide's "Verify business tax numbers": a business customer is taxed as a consumer until an administrator
/// verifies their tax number, which a store with rules for businesses has to know, above all after an upgrade from a
/// version that taxed every business customer as one.
/// </summary>
internal sealed class BusinessTaxNumbersSetupStep : IStoreSetupStep
{
    private const int PageSize = 100;

    // Finding one unverified business is enough, so only a store whose latest thousand are all verified reads this many.
    private const int MaxPages = 10;

    private readonly ICustomerStore _customers;
    private readonly INamedCatalog<TaxRule> _rules;
    private readonly LinkGenerator _linkGenerator;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    public BusinessTaxNumbersSetupStep(
        ICustomerStore customers,
        INamedCatalog<TaxRule> rules,
        LinkGenerator linkGenerator,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<BusinessTaxNumbersSetupStep> stringLocalizer)
    {
        _customers = customers;
        _rules = rules;
        _linkGenerator = linkGenerator;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    public string Name
        => "business-tax-numbers";

    public int Order
        => 55;

    public async Task<StoreSetupStepDescription> DescribeAsync(CancellationToken cancellationToken = default)
    {
        var needsAttention = await TaxesBusinessesApartAsync(cancellationToken) && await HasUnverifiedBusinessAsync(cancellationToken);

        return new StoreSetupStepDescription
        {
            Title = S["Verify business tax numbers"],
            Description = needsAttention
                ? S["Your tax rules treat businesses and consumers differently, and some of your business customers have no verified tax number. They are taxed as consumers until you check their number and turn on 'Tax ID verified' on their record. Someone buying for a business account isn't affected."]
                : S["A business customer is taxed as a consumer until you check their tax number and turn on 'Tax ID verified' on their record. It matters only when a tax rule is for businesses or consumers alone, or uses reverse charge."],
            IsDone = !needsAttention,
            IsOptional = true,
            Url = _linkGenerator.GetPathByName(_httpContextAccessor.HttpContext, "CustomersIndex", new RouteValueDictionary { ["Options.Filter"] = nameof(CustomerListFilter.Businesses) }),
            UrlText = S["Business customers"],
        };
    }

    // Whether any rule in use charges a business and a consumer differently.
    private async Task<bool> TaxesBusinessesApartAsync(CancellationToken cancellationToken)
        => (await _rules.GetAllAsync(cancellationToken)).Any(rule => rule.Enabled && (rule.CustomerType is not null || rule.ReverseCharge));

    private async Task<bool> HasUnverifiedBusinessAsync(CancellationToken cancellationToken)
    {
        var query = new CustomerQuery { Kind = CustomerKind.Business, Status = CustomerStatus.Active };

        for (var page = 0; page < MaxPages; page++)
        {
            var (_, customers) = await _customers.PageAsync(query, page * PageSize, PageSize, cancellationToken);

            if (customers.Any(customer => !CustomerTaxProfiles.IsVerified(customer)))
            {
                return true;
            }

            if (customers.Count < PageSize)
            {
                return false;
            }
        }

        return false;
    }
}
