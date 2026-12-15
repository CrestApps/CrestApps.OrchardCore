using CrestApps.OrchardCore.Customers.Core.Models;
using CrestApps.OrchardCore.Customers.Services;
using CrestApps.OrchardCore.Customers.ViewModels;
using CrestApps.OrchardCore.Orders.Core.Models;

namespace CrestApps.OrchardCore.Tests.Customers;

/// <summary>
/// The Customers admin pages check, save and read a customer through <see cref="CustomerEditorRules"/>. These tests pin
/// what the pages did before the rules moved there: the list filters, the form's checks and the field each error goes
/// to, what a save copies (the email only for a guest), which customers can be edited, and the history the page shows.
/// </summary>
public sealed class CustomerEditorRulesTests
{
    private static readonly DateTime _now = new(2026, 11, 20, 9, 30, 0, DateTimeKind.Utc);

    /// <summary>
    /// Each list filter selects the same customers as before.
    /// </summary>
    [Fact]
    public void ToQuery_SelectsTheCustomersOfEachFilter()
    {
        // Act
        var active = CustomerEditorRules.ToQuery(CustomerListFilter.Active, "ja");
        var withAccount = CustomerEditorRules.ToQuery(CustomerListFilter.WithAccount, null);
        var guests = CustomerEditorRules.ToQuery(CustomerListFilter.Guests, null);
        var businesses = CustomerEditorRules.ToQuery(CustomerListFilter.Businesses, null);
        var disabled = CustomerEditorRules.ToQuery(CustomerListFilter.Disabled, null);
        var all = CustomerEditorRules.ToQuery(CustomerListFilter.All, "ja");

        // Assert
        Assert.Equal("ja", active.Search);
        Assert.Equal(CustomerStatus.Active, active.Status);
        Assert.Null(active.HasAccount);
        Assert.Null(active.Kind);

        Assert.Equal(CustomerStatus.Active, withAccount.Status);
        Assert.True(withAccount.HasAccount);
        Assert.Null(withAccount.Kind);

        Assert.Equal(CustomerStatus.Active, guests.Status);
        Assert.False(guests.HasAccount);
        Assert.Null(guests.Kind);

        Assert.Equal(CustomerStatus.Active, businesses.Status);
        Assert.Null(businesses.HasAccount);
        Assert.Equal(CustomerKind.Business, businesses.Kind);

        Assert.Equal(CustomerStatus.Disabled, disabled.Status);
        Assert.Null(disabled.HasAccount);
        Assert.Null(disabled.Kind);

        Assert.Equal("ja", all.Search);
        Assert.Null(all.Status);
        Assert.Null(all.HasAccount);
        Assert.Null(all.Kind);
    }

    /// <summary>
    /// A form with every problem reports them all, in the page's order.
    /// </summary>
    [Fact]
    public void Check_ReportsEveryProblem_InThePagesOrder()
    {
        // Arrange
        var model = new CustomerEditViewModel { Kind = CustomerKind.Business, Status = CustomerStatus.Anonymized };

        // Act
        var problems = CustomerEditorRules.Check(model, new Customer());

        // Assert
        Assert.Equal([CustomerEditProblem.CompanyNameRequired, CustomerEditProblem.NameRequired, CustomerEditProblem.AnonymizedStatus], problems);
    }

    /// <summary>
    /// A guest's email must be valid; it alone is enough to find the customer again.
    /// </summary>
    [Fact]
    public void Check_ForAGuest_RefusesAnInvalidEmail_ButAcceptsAnEmailAlone()
    {
        // Act
        var invalid = CustomerEditorRules.Check(new CustomerEditViewModel { Email = "not-an-email" }, new Customer());
        var valid = CustomerEditorRules.Check(new CustomerEditViewModel { Email = " jane@example.com " }, new Customer());

        // Assert
        Assert.Equal([CustomerEditProblem.InvalidEmail], invalid);
        Assert.Empty(valid);
    }

    /// <summary>
    /// A customer with an account keeps the account's email: what is typed isn't checked, and the account's email counts
    /// as a way to find them again.
    /// </summary>
    [Fact]
    public void Check_ForAnAccountHolder_UsesTheAccountsEmail()
    {
        // Arrange
        var customer = new Customer { UserId = "user-1", Email = "jane@example.com" };

        // Act
        var problems = CustomerEditorRules.Check(new CustomerEditViewModel { Email = "not-an-email" }, customer);

        // Assert
        Assert.Empty(problems);
    }

    /// <summary>
    /// A saved guest gets the trimmed fields, empty ones as none, its email, and no exemption reason when not exempt.
    /// </summary>
    [Fact]
    public void Apply_ForAGuest_CopiesTheTrimmedFieldsAndTheEmail()
    {
        // Arrange
        var customer = new Customer { TaxExemptionReason = "Charity" };
        var model = new CustomerEditViewModel
        {
            Kind = CustomerKind.Business,
            Status = CustomerStatus.Disabled,
            DisplayName = "  ",
            FirstName = " Jane ",
            LastName = "Doe",
            CompanyName = " Acme ",
            TaxId = " 123 ",
            IsTaxExempt = false,
            TaxExemptionReason = "Charity",
            Email = " jane@example.com ",
            Phone = " 555-0100 ",
            AcceptsMarketing = true,
        };

        // Act
        CustomerEditorRules.Apply(model, customer, _now);

        // Assert
        Assert.Equal(CustomerKind.Business, customer.Kind);
        Assert.Equal(CustomerStatus.Disabled, customer.Status);
        Assert.Null(customer.DisplayName);
        Assert.Equal("Jane", customer.FirstName);
        Assert.Equal("Acme", customer.CompanyName);
        Assert.Equal("123", customer.TaxId);
        Assert.Null(customer.TaxExemptionReason);
        Assert.Equal("jane@example.com", customer.Email);
        Assert.Equal("555-0100", customer.Phone);
        Assert.True(customer.AcceptsMarketing);
        Assert.Equal(_now, customer.ModifiedUtc);
    }

