using System.Text.Json;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.ExchangeRates.AI;
using CrestApps.OrchardCore.ExchangeRates.Core;
using CrestApps.OrchardCore.ExchangeRates.Models;
using CrestApps.OrchardCore.ExchangeRates.Services;
using CrestApps.OrchardCore.Taxation;
using CrestApps.OrchardCore.Taxation.AI;
using CrestApps.OrchardCore.Taxation.Core;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using static CrestApps.OrchardCore.Tests.Taxation.AI.TaxationToolTestContext;

namespace CrestApps.OrchardCore.Tests.Taxation.AI;

/// <summary>
/// checkTaxFormFormula checks a stored form's field formula, or one to try, as the tax form editor's Check button does,
/// with Manage tax forms; getExchangeRate gives the rate invoices use, with Manage exchange rates; and the exchange rate
/// kind is written through its page's editor.
/// </summary>
public sealed class TaxFormAndExchangeRateToolsTests
{
    [Fact]
    public async Task CheckTaxFormFormula_ChecksTheStoredFormula_AndSaysWhatIsWrongWithABrokenOne()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        var form = await harness.RunAsync(async services => await services.GetRequiredService<ITaxFormManager>().FindByNameAsync(TaxationConstants.GenericTaxReturnFormName), commit: false);
        var field = form.Fields.First(candidate => !string.IsNullOrWhiteSpace(candidate.Formula));

        // Act
        var denied = await InvokeAsync(harness, new CheckTaxFormFormulaTool(), new() { ["form"] = form.Name, ["field"] = field.Number }, Caller(TaxationPermissions.ManageTaxation.Name));
        var stored = await InvokeAsync(harness, new CheckTaxFormFormulaTool(), new() { ["form"] = form.Name, ["field"] = field.Number, ["level"] = field.Level.ToString() }, Caller(TaxationPermissions.ManageTaxForms.Name));
        var broken = await InvokeAsync(harness, new CheckTaxFormFormulaTool(), new() { ["form"] = form.ItemId, ["field"] = field.Number, ["level"] = field.Level.ToString(), ["formula"] = "(1 +" }, Caller(TaxationPermissions.ManageTaxForms.Name));

        // Assert
        Assert.Equal(TaxationAIToolBase.NotAllowedMessage, denied);
        Assert.True(JsonElement.Parse(stored).GetProperty("works").GetBoolean());
        Assert.False(JsonElement.Parse(broken).GetProperty("works").GetBoolean());
        Assert.False(string.IsNullOrWhiteSpace(JsonElement.Parse(broken).GetProperty("message").GetString()));
    }

    [Fact]
    public async Task GetExchangeRate_GivesTheRateInvoicesUse_ToTheReportingCurrency()
    {
        // Arrange
        var rates = new Mock<IExchangeRateService>();
        rates.Setup(service => service.GetBaseCurrencyAsync(It.IsAny<CancellationToken>())).ReturnsAsync("USD");
        rates.Setup(service => service.GetRateAsync("EUR", "USD", new DateOnly(2026, 11, 2), It.IsAny<CancellationToken>())).ReturnsAsync(new ExchangeRateQuote(1.08m, new DateOnly(2026, 10, 30), "manual"));

        var services = AgentToolTestContext.CreateServices();
        services.AddSingleton(rates.Object);
        await using var provider = services.BuildServiceProvider();

        var deniedServices = AgentToolTestContext.CreateServices(authorize: (permission, _) => permission.Name != ExchangeRatesPermissions.ManageExchangeRates.Name);
        deniedServices.AddSingleton(rates.Object);
        await using var denied = deniedServices.BuildServiceProvider();

        // Act
        var answer = await AgentToolTestContext.InvokeAsync(new GetExchangeRateTool(), provider, new() { ["currency"] = "eur", ["date"] = "2026-11-02" });
        var refused = await AgentToolTestContext.InvokeAsync(new GetExchangeRateTool(), denied, new() { ["currency"] = "EUR" });

        // Assert
        var json = JsonElement.Parse(answer);

        Assert.Equal((1.08m, "USD", "2026-10-30"), (json.GetProperty("rate").GetDecimal(), json.GetProperty("baseCurrency").GetString(), json.GetProperty("rateDate").GetString()));
        Assert.Equal(GetExchangeRateTool.NotAllowedMessage, refused);
    }

    [Fact]
    public void ExchangeRatesStartup_RegistersTheTool_AndAWritableKind()
    {
        // Act
        var services = new ServiceCollection();
        new ExchangeRatesAIToolsStartup(new PassThroughStringLocalizer<ExchangeRatesAIToolsStartup>()).ConfigureServices(services);
        using var provider = services.BuildServiceProvider();
        var tool = provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools[GetExchangeRateTool.TheName];
        var kind = provider.GetRequiredService<IOptions<AIRecordKindOptions>>().Value.Kinds[ExchangeRatesAIToolsStartup.KindName];

        // Assert
        Assert.False(tool.RequiresApproval);
        Assert.True(tool.IsSelectable());
        Assert.True(kind.CanWrite);
        Assert.Equal(typeof(ExchangeRate), kind.RecordType);
        Assert.Equal(ExchangeRatesPermissions.ManageExchangeRates.Name, kind.Permission.Name);
    }
}
