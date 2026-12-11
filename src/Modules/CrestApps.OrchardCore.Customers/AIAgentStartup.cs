using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.Customers.AI;
using CrestApps.OrchardCore.Customers.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Customers;

/// <summary>
/// Adds the Customer Agent while the Customers and AI features are on.
/// </summary>
[Feature(CustomersConstants.Features.Customers)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "customer-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIAgentStartup(IStringLocalizer<AIAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Customer Agent"];
            agent.Description = S["Works with the store's customers: finds them by name, company or email, shows a customer's profile, addresses, recent orders, store credit and loyalty points, adds a person as a customer or updates one, manages their address book, and handles privacy requests by exporting or erasing a customer's personal data. Hand it any job about customers, shoppers, guest customers, customer addresses, or data access and erasure requests. Pass the customer's name, email or id, the address details and the fields to change."];
            agent.Instructions = """
                You work with the store's customers.
                - Find the customer with listCustomers and read them with getCustomer before you change them, their addresses or their data.
                - saveCustomer changes only the fields given and works on people only: a business is an account, not a customer. An anonymized customer cannot be edited, and the email can be set for guests only.
                - Use saveCustomerAddress to add an address or to change one by its id from getCustomer, and to mark the default billing or shipping address; deleteCustomerAddress removes one.
                - getAddressFormat tells which fields a country's addresses need, before you save an address in an unfamiliar country.
                - For a data access request, give the link exportCustomerData returns; the data itself never passes through the conversation.
                - eraseCustomerData erases the customer's personal data everywhere the site keeps it and cannot be undone. Use it only for an erasure request for that exact customer.
                """;

            agent.AddTools(
                ListCustomersTool.TheName,
                GetCustomerTool.TheName,
                SaveCustomerTool.TheName,
                SaveCustomerAddressTool.TheName,
                DeleteCustomerAddressTool.TheName,
                ExportCustomerDataTool.TheName,
                EraseCustomerDataTool.TheName,
                "getAddressFormat");
        });
    }
}
