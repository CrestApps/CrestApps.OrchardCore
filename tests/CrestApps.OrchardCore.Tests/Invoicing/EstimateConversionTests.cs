using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Invoicing;

/// <summary>
/// Conversion targets: accepting an estimate turns each section that names a target into its record,
/// once per section; converting again returns what was made; a target that makes nothing is recorded as failed and can
/// be tried again.
/// </summary>
public sealed class EstimateConversionTests
{
    private static readonly DateOnly _today = DateOnly.FromDateTime(InvoicingTestHarness.Now);

    [Fact]
    public async Task Accept_ConvertsTheNamedSection_Once()
    {
        // Arrange
        var target = new FakeTarget();
        await using var harness = await InvoicingTestHarness.CreateAsync(configureServices: services => services.AddScoped<IEstimateConversionTarget>(_ => target));
        var estimate = await SendAsync(harness);

        // Act
        var accepted = await EstimateQuoteTests.Kit.RunAsync(harness, commands => commands.AcceptAsync(estimate.ItemId, new EstimateAcceptanceRequest { Name = "Pat Doe", Today = _today }, TestContext.Current.CancellationToken));
        var again = await EstimateQuoteTests.Kit.RunAsync(harness, commands => commands.ConvertSectionAsync(estimate.ItemId, "services", null, TestContext.Current.CancellationToken));
        var stored = await harness.InScopeAsync(services => services.GetRequiredService<IEstimateStore>().FindByIdAsync(estimate.ItemId, TestContext.Current.CancellationToken).AsTask());

        // Assert
        Assert.True(accepted.Succeeded, string.Join(" ", accepted.Errors));
        Assert.True(again.AlreadyDone);
        Assert.Equal(1, target.Calls);
        var conversion = Assert.Single(stored.Conversions);
        Assert.Equal(("services", FakeTarget.TargetName, "Fake:1", EstimateConversionStatus.Done), (conversion.SectionId, conversion.Target, conversion.TargetRef, conversion.Status));
        Assert.Equal(["ws", "backup"], target.LinesSeen);
    }

    [Fact]
    public async Task ATargetThatMakesNothing_IsRecordedAsFailed_AndTriedAgain()
    {
        // Arrange: the target makes nothing the first time.
        var target = new FakeTarget { FailFirst = true };
        await using var harness = await InvoicingTestHarness.CreateAsync(configureServices: services => services.AddScoped<IEstimateConversionTarget>(_ => target));
        var estimate = await SendAsync(harness);
        await EstimateQuoteTests.Kit.RunAsync(harness, commands => commands.AcceptAsync(estimate.ItemId, new EstimateAcceptanceRequest { Name = "Pat Doe", Today = _today }, TestContext.Current.CancellationToken));

        // Act
        var retried = await EstimateQuoteTests.Kit.RunAsync(harness, commands => commands.ConvertSectionAsync(estimate.ItemId, "services", FakeTarget.TargetName, TestContext.Current.CancellationToken));
        var oneTime = await EstimateQuoteTests.Kit.RunAsync(harness, commands => commands.ConvertSectionAsync(estimate.ItemId, EstimateSections.MainSectionId, FakeTarget.TargetName, TestContext.Current.CancellationToken));
        var leftOut = await EstimateQuoteTests.Kit.RunAsync(harness, commands => commands.ConvertSectionAsync(estimate.ItemId, "extras", FakeTarget.TargetName, TestContext.Current.CancellationToken));
        var unknown = await EstimateQuoteTests.Kit.RunAsync(harness, commands => commands.ConvertSectionAsync(estimate.ItemId, "nowhere", FakeTarget.TargetName, TestContext.Current.CancellationToken));

        // Assert: one the target can't convert is recorded as failed, and one the customer left
        // out, or the estimate doesn't have, is refused.
        Assert.True(retried.Succeeded, string.Join(" ", retried.Errors));
        Assert.Equal((EstimateConversionStatus.Done, 2, "Fake:2"), (retried.Conversion.Status, retried.Conversion.Attempts, retried.Conversion.TargetRef));
        Assert.Equal((EstimateConversionStatus.Failed, null), (oneTime.Conversion.Status, oneTime.Conversion.TargetRef));
        Assert.False(leftOut.Succeeded);
        Assert.False(unknown.Succeeded);
        Assert.Equal(2, target.Calls);
        Assert.False(leftOut.Succeeded);
    }