    /// <summary>
    /// A saved account holder keeps the account's email, and a tax-exempt customer keeps the reason.
    /// </summary>
    [Fact]
    public void Apply_ForAnAccountHolder_KeepsTheAccountsEmail()
    {
        // Arrange
        var customer = new Customer { UserId = "user-1", Email = "jane@example.com" };
        var model = new CustomerEditViewModel { FirstName = "Jane", Email = "other@example.com", IsTaxExempt = true, TaxExemptionReason = " Charity " };

        // Act
        CustomerEditorRules.Apply(model, customer, _now);

        // Assert
        Assert.Equal("jane@example.com", customer.Email);
        Assert.True(customer.IsTaxExempt);
        Assert.Equal("Charity", customer.TaxExemptionReason);
    }

    /// <summary>
    /// The form shows what is stored.
    /// </summary>
    [Fact]
    public void ToViewModel_ShowsWhatIsStored()
    {
        // Arrange
        var customer = new Customer { ItemId = "customer-1", UserId = "user-1", Kind = CustomerKind.Business, CompanyName = "Acme", Email = "jane@example.com", AcceptsMarketing = true };

        // Act
        var model = CustomerEditorRules.ToViewModel(customer);

        // Assert
        Assert.Equal(("customer-1", "user-1", CustomerKind.Business, "Acme", "jane@example.com", true), (model.CustomerId, model.UserId, model.Kind, model.CompanyName, model.Email, model.AcceptsMarketing));
    }

    /// <summary>
    /// An anonymized or merged customer, or none, can't be edited; an active or disabled one can.
    /// </summary>
    [Fact]
    public void IsEditable_RefusesAnonymizedAndMergedCustomers()
    {
        // Act and Assert
        Assert.True(CustomerEditorRules.IsEditable(new Customer { Status = CustomerStatus.Active }));
        Assert.True(CustomerEditorRules.IsEditable(new Customer { Status = CustomerStatus.Disabled }));
        Assert.False(CustomerEditorRules.IsEditable(new Customer { Status = CustomerStatus.Anonymized }));
        Assert.False(CustomerEditorRules.IsEditable(new Customer { Status = CustomerStatus.Merged }));
        Assert.False(CustomerEditorRules.IsEditable(null));
    }

    /// <summary>
    /// The history shows an account holder's paid and unpaid orders by user, and the guests merged into the customer.
    /// </summary>
    [Fact]
    public async Task GetHistoryAsync_ShowsAnAccountHoldersOrders_AndTheGuestsMergedIn()
    {
        // Arrange
        var store = new InMemoryCustomerStore();
        store.Customers.Add(new Customer { ItemId = "guest-1", Email = "jane@example.com" });
        var customer = new Customer { ItemId = "customer-1", UserId = "user-1", MergedCustomerIds = ["guest-1", "gone"] };
        var orders = new InMemoryOrderStore();
        orders.Orders.Add(new Order { ItemId = "paid", UserId = "user-1", Status = OrderStatus.Paid, CreatedUtc = _now });
        orders.Orders.Add(new Order { ItemId = "unpaid", UserId = "user-1", Status = OrderStatus.AwaitingPayment, CreatedUtc = _now.AddDays(-1) });
        orders.Orders.Add(new Order { ItemId = "other", UserId = "user-2", Status = OrderStatus.Paid, CreatedUtc = _now });

        // Act
        var history = await CustomerEditorRules.GetHistoryAsync(customer, store, orders, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(history.HasOrders);
        Assert.Equal(["paid", "unpaid"], history.Orders.Select(order => order.ItemId));
        Assert.Equal(["guest-1"], history.MergedCustomers.Select(guest => guest.ItemId));
        Assert.Null(history.MergedInto);
    }

    /// <summary>
    /// A guest's orders are found by the customer, a merged guest shows the customer it moved to, and with Orders off
    /// there are no orders.
    /// </summary>
    [Fact]
    public async Task GetHistoryAsync_ForAMergedGuest_ShowsWhereItMoved_AndNoOrdersWithOrdersOff()
    {
        // Arrange
        var store = new InMemoryCustomerStore();
        store.Customers.Add(new Customer { ItemId = "customer-1", FirstName = "Jane" });
        var guest = new Customer { ItemId = "guest-1", MergedIntoCustomerId = "customer-1", MergedUtc = _now };

        // Act
        var history = await CustomerEditorRules.GetHistoryAsync(guest, store, orders: null, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(history.HasOrders);
        Assert.Empty(history.Orders);
        Assert.Equal("customer-1", history.MergedInto?.ItemId);
        Assert.Equal(_now, history.MergedUtc);
    }

    /// <summary>
    /// A guest's orders are those of the customer record, since a guest has no user.
    /// </summary>
    [Fact]
    public async Task GetHistoryAsync_ForAGuest_FindsTheOrdersOfTheCustomerRecord()
    {
        // Arrange
        var guest = new Customer { ItemId = "guest-1" };
        var orders = new InMemoryOrderStore();
        orders.Orders.Add(new Order { ItemId = "mine", CustomerId = "guest-1", Status = OrderStatus.Paid, CreatedUtc = _now });
        orders.Orders.Add(new Order { ItemId = "theirs", CustomerId = "guest-2", Status = OrderStatus.Paid, CreatedUtc = _now });

        // Act
        var history = await CustomerEditorRules.GetHistoryAsync(guest, new InMemoryCustomerStore(), orders, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["mine"], history.Orders.Select(order => order.ItemId));
    }
}
