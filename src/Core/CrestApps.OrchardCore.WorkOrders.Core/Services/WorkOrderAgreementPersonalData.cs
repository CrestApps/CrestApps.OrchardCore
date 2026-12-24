using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PersonalData;
using CrestApps.OrchardCore.WorkOrders.Models;

namespace CrestApps.OrchardCore.WorkOrders.Core.Services;

/// <summary>
/// Knows the person in the visit terms of agreements: who is met, where, and how to get in.
/// </summary>
internal sealed class WorkOrderAgreementPersonalData : IAgreementPartPersonalData
{
    /// <inheritdoc/>
    public string PartName => nameof(WorkOrderAgreementTerms);

    /// <inheritdoc/>
    public bool IsAbout(JsonObject part, PersonalDataSubject subject)
    {
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(subject);

        var phone = ContactText(part, nameof(WorkOrderContact.Phone));
        var customerId = Text(part[nameof(WorkOrderAgreementTerms.CustomerId)]);

        return subject.IsEmail(ContactText(part, nameof(WorkOrderContact.Email)))
            || subject.IsPhoneNumber(phone)
            || subject.MatchesPhoneNumber(phone)
            || !string.IsNullOrEmpty(customerId) && subject.Parties.Any(party => string.Equals(party.Kind, PartyKinds.Customer, StringComparison.OrdinalIgnoreCase) && string.Equals(party.Id, customerId, StringComparison.Ordinal));
    }

    /// <inheritdoc/>
    public void Identify(JsonObject part, PersonalDataSubject subject)
    {
        subject.AddName(ContactText(part, nameof(WorkOrderContact.Name)));
        subject.AddEmail(ContactText(part, nameof(WorkOrderContact.Email)));
        subject.AddPhoneNumber(ContactText(part, nameof(WorkOrderContact.Phone)));
    }

    /// <inheritdoc/>
    public void Export(JsonObject part, PersonalDataRecord record)
    {
        record.Fields["ContactName"] = ContactText(part, nameof(WorkOrderContact.Name));
        record.Fields["ContactEmail"] = ContactText(part, nameof(WorkOrderContact.Email));
        record.Fields["ContactPhone"] = ContactText(part, nameof(WorkOrderContact.Phone));
        record.Fields[nameof(WorkOrderAgreementTerms.ServiceAddress)] = AddressText(part[nameof(WorkOrderAgreementTerms.ServiceAddress)]);
        record.Fields[nameof(WorkOrderAgreementTerms.AccessNotes)] = Text(part[nameof(WorkOrderAgreementTerms.AccessNotes)]);
    }

    /// <inheritdoc/>
    public void Erase(JsonObject part, PersonalDataAnonymizeContext context)
    {
        part[nameof(WorkOrderAgreementTerms.Contact)] = new JsonObject
        {
            [nameof(WorkOrderContact.Name)] = context.ReplaceName(ContactText(part, nameof(WorkOrderContact.Name))),
        };
        part.Remove(nameof(WorkOrderAgreementTerms.ServiceAddress));
        part.Remove(nameof(WorkOrderAgreementTerms.AccessNotes));
    }

    private static string ContactText(JsonObject part, string name)
        => part[nameof(WorkOrderAgreementTerms.Contact)] is JsonObject contact ? Text(contact[name]) : null;

    private static string Text(JsonNode node)
        => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static string AddressText(JsonNode node)
    {
        try
        {
            return node.Deserialize<Address>()?.ToString();
        }
        catch (JsonException)
        {
            return node.ToJsonString();
        }
    }
}
