using CrestApps.OrchardCore.Addresses.Core.Editing;
using CrestApps.OrchardCore.Addresses.Core.Services;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Addresses.Services;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Customers;
using CrestApps.OrchardCore.Customers.Controllers;
using CrestApps.OrchardCore.Customers.Core.Models;
using CrestApps.OrchardCore.Customers.Core.Services;
using CrestApps.OrchardCore.Customers.Services;
using CrestApps.OrchardCore.Customers.ViewModels;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;
using OrchardCore.Users.Services;

namespace CrestApps.OrchardCore.Tests.Customers;

/// <summary>
/// The Customers admin pages save a customer, or an address of theirs, only when the form is valid: a form that names no
/// one, an invalid email, an incomplete address or an editor card that refuses the post shows the form again, saves
/// nothing and leaves the customer as it was; and only someone who manages customers deletes an address or erases a
/// customer. These tests pin the order the pages check and save in, as it was before their rules moved to
/// <see cref="CustomerEditorRules"/>.
/// </summary>
public sealed class CustomersAdminControllerTests
{
    private static readonly DateTime _now = new(2026, 11, 20, 9, 30, 0, DateTimeKind.Utc);

    private readonly Mock<ICustomerStore> _store = new();
    private readonly Mock<ICustomerPrivacyService> _privacy = new();
    private readonly Mock<IDisplayManager<CustomerEditViewModel>> _editor = new();
    private readonly RecordingNotifier _notifier = new();
    private readonly List<Customer> _customers = [];

    public CustomersAdminControllerTests()
    {
        _store.Setup(store => store.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(_customers.FirstOrDefault(customer => customer.ItemId == id)));
    }

