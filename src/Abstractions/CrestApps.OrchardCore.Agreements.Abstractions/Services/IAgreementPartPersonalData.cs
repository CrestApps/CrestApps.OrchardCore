using System.Text.Json.Nodes;
using CrestApps.OrchardCore.PersonalData;

namespace CrestApps.OrchardCore.Agreements.Services;

/// <summary>
/// Knows the personal data in the terms a module keeps on agreements, such as the contact and address of their visits. A
/// privacy request asks it about the agreement and about the terms every amendment kept. Register it with
/// <see cref="AgreementPartPersonalDataExtensions.AddAgreementPartPersonalData{TPart}"/>.
/// </summary>
public interface IAgreementPartPersonalData
{
    /// <summary>
    /// Gets the name of the part in the agreement's <c>Properties</c>.
    /// </summary>
    string PartName { get; }

    /// <summary>
    /// Tells whether the part is about a person: the contact in it is theirs.
    /// </summary>
    /// <param name="part">The part, as it is stored.</param>
    /// <param name="subject">The person.</param>
    /// <returns>Whether it is about them.</returns>
    bool IsAbout(JsonObject part, PersonalDataSubject subject);

    /// <summary>
    /// Adds what the part says of the person to what is known of them. Asked only of a part that is about them.
    /// </summary>
    /// <param name="part">The part, as it is stored.</param>
    /// <param name="subject">The person.</param>
    void Identify(JsonObject part, PersonalDataSubject subject);

    /// <summary>
    /// Writes the person's data in the part to an export. Asked of a part that is about them, and of the terms of an agreement
    /// with their own account.
    /// </summary>
    /// <param name="part">The part, as it is stored.</param>
    /// <param name="record">The record to add fields to.</param>
    void Export(JsonObject part, PersonalDataRecord record);

    /// <summary>
    /// Removes the person's data from the part and leaves the terms themselves. Asked of a part that is about them,
    /// and of the terms of an agreement with their own account.
    /// </summary>
    /// <param name="part">The part, as it is stored, to change.</param>
    /// <param name="context">The erasure.</param>
    void Erase(JsonObject part, PersonalDataAnonymizeContext context);
}
