using CrestApps.Core;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PersonalData;
using CrestApps.OrchardCore.WorkOrders.Core.Services;
using CrestApps.OrchardCore.WorkOrders.Models;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Agreements;

/// <summary>
/// What agreements and their amendments say of a person is exported and erased: the contact, address and access notes of
/// their visits, now and before every change. The prices and hours stay, and so does everything of a business account.
/// </summary>
public sealed class AgreementPersonalDataTests
{
    [Theory]
    [InlineData("email")]
    [InlineData("phone")]
    [InlineData("account")]
    public async Task ThePerson_IsExportedAndErased_InTheTermsAndInEveryAmendment(string foundBy)
    {
        // Arrange: Pat was the contact until Sam took over, which an amendment keeps.
        await using var kit = await CreateAsync();
        var mine = await CreateAsync(kit, "acc-mine", "Pat Doe", "pat@example.com", "+17025550101");
        var business = await CreateAsync(kit, "acc-business", "Sam Roe", "sam@example.com", "+17025550102");
        await AmendAsync(kit, mine.ItemId, item =>
        {
            item.Notes = "Pat Doe has a dog.";
            item.Additions[0].UnitPrice = 80m;
        });
        var subject = foundBy switch
        {
            "email" => new PersonalDataSubject(email: "Pat@Example.com"),
            "phone" => WithPhone("+17025550101"),
            _ => WithParty(new PartyRef(PartyKinds.Account, "acc-mine")),
        };

        // Act
        var export = await ExportAsync(kit, subject);
        await kit.Harness.RunAsync(services => Contributor(services).IdentifyAsync(subject, TestContext.Current.CancellationToken), commit: false);
        var result = new PersonalDataAnonymizeResult();
        await kit.Harness.RunAsync(services => Contributor(services).AnonymizeAsync(new PersonalDataAnonymizeContext(subject, "[removed]", result), TestContext.Current.CancellationToken));

        // Assert: exported once for the agreement and once for its amendment.
        Assert.Equal([AgreementsConstants.RecordKind, AgreementPersonalDataContributor.AmendmentRecordKind], export.Records.Select(record => record.Kind).Order());
        var record = Assert.Single(export.Records, record => record.Kind == AgreementsConstants.RecordKind);
        Assert.Equal(("Pat Doe", "pat@example.com", "Key under the mat"), (record.Fields["ContactName"], record.Fields["ContactEmail"], record.Fields["AccessNotes"]));

        // Assert: erased in both, with what was agreed kept.
        var (agreement, amendment) = await ReadAsync(kit, mine.ItemId);
        Assert.Equal((80m, 600m, AgreementStatus.Active), (agreement.Additions[0].UnitPrice, agreement.Entitlements[0].Amount, agreement.Status));
        Assert.True(agreement.TryGet<WorkOrderAgreementTerms>(out var terms));
        Assert.Equal(40m, terms.PricePerVisit);
        Assert.Contains("75", amendment.Before, StringComparison.Ordinal);
        Assert.Equal((null, null, null, null), (terms.Contact.Email, terms.Contact.Phone, terms.ServiceAddress, terms.AccessNotes));

        foreach (var text in new[] { terms.Contact.Name, amendment.Before, amendment.After })
        {
            Assert.DoesNotContain("pat@example.com", text ?? string.Empty, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("5550101", text ?? string.Empty, StringComparison.Ordinal);
            Assert.DoesNotContain("1 Main St", text ?? string.Empty, StringComparison.Ordinal);
            Assert.DoesNotContain("under the mat", text ?? string.Empty, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("Pat", agreement.Notes ?? string.Empty, StringComparison.Ordinal);

        // Assert: no amendment was made of the erasure, and the other account's agreement is as it was.
        Assert.Single(await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementAmendmentService>().ListAsync(mine.ItemId), commit: false));
        var other = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementManager>().FindByIdAsync(business.ItemId).AsTask(), commit: false);
        Assert.True(other.TryGet<WorkOrderAgreementTerms>(out var untouched));
        Assert.Equal(("Sam Roe", "sam@example.com", "Key under the mat"), (untouched.Contact.Name, untouched.Contact.Email, untouched.AccessNotes));
    }

    [Fact]
    public async Task AMemberOfABusinessAccount_IsNotItsAgreement()
    {
        // Arrange: the person is known by their user only.
        await using var kit = await CreateAsync();
        await CreateAsync(kit, "acc-business", "Sam Roe", "sam@example.com", "+17025550102");

        // Act
        var export = await ExportAsync(kit, new PersonalDataSubject("user-1", "pat@example.com"));

        // Assert
        Assert.Empty(export.Records);
    }

    private static Task<AgreementsTests.Kit> CreateAsync()
        => AgreementsTests.Kit.CreateAsync(services => services.AddAgreementPartPersonalData<WorkOrderAgreementPersonalData>());

    private static Task<Agreement> CreateAsync(AgreementsTests.Kit kit, string accountId, string name, string email, string phone)
        => kit.CreateAsync(item =>
        {
            item.Name = "Care plan";
            item.AccountId = accountId;
            item.Status = AgreementStatus.Active;
            item.Kind = AgreementKinds.RecurringService;
            item.Additions = [new AgreementAddition { Id = "ws", Description = "Workstations", Quantity = 1, UnitPrice = 75m }];
            item.Entitlements = [new AgreementEntitlement { Id = "h", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month }];
            item.Put(new WorkOrderAgreementTerms
            {
                Contact = new WorkOrderContact { Name = name, Email = email, Phone = phone },
                ServiceAddress = new Address { AddressLine1 = "1 Main St" },
                AccessNotes = "Key under the mat",
                PricePerVisit = 40m,
            });
        });

    private static async Task AmendAsync(AgreementsTests.Kit kit, string id, Action<Agreement> change)
    {
        var amended = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementAmendmentService>().AmendAsync(id, change, "Asked by the client"));

        Assert.True(amended.Succeeded, string.Join(" ", amended.Errors));
    }

    private static Task<PersonalDataExport> ExportAsync(AgreementsTests.Kit kit, PersonalDataSubject subject)
        => kit.Harness.RunAsync(async services =>
        {
            var export = new PersonalDataExport();

            await Contributor(services).ExportAsync(new PersonalDataExportContext(subject, export), TestContext.Current.CancellationToken);

            return export;
        }, commit: false);

    private static Task<(Agreement Agreement, AgreementAmendment Amendment)> ReadAsync(AgreementsTests.Kit kit, string id)
        => kit.Harness.RunAsync(async services => (
            await services.GetRequiredService<IAgreementManager>().FindByIdAsync(id),
            Assert.Single(await services.GetRequiredService<IAgreementAmendmentService>().ListAsync(id))), commit: false);

    private static AgreementPersonalDataContributor Contributor(IServiceProvider services)
        => services.GetServices<IPersonalDataContributor>().OfType<AgreementPersonalDataContributor>().Single();

    private static PersonalDataSubject WithPhone(string phone)
    {
        var subject = new PersonalDataSubject("user-9");
        subject.AddPhoneNumber(phone);

        return subject;
    }

    private static PersonalDataSubject WithParty(PartyRef party)
    {
        var subject = new PersonalDataSubject("user-9");
        subject.AddParty(party);

        return subject;
    }
}
