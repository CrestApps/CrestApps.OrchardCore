using System.Text;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Notifications;

namespace CrestApps.OrchardCore.Tests.EftOrigination;

/// <summary>
/// Pay with ACH and EFT on at the same time.
/// </summary>
public sealed class EftPayrollTests
{
    [Fact]
    public async Task Pay_FromAnAccountInCanada_GoesByEft_WithThePayrollCode()
    {
        // Arrange: the American provider is there too.
        var context = new EftOriginationTestContext();
        var origin = await context.OriginAsync(settings => settings.TransactionCode = "460");
        var payee = await context.PayeeAsync();
        var method = new DirectDepositPaymentMethod(
            context.Disbursements.Service,
            context.Disbursements.Manager,
            context.Banking.Manager,
            RecipeRoundTrip.Localizer<DirectDepositPaymentMethod>(),
            Mock.Of<IStaffDirectory>());

        // Act
        var paid = await method.PayAsync(new PayStatementPaymentContext
        {
            Statement = new PayStatement { ItemId = "statement-1", StaffMemberId = "pat", EmployerId = "contoso", Currency = "CAD", PayDate = new DateOnly(2026, 11, 16), Snapshot = new() { EmployeeName = "Pat Doe" } },
            Employer = new Employer { ItemId = "contoso", FundingBankAccountId = origin.ItemId },
            Payment = new PayStatementPayment { Amount = 1250.50m, BankAccountId = payee.ItemId, Method = NetPayMethod.BankAccount },
        }, TestContext.Current.CancellationToken);
        var deposit = Assert.Single(context.Disbursements.Store.Entries);
        var (batch, errors) = await context.ReleaseAsync(deposit);

        // Assert
        Assert.Empty(paid.Errors);
        Assert.Empty(errors);
        Assert.Equal(DisbursementsConstants.Methods.Eft, deposit.Method);
        var records = Encoding.ASCII.GetString(await context.Disbursements.Files.ReadAsync(batch.ItemId, TestContext.Current.CancellationToken)).Split("\r\n");
        Assert.Equal("200" + "0000125050", records[1].Substring(24, 13));
    }

    [Fact]
    public void DepositReturnedNotice_WithBothFeaturesOn_IsRegisteredOnce()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        new DirectDepositNotificationsStartup().ConfigureServices(services);
        new EftDirectDepositNotificationsStartup().ConfigureServices(services);

        // Assert
        var types = services.BuildServiceProvider().GetRequiredService<IOptions<NotificationTypeOptions>>().Value.Types;
        Assert.Single(types, type => type.ToString()!.Contains(PayrollConstants.DepositReturnedNotificationType, StringComparison.Ordinal));
    }
}
