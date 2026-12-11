using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Agent.RecordTools;
using CrestApps.OrchardCore.Banking;
using CrestApps.OrchardCore.Banking.Drivers;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Agent.Records;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Modules.Reports.Designer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Moq;
using OrchardCore.DisplayManagement.Handlers;

namespace CrestApps.OrchardCore.Tests.Banking.AI;

/// <summary>
/// The <c>bankAccount</c> record kind saves through the bank account editor, as the page does: a change of name keeps
/// the stored numbers, the numbers are never shown or taken from the chat, and a status the account can't move to is
/// refused by the editor.
/// </summary>
public sealed class BankAccountRecordKindTests
{
    [Fact]
    public async Task OrdinarySave_CannotBypassApprovalWithAModelArgument()
    {
        var banking = new BankingTestContext();
        var account = await banking.CreateAsync("555512345678", name: "Operating");
        using var services = Build(banking);
        var result = await AgentToolTestContext.InvokeAsync(new SaveRecordTool(RecordToolHarness.Kinds(services)), services, new()
        {
            ["kind"] = AIToolsStartup.BankAccountKind,
            ["id"] = account.ItemId,
            ["approvalTool"] = true,
            ["values"] = JsonNode.Parse("""{ "Name": "Changed" }"""),
        });

        Assert.Contains(SaveRecordWithApprovalTool.ToolName, result, StringComparison.Ordinal);
        Assert.Equal("Operating", (await banking.Manager.FindByIdAsync(account.ItemId, TestContext.Current.CancellationToken)).Name);
    }

    [Fact]
    public async Task SaveRecord_RenamesAnAccount_AndKeepsItsNumbers()
    {
        // Arrange
        var banking = new BankingTestContext();
        var account = await banking.CreateAsync("555512345678", name: "Operating");
        using var services = Build(banking);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveRecordWithApprovalTool(RecordToolHarness.Kinds(services)), services, new()
        {
            ["kind"] = AIToolsStartup.BankAccountKind,
            ["id"] = account.ItemId,
            ["values"] = JsonNode.Parse("""{ "Name": "Payroll funding" }"""),
        });

        // Assert
        var stored = await banking.Manager.FindByIdAsync(account.ItemId, TestContext.Current.CancellationToken);

        Assert.True(AgentToolTestContext.ReadJson(result).GetProperty("saved").GetBoolean(), result);
        Assert.Equal("Payroll funding", stored.Name);
        Assert.True(BankAccountNumbers.HasNumbers(stored));
        Assert.Equal("5678", BankAccountNumbers.LastDigits(stored));
        Assert.DoesNotContain("555512345678", result, StringComparison.Ordinal);
        Assert.DoesNotContain(BankingTestContext.ValidRoutingNumber, result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SaveRecord_RefusesToTakeAnAccountNumber()
    {
        // Arrange
        var banking = new BankingTestContext();
        var account = await banking.CreateAsync("555512345678", name: "Operating");
        using var services = Build(banking);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveRecordWithApprovalTool(RecordToolHarness.Kinds(services)), services, new()
        {
            ["kind"] = AIToolsStartup.BankAccountKind,
            ["id"] = account.ItemId,
            ["values"] = JsonNode.Parse("""{ "AccountNumber": "999988887777" }"""),
        });

        // Assert
        var stored = await banking.Manager.FindByIdAsync(account.ItemId, TestContext.Current.CancellationToken);

        Assert.Equal("5678", BankAccountNumbers.LastDigits(stored));
        Assert.DoesNotContain("999988887777", result, StringComparison.Ordinal);
    }

    private static ServiceProvider Build(BankingTestContext banking)
    {
        var services = AgentToolTestContext.CreateServices();

        services.AddLogging();
        services.AddLocalization();
        services.AddMvcCore().AddDataAnnotations();
        services.AddEditorDisplayManagement();
        services.AddSingleton(typeof(IStringLocalizer<>), typeof(PassThroughStringLocalizer<>));
        services.AddSingleton<IBankAccountManager>(banking.Manager);
        services.AddSingleton<IBankAccountService>(banking.Service);
        services.AddSingleton(new Mock<IPartyDirectory>().Object);
        services.AddScoped<IDisplayDriver<BankAccount>, BankAccountDisplayDriver>();
        services.AddScoped<AIRecordScopeChanges>();

        new AIToolsStartup(new PassThroughStringLocalizer<AIToolsStartup>()).ConfigureServices(services);

        return services.BuildServiceProvider();
    }
}