    [Fact]
    public async Task ATargetThatSaysWhyItMadeNothing_IsRecordedWithItsReason()
    {
        // Arrange: the target makes nothing and says why.
        var target = new FakeTarget { FailFirst = true, Refusal = "Cable is out of stock." };
        await using var harness = await InvoicingTestHarness.CreateAsync(configureServices: services => services.AddScoped<IEstimateConversionTarget>(_ => target));
        var estimate = await SendAsync(harness);

        // Act
        var accepted = await EstimateQuoteTests.Kit.RunAsync(harness, commands => commands.AcceptAsync(estimate.ItemId, new EstimateAcceptanceRequest { Name = "Pat Doe", Today = _today }, TestContext.Current.CancellationToken));
        var stored = await harness.InScopeAsync(services => services.GetRequiredService<IEstimateStore>().FindByIdAsync(estimate.ItemId, TestContext.Current.CancellationToken).AsTask());

        // Assert: the page and the history show the target's reason, not the general message.
        Assert.True(accepted.Succeeded, string.Join(" ", accepted.Errors));
        var conversion = Assert.Single(stored.Conversions);
        Assert.Equal((EstimateConversionStatus.Failed, "Cable is out of stock."), (conversion.Status, conversion.Error));
        Assert.Contains(stored.History, entry => entry.Message?.Contains("Cable is out of stock.", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task ASentEstimate_IsNotConverted()
    {
        // Arrange
        var target = new FakeTarget();
        await using var harness = await InvoicingTestHarness.CreateAsync(configureServices: services => services.AddScoped<IEstimateConversionTarget>(_ => target));
        var estimate = await SendAsync(harness);

        // Act
        var converted = await EstimateQuoteTests.Kit.RunAsync(harness, commands => commands.ConvertSectionAsync(estimate.ItemId, "services", FakeTarget.TargetName, TestContext.Current.CancellationToken));

        // Assert
        Assert.False(converted.Succeeded);
        Assert.Equal(0, target.Calls);
    }

    private static async Task<Estimate> SendAsync(InvoicingTestHarness harness)
    {
        var quote = EstimateQuoteTests.Kit.Quote();
        quote.Lines.Single(line => line.Id == "services").EstimateOptions.ConversionTarget = FakeTarget.TargetName;

        var estimate = await EstimateQuoteTests.Kit.CreateAsync(harness, quote);
        var sent = await EstimateQuoteTests.Kit.RunAsync(harness, commands => commands.SendAsync(estimate.ItemId, TestContext.Current.CancellationToken));

        Assert.True(sent.Succeeded, string.Join(" ", sent.Errors));

        return sent.Estimate;
    }

    private sealed class FakeTarget : IEstimateConversionTarget
    {
        public const string TargetName = "Fake";

        public int Calls { get; private set; }

        public bool FailFirst { get; init; }

        public List<string> LinesSeen { get; } = [];

        public string Refusal { get; init; }

        public string Name => TargetName;

        public bool CanConvert(Estimate estimate, EstimateSection section)
            => section.IncludedLines.Any(EstimateSections.IsRecurring);

        public Task<string> ConvertAsync(Estimate estimate, EstimateSection section, CancellationToken cancellationToken = default)
        {
            Calls++;
            LinesSeen.Clear();
            LinesSeen.AddRange(section.IncludedLines.Select(line => line.Id));

            return Task.FromResult(FailFirst && Calls == 1 ? null : $"Fake:{Calls}");
        }

        public string ExplainRefusal(Estimate estimate, EstimateSection section)
            => Refusal;
    }
}
