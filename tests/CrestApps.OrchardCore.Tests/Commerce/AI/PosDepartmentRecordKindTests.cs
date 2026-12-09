using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Agent.RecordTools;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.PointOfSale;
using CrestApps.OrchardCore.PointOfSale.Drivers;
using CrestApps.OrchardCore.PointOfSale.Models;
using CrestApps.OrchardCore.PointOfSale.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Agent.Records;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using PointOfSaleAIToolsStartup = CrestApps.OrchardCore.PointOfSale.AIToolsStartup;

namespace CrestApps.OrchardCore.Tests.Commerce.AI;

/// <summary>
/// Point of sale departments are a writable record kind under Manage registers: <c>saveRecord</c> replays the department
/// editor, which now lives on a display driver of the department itself and checks the department's rules as the page
/// does (a name, a number no other department has, a hex color, amounts more than zero, the least not above the most), a
/// new department's key comes after every other one, and <c>deleteRecord</c> removes a department as the page does. The
/// register kind stays read-only and names <c>saveRegister</c>.
/// </summary>
public sealed class PosDepartmentRecordKindTests
{
    private readonly List<PosDepartment> _departments =
    [
        new PosDepartment { ItemId = "candy", Name = "Candy", Number = "4", Position = 3, IsEnabled = true },
    ];

    [Fact]
    public void TheDepartmentKind_IsWritable_AndTheRegisterKindNamesSaveRegister()
    {
        // Arrange
        using var services = Build();

        // Act
        var kinds = RecordToolHarness.Kinds(services).Value.Kinds;

        // Assert
        Assert.True(kinds["posDepartment"].CanWrite);
        Assert.Equal(PosPermissions.ManageRegisters.Name, kinds["posDepartment"].Permission.Name);
        Assert.False(kinds["posRegister"].CanWrite);
        Assert.Equal("saveRegister", kinds["posRegister"].SaveToolName);
    }

    [Fact]
    public async Task SaveRecord_AddsADepartment_AfterTheOthers_WithTheEditorsNormalization()
    {
        // Arrange
        using var services = Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveRecordTool(RecordToolHarness.Kinds(services)), services, new()
        {
            ["kind"] = "posDepartment",
            ["values"] = JsonNode.Parse("""{ "Name": " Gift wrapping ", "Number": "7", "Color": "#2e7d32", "MinimumAmount": "1.005", "MaximumAmount": "25" }"""),
        });

        // Assert
        var created = _departments.Single(department => department.Name == "Gift wrapping");

        Assert.Contains("\"saved\":true", result);
        Assert.Equal("#2E7D32", created.Color);
        Assert.Equal(1.01m, created.MinimumAmount);
        Assert.Equal(25m, created.MaximumAmount);
        Assert.Equal(4, created.Position);
        Assert.True(created.IsEnabled);
        Assert.False(string.IsNullOrEmpty(created.ItemId));
    }

    [Theory]
    [InlineData("""{ "Name": "" }""", "Name the department")]
    [InlineData("""{ "Name": "Grocery", "Number": "4" }""", "Another department has the number 4")]
    [InlineData("""{ "Name": "Grocery", "Color": "green" }""", "hex color")]
    [InlineData("""{ "Name": "Grocery", "MinimumAmount": "50", "MaximumAmount": "10" }""", "can't be more than the most")]
    [InlineData("""{ "Name": "Grocery", "MinimumAmount": "-2" }""", "more than zero")]
    public async Task SaveRecord_RefusesWhatThePageRefuses(string values, string expected)
    {
        // Arrange
        using var services = Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveRecordTool(RecordToolHarness.Kinds(services)), services, new()
        {
            ["kind"] = "posDepartment",
            ["values"] = JsonNode.Parse(values),
        });

        // Assert
        Assert.DoesNotContain("\"saved\":true", result);
        Assert.Contains(expected, result, StringComparison.Ordinal);
        Assert.Single(_departments);
    }

    [Fact]
    public async Task SaveRecord_ChangesADepartment_KeepingItsOwnNumber()
    {
        // Arrange
        using var services = Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveRecordTool(RecordToolHarness.Kinds(services)), services, new()
        {
            ["kind"] = "posDepartment",
            ["id"] = "candy",
            ["values"] = JsonNode.Parse("""{ "Number": "4", "IsEnabled": false }"""),
        });

        // Assert
        var department = Assert.Single(_departments);

        Assert.Contains("\"saved\":true", result);
        Assert.False(department.IsEnabled);
        Assert.Equal("Candy", department.Name);
        Assert.Equal(3, department.Position);
    }

    [Fact]
    public async Task SaveRecord_WithoutManageRegisters_SavesNothing()
    {
        // Arrange
        using var services = Build((permission, _) => permission.Name != PosPermissions.ManageRegisters.Name);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveRecordTool(RecordToolHarness.Kinds(services)), services, new()
        {
            ["kind"] = "posDepartment",
            ["values"] = JsonNode.Parse("""{ "Name": "Grocery" }"""),
        });

        // Assert
        Assert.DoesNotContain("\"saved\":true", result);
        Assert.Single(_departments);
    }

    [Fact]
    public async Task DeleteRecord_RemovesTheDepartment()
    {
        // Arrange
        using var services = Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new DeleteRecordTool(RecordToolHarness.Kinds(services)), services, new()
        {
            ["kind"] = "posDepartment",
            ["ids"] = new[] { "candy" },
        });

        // Assert
        Assert.Contains("\"deleted\"", result);
        Assert.Empty(_departments);
    }

    private ServiceProvider Build(Func<global::OrchardCore.Security.Permissions.Permission, object, bool> authorize = null)
    {
        var services = AgentToolTestContext.CreateServices(authorize: authorize);
        var store = new Mock<IPosDepartmentStore>();

        store.Setup(departments => departments.GetAllAsync(It.IsAny<CancellationToken>()))
            .Returns(() => ValueTask.FromResult<IReadOnlyCollection<PosDepartment>>(_departments.ToList()));
        store.Setup(departments => departments.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(_departments.FirstOrDefault(department => department.ItemId == id)));
        store.Setup(departments => departments.CreateAsync(It.IsAny<PosDepartment>(), It.IsAny<CancellationToken>()))
            .Callback((PosDepartment department, CancellationToken _) => _departments.Add(department))
            .Returns(ValueTask.CompletedTask);
        store.Setup(departments => departments.UpdateAsync(It.IsAny<PosDepartment>(), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask);
        store.Setup(departments => departments.DeleteAsync(It.IsAny<PosDepartment>(), It.IsAny<CancellationToken>()))
            .Returns((PosDepartment department, CancellationToken _) => ValueTask.FromResult(_departments.Remove(department)));

        services.AddLogging();
        services.AddLocalization();
        services.AddMvcCore().AddDataAnnotations();
        services.AddEditorDisplayManagement();
        services.AddScoped<AIRecordScopeChanges>();
        services.AddSingleton(store.Object);
        services.AddSingleton(Mock.Of<IRegisterStore>());
        services.AddSingleton<IClock>(new TestClock(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)));
        services.AddScoped<PosDepartmentEditorRules>();
        services.AddScoped<IDisplayDriver<PosDepartment>, PosDepartmentEditDisplayDriver>();

        new PointOfSaleAIToolsStartup(new RecordTestLocalizer<PointOfSaleAIToolsStartup>()).ConfigureServices(services);

        return services.BuildServiceProvider();
    }
}
