using CrestApps.OrchardCore.Customers.Drivers;
using CrestApps.OrchardCore.Customers.ViewModels;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using OrchardCore.DisplayManagement.Handlers;

namespace CrestApps.OrchardCore.Tests.Customers;

/// <summary>
/// "Tax ID verified" is read from the form and shown again, so saving a customer keeps it.
/// </summary>
public sealed class CustomerEditDisplayDriverTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Update_ReadsWhetherTheTaxIdIsVerified(bool verified)
    {
        // Arrange
        var model = new CustomerEditViewModel { TaxId = "DE123456789", TaxIdVerified = !verified };
        var context = new UpdateEditorContext(null, string.Empty, false, string.Empty, null, null, new FakeUpdateModel(new CustomerEditViewModel { TaxId = "DE123456789", TaxIdVerified = verified }));

        // Act
        await new CustomerEditDisplayDriver(new PassThroughStringLocalizer<CustomerEditDisplayDriver>()).UpdateAsync(model, context);

        // Assert
        Assert.Equal(verified, model.TaxIdVerified);
    }
}
