using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.PointOfSale;
using CrestApps.OrchardCore.PointOfSale.AI;
using CrestApps.OrchardCore.PointOfSale.Models;
using CrestApps.OrchardCore.PointOfSale.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using OrchardCore.Security.Services;
using YesSqlSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Commerce.AI;

/// <summary>
/// <c>saveRegister</c> adds or changes a register under Manage registers with the register editor's rules, which the page
/// shares: one of the store's locations, the store's street, city and two-letter country, a three-letter currency or none,
/// roles that exist, and keys of departments that exist with a preset amount the department can ring up. Values left out
/// keep their value; the roles and keys given replace the whole list.
/// </summary>
public sealed class SaveRegisterToolTests
{
    private readonly List<Register> _registers =
    [
        new Register
        {
            ItemId = "register-1",
            Name = "Downtown till",
            LocationId = "downtown",
            Currency = "USD",
            Roles = ["Cashier"],
            Keys = [new RegisterKey { DepartmentId = "candy", Label = "Sweets", PresetAmount = 2m }],
            Address = new Address { AddressLine1 = "1 Main St", City = "Springfield", Country = "US" },
        },
    ];

    private readonly Mock<YesSqlSession> _session = new();

    [Fact]
    public async Task SaveRegister_RefusesACallerWhoIsNotSignedIn_OrWithoutManageRegisters()
    {
        // Act
        var anonymous = await AgentToolTestContext.InvokeAsync(new SaveRegisterTool(), Build(signedIn: false), new() { ["registerId"] = "register-1", ["name"] = "Changed" });
        var refused = await AgentToolTestContext.InvokeAsync(new SaveRegisterTool(), Build(authorize: (permission, _) => permission.Name != PosPermissions.ManageRegisters.Name), new() { ["registerId"] = "register-1", ["name"] = "Changed" });

        // Assert
        Assert.Equal(PointOfSaleAIToolBase.NotAllowedMessage, anonymous);
        Assert.Equal(PointOfSaleAIToolBase.NotAllowedMessage, refused);
        Assert.Equal("Downtown till", _registers[0].Name);
    }

    [Fact]
    public async Task SaveRegister_AddsARegister_WithItsAddressRolesAndKeys()
    {
        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveRegisterTool(), Build(), new()
        {
            ["name"] = "Mall kiosk",
            ["locationId"] = "mall",
            ["currency"] = "usd",
            ["address"] = new Dictionary<string, object> { ["line1"] = "5 Mall Rd", ["city"] = "Shelbyville", ["country"] = "us" },
            ["roles"] = new[] { "Cashier" },
            ["keys"] = new[] { new Dictionary<string, object> { ["departmentId"] = "candy", ["presetAmount"] = 1.5m } },
        });

        // Assert
        var created = _registers.Single(register => register.Name == "Mall kiosk");

