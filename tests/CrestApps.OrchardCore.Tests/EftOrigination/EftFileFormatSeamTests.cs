using System.ComponentModel.DataAnnotations;
using System.Text;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.EftOrigination.Models;
using CrestApps.OrchardCore.Banking.EftOrigination.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Parties.Models;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Tests.EftOrigination;

/// <summary>
/// Another country's format needs only the format: nothing generic changes for it.
/// </summary>
public sealed class EftFileFormatSeamTests
{
    [Fact]
    public async Task AFormatOfAnotherCountry_GoesFromTheOriginatorToAReleasedBatch()
    {
        // Arrange
        var context = new EftOriginationTestContext(new EuroFormat());
        var origin = await AccountAsync(context, "DE02120300000000202051", default);
        var payee = await AccountAsync(context, "FR1420041010050500013M02606", new PartyRef("Staff", "pat"));
        Assert.True(await context.Banking.Service.ChangeStatusAsync(payee, BankAccountStatus.Verified, "Called the bank", cancellationToken: TestContext.Current.CancellationToken));
        var profile = await context.ProfileManager.NewAsync(new JsonObject { ["Name"] = "Euro", ["BankAccountId"] = origin.ItemId }, TestContext.Current.CancellationToken);
        await context.ProfileManager.CreateAsync(profile, TestContext.Current.CancellationToken);
        var validation = await context.ProfileManager.ValidateAsync(profile, TestContext.Current.CancellationToken);

        // Act
        var payment = await context.DisburseAsync(origin, payee, "1", 12.34m);
        var (batch, errors) = await context.ReleaseAsync(payment);

        // Assert
        Assert.True(validation.Succeeded, string.Join(" ", validation.Errors.Select(error => error.ErrorMessage)));
        Assert.Equal("Euro", profile.Format);
        Assert.Empty(errors);
        Assert.Equal((DisbursementBatchStatus.Released, "euro-7.xml"), (batch.Status, batch.FileName));
        Assert.Equal(DisbursementStatus.Submitted, payment.Status);
        Assert.Equal(
            $"<file number=\"7\"><pay to=\"FR1420041010050500013M02606\" amount=\"12.34\" ref=\"{payment.TraceNumber}\"/></file>",
            Encoding.UTF8.GetString(await context.Disbursements.Files.ReadAsync(batch.ItemId, TestContext.Current.CancellationToken)));
        Assert.Equal(DisbursementsConstants.Methods.Eft, await context.Disbursements.Service.FindBankTransferMethodAsync(origin, TestContext.Current.CancellationToken));
    }

    // An IBAN is the only number: there is no routing number.
    private static async Task<BankAccount> AccountAsync(EftOriginationTestContext context, string iban, PartyRef owner)
    {
        var account = await context.Banking.Manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

        account.Name = "Euro account";
        account.HolderName = "Contoso GmbH";
        account.Owner = owner;
        account.Country = iban.Substring(0, 2);
        account.Currency = "EUR";
        Assert.Empty(context.Banking.Service.ApplyNumbers(account, iban, iban));
        await context.Banking.Manager.CreateAsync(account, TestContext.Current.CancellationToken);

        return account;
    }

    private sealed class EuroFormat : IEftFileFormat
    {
        public string Name => "Euro";

        [System.Text.Json.Serialization.JsonIgnore]
        public LocalizationSource DisplayName { get; } = LocalizationSource.Create<EuroFormat>("Euro area");

        public IReadOnlyCollection<string> Countries => ["DE", "FR"];

        public IReadOnlyCollection<string> Currencies => ["EUR"];

        public IReadOnlyList<ValidationResult> ValidateOriginator(EftOriginatorProfile originator)
            => [];

        public EftNumbering GetNumbering(EftOriginatorProfile originator)
            => new(originator.ItemId, 7, 99);

        public string CheckArrivalDate(EftOriginatorProfile originator, DateOnly date, DateOnly today)
            => null;

        public IReadOnlyList<string> Validate(EftFileContext context)
            => [];

        public EftFile Write(EftFileContext context)
        {
            var payments = context.Payments.Select(payment => FormattableString.Invariant($"<pay to=\"{payment.AccountNumber}\" amount=\"{payment.Amount}\" ref=\"{payment.Reference}\"/>"));

            return new EftFile
            {
                Content = Encoding.UTF8.GetBytes($"<file number=\"{context.Number}\">{string.Concat(payments)}</file>"),
                FileName = $"euro-{context.Number}.xml",
                ContentType = "application/xml",
            };
        }
    }
}
