using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Customers.Core.Models;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;

namespace CrestApps.OrchardCore.Customers.Core.Services;

/// <summary>
/// Finds and names commerce customers (party kind <see cref="PartyKinds.Customer"/>): the id is the customer record's
/// <see cref="CrestApps.Core.Models.CatalogItem.ItemId"/>, not a user id.
/// </summary>
public sealed class CustomerPartySource : IPartySource
{
    private const int PageSize = 100;

    private readonly ICustomerStore _customerStore;

    /// <summary>
    /// Initializes a new instance of the <see cref="CustomerPartySource"/> class.
    /// </summary>
    /// <param name="customerStore">The customer store.</param>
    public CustomerPartySource(ICustomerStore customerStore)
    {
        _customerStore = customerStore;
    }

    /// <inheritdoc/>
    public string Kind => PartyKinds.Customer;

    /// <inheritdoc/>
    public async Task<IReadOnlyList<PartyOption>> SearchAsync(string query, int count, CancellationToken cancellationToken = default)
    {
        var (_, customers) = await _customerStore.PageAsync(new CustomerQuery { Search = query?.Trim(), NotAnonymized = true }, 0, Math.Max(count, 1), cancellationToken);

        return [.. customers.Select(customer => new PartyOption(customer.ItemId, NameOf(customer)))];
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<string, string>> GetNamesAsync(IReadOnlyCollection<string> ids, CancellationToken cancellationToken = default)
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var id in ids ?? [])
        {
            if (string.IsNullOrEmpty(id) || names.ContainsKey(id))
            {
                continue;
            }

            if (await _customerStore.FindByIdAsync(id, cancellationToken) is { } customer)
            {
                names[id] = NameOf(customer);
            }
        }

        return names;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<string, ContactInfo>> GetContactInfoAsync(IReadOnlyCollection<string> ids, CancellationToken cancellationToken = default)
    {
        var contacts = new Dictionary<string, ContactInfo>(StringComparer.Ordinal);

        foreach (var id in ids ?? [])
        {
            if (string.IsNullOrEmpty(id) || contacts.ContainsKey(id))
            {
                continue;
            }

            if (await _customerStore.FindByIdAsync(id, cancellationToken) is { } customer)
            {
                contacts[id] = ContactInfo.From(PlainNameOf(customer), customer.Email, customer.Phone);
            }
        }

        return contacts;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<string>> FindIdsByEmailAsync(string email, CancellationToken cancellationToken = default)
    {
        if (EmailAddresses.Normalize(email) is not { } address)
        {
            return [];
        }

        var ids = new List<string>();

        // The search finds what starts with the address, so the longer ones are left out here.
        for (var skip = 0; ; skip += PageSize)
        {
            var (_, customers) = await _customerStore.PageAsync(new CustomerQuery { Search = address, NotAnonymized = true }, skip, PageSize, cancellationToken);

            ids.AddRange(customers.Where(customer => EmailAddresses.Normalize(customer.Email) == address).Select(customer => customer.ItemId));

            if (customers.Count < PageSize)
            {
                return ids;
            }
        }
    }

    private static string PlainNameOf(Customer customer)
        => !string.IsNullOrWhiteSpace(customer.DisplayName)
            ? customer.DisplayName
            : !string.IsNullOrWhiteSpace(customer.CompanyName)
                ? customer.CompanyName
                : $"{customer.FirstName} {customer.LastName}".Trim();

    private static string NameOf(Customer customer)
    {
        var name = !string.IsNullOrWhiteSpace(customer.DisplayName)
            ? customer.DisplayName
            : !string.IsNullOrWhiteSpace(customer.CompanyName)
                ? customer.CompanyName
                : $"{customer.FirstName} {customer.LastName}".Trim();

        if (string.IsNullOrEmpty(name))
        {
            return customer.Email ?? customer.ItemId;
        }

        return string.IsNullOrEmpty(customer.Email) ? name : $"{name} ({customer.Email})";
    }
}