        Assert.Contains("\"created\":true", result, StringComparison.Ordinal);
        Assert.Equal("USD", created.Currency);
        Assert.Equal("US", created.Address.Country);
        Assert.Equal(["Cashier"], created.Roles);
        Assert.Equal(1.5m, Assert.Single(created.Keys).PresetAmount);
        Assert.True(created.IsEnabled);
        _session.Verify(session => session.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once());
    }

    [Fact]
    public async Task SaveRegister_ChangesARegister_KeepingWhatItIsNotGiven_AndReplacingTheKeys()
    {
        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveRegisterTool(), Build(), new()
        {
            ["registerId"] = "register-1",
            ["isEnabled"] = false,
            ["keys"] = Array.Empty<object>(),
        });

        // Assert
        var register = Assert.Single(_registers);

        Assert.Contains("was saved", result, StringComparison.Ordinal);
        Assert.False(register.IsEnabled);
        Assert.Empty(register.Keys);
        Assert.Equal(["Cashier"], register.Roles);
        Assert.Equal("1 Main St", register.Address.AddressLine1);
        Assert.Equal("downtown", register.LocationId);
    }

    [Theory]
    [InlineData("locationId", "nowhere", "store location")]
    [InlineData("currency", "DOLLARS", "three-letter currency")]
    [InlineData("roles", "Owner", "no role named Owner")]
    [InlineData("keys", "gone", "no longer exists")]
    [InlineData("keys", "candy:500", "can ring up")]
    public async Task SaveRegister_RefusesWhatThePageRefuses(string field, string value, string expected)
    {
        // Arrange
        var arguments = new Dictionary<string, object> { ["registerId"] = "register-1" };

        arguments[field] = field switch
        {
            "roles" => new[] { value },
            "keys" => new[] { new Dictionary<string, object> { ["departmentId"] = value.Split(':')[0], ["presetAmount"] = value.Contains(':') ? decimal.Parse(value.Split(':')[1], System.Globalization.CultureInfo.InvariantCulture) : null } },
            _ => value,
        };

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveRegisterTool(), Build(), arguments);

        // Assert
        Assert.StartsWith("Nothing was saved", result, StringComparison.Ordinal);
        Assert.Contains(expected, result, StringComparison.Ordinal);
        Assert.Equal("downtown", _registers[0].LocationId);
        _session.Verify(session => session.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never());
    }

    [Fact]
    public async Task SaveRegister_RefusesANewRegisterWithoutTheStoresAddress()
    {
        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveRegisterTool(), Build(), new() { ["name"] = "Pop-up", ["locationId"] = "mall" });

        // Assert
        Assert.Contains("street address, city and two-letter country", result, StringComparison.Ordinal);
        Assert.Single(_registers);
    }

    private ServiceProvider Build(bool signedIn = true, Func<Permission, object, bool> authorize = null)
    {
        var services = AgentToolTestContext.CreateServices(signedIn, authorize);
        var registers = new Mock<IRegisterStore>();

        registers.Setup(store => store.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(_registers.FirstOrDefault(register => register.ItemId == id)));
        registers.Setup(store => store.CreateAsync(It.IsAny<Register>(), It.IsAny<CancellationToken>()))
            .Callback((Register register, CancellationToken _) => _registers.Add(register))
            .Returns(ValueTask.CompletedTask);
        registers.Setup(store => store.UpdateAsync(It.IsAny<Register>(), It.IsAny<CancellationToken>())).Returns(ValueTask.CompletedTask);

        var departments = new Mock<IPosDepartmentStore>();
        departments.Setup(store => store.GetAllAsync(It.IsAny<CancellationToken>()))
            .Returns(() => ValueTask.FromResult<IReadOnlyCollection<PosDepartment>>([new PosDepartment { ItemId = "candy", Name = "Candy", MaximumAmount = 100m, IsEnabled = true }]));

        var locations = new Mock<IInventoryLocationService>();
        locations.Setup(service => service.GetLocationsAsync())
            .ReturnsAsync([new InventoryLocation { LocationId = "downtown", Name = "Downtown" }, new InventoryLocation { LocationId = "mall", Name = "Mall" }]);

        var roles = new Mock<IRoleService>();
        roles.Setup(service => service.GetRolesAsync())
            .ReturnsAsync(() => new[] { "Administrator", "Cashier", "Anonymous", "Authenticated" }.Select(name => Mock.Of<IRole>(role => role.RoleName == name)).ToList());

        services.AddLogging();
        services.AddLocalization();
        services.AddSingleton(registers.Object);
        services.AddSingleton(departments.Object);
        services.AddSingleton(locations.Object);
        services.AddSingleton(roles.Object);
        services.AddSingleton(_session.Object);
        services.AddSingleton<IClock>(new TestClock(new DateTime(2026, 12, 7, 0, 0, 0, DateTimeKind.Utc)));
        services.AddScoped<RegisterEditorRules>();

        return services.BuildServiceProvider();
    }
}