    /// <summary>
    /// A new customer the form gives no name, company or email for is shown again with the error, and not added.
    /// </summary>
    [Fact]
    public async Task CreatePost_WhenNothingIdentifiesTheCustomer_ShowsTheFormAgain_AndAddsNoOne()
    {
        // Arrange
        var controller = CreateController(CustomerPermissions.ManageCustomers);

        // Act
        var result = await controller.CreatePost(new CustomerEditViewModel());

        // Assert
        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("Edit", view.ViewName);
        Assert.True(controller.ModelState.ContainsKey(string.Empty));
        _store.Verify(store => store.CreateAsync(It.IsAny<Customer>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// A new customer with an invalid email is shown again with the error on the email, and not added.
    /// </summary>
    [Fact]
    public async Task CreatePost_WithAnInvalidEmail_ShowsTheFormAgain_AndAddsNoOne()
    {
        // Arrange
        var controller = CreateController(CustomerPermissions.ManageCustomers);

        // Act
        var result = await controller.CreatePost(new CustomerEditViewModel { FirstName = "Jane", Email = "not-an-email" });

        // Assert
        Assert.Equal("Edit", Assert.IsType<ViewResult>(result).ViewName);
        Assert.True(controller.ModelState.ContainsKey(nameof(CustomerEditViewModel.Email)));
        _store.Verify(store => store.CreateAsync(It.IsAny<Customer>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// A valid new customer is added once.
    /// </summary>
    [Fact]
    public async Task CreatePost_WhenTheFormIsValid_AddsTheCustomerOnce()
    {
        // Arrange
        var controller = CreateController(CustomerPermissions.ManageCustomers);

        // Act
        var result = await controller.CreatePost(new CustomerEditViewModel { FirstName = " Jane ", Email = "jane@example.com" });

        // Assert
        Assert.IsType<RedirectToActionResult>(result);
        _store.Verify(store => store.CreateAsync(It.Is<Customer>(customer => customer.FirstName == "Jane"), It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// A customer whose edited email is invalid is shown again with what was typed, is not saved, and keeps its fields.
    /// </summary>
    [Fact]
    public async Task EditPost_WithAnInvalidEmail_ShowsTheFormAgain_SavesNothing_AndKeepsTheCustomer()
    {
        // Arrange
        var customer = Guest();
        _customers.Add(customer);
        var controller = CreateController(CustomerPermissions.ManageCustomers);

        // Act
        var result = await controller.EditPost("customer-1", new CustomerEditViewModel { FirstName = "Janet", LastName = "Smith", Email = "not-an-email" });

        // Assert
        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("Janet", Assert.IsType<CustomerEditViewModel>(view.Model).FirstName);
        Assert.True(controller.ModelState.ContainsKey(nameof(CustomerEditViewModel.Email)));
        AssertUnchanged(customer);
        _store.Verify(store => store.UpdateAsync(It.IsAny<Customer>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// A customer whose editor card, added by another module, refuses the post is shown again, is not saved, and keeps its
    /// fields: what was typed is not copied onto it before the card's error is known.
    /// </summary>
    [Fact]
    public async Task EditPost_WhenAnEditorCardRefuses_ShowsTheFormAgain_SavesNothing_AndKeepsTheCustomer()
    {
        // Arrange
        var customer = Guest();
        _customers.Add(customer);
        var controller = CreateController(CustomerPermissions.ManageCustomers);
        _editor
            .Setup(manager => manager.UpdateEditorAsync(It.IsAny<CustomerEditViewModel>(), It.IsAny<IUpdateModel>(), It.IsAny<bool>(), It.IsAny<string>(), It.IsAny<string>()))
            .Callback(() => controller.ModelState.AddModelError("Loyalty.Note", RefusingSectionDisplayDriver<CustomerEditViewModel>.Error))
            .ReturnsAsync(Mock.Of<IShape>());

        // Act
        var result = await controller.EditPost("customer-1", new CustomerEditViewModel { FirstName = "Janet", LastName = "Smith", Email = "janet@example.com" });

        // Assert
        Assert.IsType<ViewResult>(result);
        Assert.True(controller.ModelState.ContainsKey("Loyalty.Note"));
        AssertUnchanged(customer);
        _store.Verify(store => store.UpdateAsync(It.IsAny<Customer>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// A valid edit saves the customer once, with what was typed.
    /// </summary>
    [Fact]
    public async Task EditPost_WhenTheFormIsValid_SavesTheCustomerOnce()
    {
        // Arrange
        var customer = Guest();
        _customers.Add(customer);
        var controller = CreateController(CustomerPermissions.ManageCustomers);

        // Act
        var result = await controller.EditPost("customer-1", new CustomerEditViewModel { FirstName = "Janet", LastName = "Smith", Email = "janet@example.com" });

        // Assert
        Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Janet", customer.FirstName);
        _store.Verify(store => store.UpdateAsync(customer, It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// An incomplete address is shown again with its errors, is not saved, and the address book stays as it was.
    /// </summary>
    [Fact]
    public async Task AddressEditPost_WhenTheAddressIsIncomplete_ShowsTheFormAgain_AndSavesNothing()
    {
        // Arrange
        var customer = Guest();
        _customers.Add(customer);
        var controller = CreateController(CustomerPermissions.ManageCustomers);

        // Act
        var result = await controller.AddressEditPost("customer-1", "address-1", new CustomerAddressViewModel
        {
            Label = "Work",
            Address = new AddressEditorViewModel { Country = "US", City = "Chicago" },
        });

        // Assert
        Assert.Equal("AddressEdit", Assert.IsType<ViewResult>(result).ViewName);
        Assert.False(controller.ModelState.IsValid);
        var address = Assert.Single(customer.Addresses);
        Assert.Equal("Home", address.Label);
        Assert.Equal("Springfield", address.Address.City);
        _store.Verify(store => store.UpdateAsync(It.IsAny<Customer>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Someone who can only view customers can't delete an address.
    /// </summary>
    [Fact]
    public async Task AddressDelete_WithoutManageCustomers_IsForbidden_AndDeletesNothing()
    {
        // Arrange
        var customer = Guest();
        _customers.Add(customer);
        var controller = CreateController(CustomerPermissions.ViewCustomers);

        // Act
        var result = await controller.AddressDelete("customer-1", "address-1");

        // Assert
        Assert.IsType<ForbidResult>(result);
        Assert.Single(customer.Addresses);
        _store.Verify(store => store.UpdateAsync(It.IsAny<Customer>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Someone who can only view customers can't erase a customer's personal data.
    /// </summary>
    [Fact]
    public async Task Erase_WithoutManageCustomers_IsForbidden_AndErasesNothing()
    {
        // Arrange
        _customers.Add(Guest());
        var controller = CreateController(CustomerPermissions.ViewCustomers);

        // Act
        var result = await controller.Erase("customer-1");

        // Assert
        Assert.IsType<ForbidResult>(result);
        _privacy.Verify(privacy => privacy.EraseAsync(It.IsAny<Customer>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private static Customer Guest()
        => new()
        {
            ItemId = "customer-1",
            FirstName = "Jane",
            LastName = "Doe",
            Email = "jane@example.com",
            CreatedUtc = _now.AddDays(-30),
            ModifiedUtc = _now.AddDays(-30),
            Addresses =
            [
                new CustomerAddress
                {
                    AddressId = "address-1",
                    Label = "Home",
                    Address = new Address { Name = "Jane Doe", AddressLine1 = "1 Main St", City = "Springfield", Region = "IL", PostalCode = "62701", Country = "US" },
                },
            ],
        };

    private static void AssertUnchanged(Customer customer)
    {
        Assert.Equal("Jane", customer.FirstName);
        Assert.Equal("Doe", customer.LastName);
        Assert.Equal("jane@example.com", customer.Email);
        Assert.Equal(_now.AddDays(-30), customer.ModifiedUtc);
    }

    private CustomersAdminController CreateController(params Permission[] grants)
    {
        var clock = new Mock<IClock>();
        clock.Setup(value => value.UtcNow).Returns(_now);

        // The address book is the real one, as the address pages and the invalid edit page read it.
        var formats = new DefaultAddressFormatProvider();
        var countries = new DefaultCountryService();
        var addressEditor = new DefaultAddressEditorService(formats, new DefaultAddressValidator(formats, countries), countries, new PassThroughStringLocalizer<DefaultAddressEditorService>());
        var addressBook = new CustomerAddressBook(addressEditor, new DefaultAddressFormatter(formats, countries), new ModelShapeFactory(), new PassThroughStringLocalizer<CustomerAddressBook>());

        // The services the form, delete and erase actions do not use are passed as null.
        return new CustomersAdminController(
            _store.Object,
            _privacy.Object,
            addressBook,
            Mock.Of<IUserService>(),
            TestSecurity.Granting(grants),
            shapeFactory: null,
            _notifier,
            clock.Object,
            Options.Create(new PagerOptions()),
            new PassThroughStringLocalizer<CustomersAdminController>(),
            new EchoHtmlLocalizer<CustomersAdminController>(),
            Mock.Of<IDisplayManager<Customer>>(),
            _editor.Object,
            Mock.Of<IDisplayManager<CustomerAddressViewModel>>(),
            Mock.Of<IUpdateModelAccessor>(),
            Mock.Of<IConsentService>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = TestSecurity.User("manager") } },
        };
    }
}
