using System.Text.Json;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Drivers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tests.Subscriptions;

public sealed class SubscriptionBillingEditorTests
{
    [Fact]
    public void PatchPreservesOmittedBillingAndUnrelatedFieldsUntilApplied()
    {
        using var services = new ServiceCollection().AddLogging().AddLocalization().BuildServiceProvider();
        var editor = new SubscriptionBillingEditor(services.GetRequiredService<IStringLocalizer<SubscriptionPartDisplayDriver>>());
        var item = new ContentItem();
        item.Alter<SubscriptionPart>(part =>
        {
            part.BillingDuration = 3;
            part.TrialDays = 7;
            part.Sort = 5;
        });

        var (apply, error) = editor.Prepare(item, JsonElement.Parse("""{"trialDays":null,"durationType":"month"}"""));

        Assert.Null(error);
        Assert.Equal(7, item.GetOrCreate<SubscriptionPart>().TrialDays);
        apply(item);
        var saved = item.GetOrCreate<SubscriptionPart>();
        Assert.Null(saved.TrialDays);
        Assert.Equal(3, saved.BillingDuration);
        Assert.Equal(5, saved.Sort);
        Assert.Equal("Month", saved.DurationType.ToString());
    }

    [Theory]
    [InlineData("""{"initialAmount":12}""")]
    [InlineData("""{"billingDuration":0}""")]
    [InlineData("""{"trialDays":-1}""")]
    [InlineData("""{"durationType":"123"}""")]
    [InlineData("""{"sort":7}""")]
    public void InvalidBillingDoesNotProduceAnEdit(string json)
    {
        using var services = new ServiceCollection().AddLogging().AddLocalization().BuildServiceProvider();
        var editor = new SubscriptionBillingEditor(services.GetRequiredService<IStringLocalizer<SubscriptionPartDisplayDriver>>());

        var (apply, error) = editor.Prepare(new ContentItem(), JsonElement.Parse(json));

        Assert.Null(apply);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }
}
