using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Customers.Models;
using CrestApps.OrchardCore.Customers.PersonalData;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Invoicing;

/// <summary>
/// A person's accepted estimates are exported with how they signed and accepted them; on erasure the estimate loses the
/// name they signed with, the hash of the address they signed from and the address they accepted from, and keeps when it
/// was signed and the hash of the signed document. An estimate made out to a business account is not theirs.
/// </summary>
public sealed class EstimatePersonalDataTests
{
    private static readonly DateTime _signedUtc = new(2026, 12, 1, 15, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Export_ListsTheSignature_AndAnonymize_RemovesTheNameAndAddresses_KeepingTheProof()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        await harness.InScopeAsync(async services =>
        {
            var estimates = services.GetRequiredService<IEstimateStore>();

            await estimates.CreateAsync(Estimate("mine", new PartyRef(PartyKinds.User, "user-1"), "Pat Doe"), TestContext.Current.CancellationToken);
            await estimates.CreateAsync(Estimate("account", new PartyRef(PartyKinds.Account, "acct-1"), "Contoso Ltd."), TestContext.Current.CancellationToken);

            return true;
        });
        var export = new CommercePersonalDataExport();
        var result = new CommercePersonalDataAnonymizeResult();

        // Act
        await harness.InScopeAsync(async services =>
        {
            var subject = new CommercePersonalDataSubject(CustomerOwner.ForUser("user-1"), null);

            await Contributor(services).ExportAsync(new CommercePersonalDataExportContext(subject, export), TestContext.Current.CancellationToken);

            return true;
        });
        await harness.InScopeAsync(async services =>
        {
            var subject = new CommercePersonalDataSubject(CustomerOwner.ForUser("user-1"), "pat@example.com");
            subject.AddName("Pat Doe");

            await Contributor(services).AnonymizeAsync(new CommercePersonalDataAnonymizeContext(subject, "[removed]", result), TestContext.Current.CancellationToken);

            return true;
        });

        // Assert
        var record = Assert.Single(export.Records);
        Assert.Equal(("mine", "Pat Doe", "hash-of-address", "203.0.113.7"), (record.Id, record.Values["SignatureName"], record.Values["SignatureIpHash"], record.Values["AcceptanceIpAddress"]));

        var stored = await harness.InScopeAsync(services => services.GetRequiredService<IEstimateStore>().FindByIdAsync("mine", TestContext.Current.CancellationToken).AsTask());
        Assert.Equal(("[removed]", null, null), (stored.Signature.Name, stored.Signature.IpHash, stored.Signature.UserId));
        Assert.Equal(("[removed]", null), (stored.Acceptance.Name, stored.Acceptance.IpAddress));
        Assert.Equal((_signedUtc, "hash-of-document", "EST-mine"), (stored.Signature.SignedUtc, stored.Signature.DocumentSha256, stored.Number));
        Assert.Equal("[removed]", stored.BillTo.Contact.Name);
        Assert.Equal(1, result.Records[EstimatePersonalDataContributor.EstimateRecordKind]);
        Assert.Single(result.Warnings);

        var account = await harness.InScopeAsync(services => services.GetRequiredService<IEstimateStore>().FindByIdAsync("account", TestContext.Current.CancellationToken).AsTask());
        Assert.Equal("Contoso Ltd.", account.Signature.Name);
    }

    private static EstimatePersonalDataContributor Contributor(IServiceProvider services)
        => new(
            services.GetRequiredService<IEstimateStore>(),
            services.GetRequiredService<IPartyMembershipService>(),
            new Telephony.Doubles.PassThroughStringLocalizer<EstimatePersonalDataContributor>());

    private static Estimate Estimate(string id, PartyRef party, string name)
        => new()
        {
            ItemId = id,
            Number = "EST-" + id,
            Status = EstimateStatus.Accepted,
            Currency = "USD",
            CreatedUtc = _signedUtc.AddDays(-2),
            BillTo = new DocumentParty
            {
                Party = party,
                Contact = new ContactInfo { Name = name, Email = "pat@example.com", Address = new Address { AddressLine1 = "1 Main St" } },
            },
            Signature = new EstimateSignature { Name = name, SignedUtc = _signedUtc, IpHash = "hash-of-address", DocumentSha256 = "hash-of-document", UserId = "user-1" },
            Acceptance = new EstimateAcceptance { Name = name, AcceptedUtc = _signedUtc, IpAddress = "203.0.113.7", UserId = "user-1" },
        };
}
