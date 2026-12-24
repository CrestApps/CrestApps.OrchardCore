using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core.Handlers;
using CrestApps.OrchardCore.Core.Liquid;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Http;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.AI;

/// <summary>
/// Liquid with a filter that isn't available can't be rendered, so the model would get it with its braces. It is refused
/// when the profile is saved, by a page, the API, a recipe or a tool.
/// </summary>
public sealed class AIProfileLiquidHandlerTests
{
    [Theory]
    [InlineData("You help {{ User.UserName | upcase }}.", null, null, null)]
    [InlineData("You help {{ User.UserName | markdownify }}.", null, null, nameof(AIProfileMetadata.SystemMessage))]
    [InlineData(null, "Hi {{ User.UserName | markdownify }}!", null, nameof(AIProfileMetadata.InitialPrompt))]
    [InlineData(null, null, "Sum up {{ Session | markdownify }}", nameof(AIProfile.PromptTemplate))]
    public async Task AFilterThatIsntAvailable_IsNamedOnTheFieldThatHasIt(string instructions, string opening, string prompt, string field)
    {
        // Arrange
        var profile = new AIProfile { ItemId = "p1", Name = "support", Type = AIProfileType.TemplatePrompt, PromptTemplate = prompt };
        profile.Put(new AIProfileMetadata { SystemMessage = instructions, InitialPrompt = opening });
        var context = new ValidatingContext<AIProfile>(profile);

        // Act
        await Handler().ValidatingAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(field is null, context.Result.Succeeded);

        if (field is not null)
        {
            var error = Assert.Single(context.Result.Errors);
            Assert.Equal([field], error.MemberNames);
            Assert.Contains("markdownify", error.ErrorMessage, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task LockedInstructions_DontKeepTheRestOfTheProfileFromBeingSaved()
    {
        // Arrange
        var profile = new AIProfile { ItemId = "p1", Name = "support" };
        profile.Put(new AIProfileMetadata { SystemMessage = "{{ User | markdownify }}" });
        profile.AlterSettings<AIProfileSettings>(settings => settings.LockSystemMessage = true);
        var context = new ValidatingContext<AIProfile>(profile);

        // Act
        await Handler().ValidatingAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(context.Result.Succeeded);
    }

    /// <summary>
    /// Verifies that a filter is found wherever Liquid allows one.
    /// </summary>
    [Theory]
    [InlineData("{{ a | markdownify }}")]
    [InlineData("{{ a | upcase | markdownify }}")]
    [InlineData("{% assign b = a | markdownify %}{{ b }}")]
    [InlineData("{% if a %}{{ a | markdownify }}{% endif %}")]
    [InlineData("{% if a %}x{% else %}{{ a | markdownify }}{% endif %}")]
    [InlineData("{% unless a %}{{ a | markdownify }}{% endunless %}")]
    [InlineData("{% for i in a %}{{ i | markdownify }}{% endfor %}")]
    [InlineData("{% capture b %}{{ a | markdownify }}{% endcapture %}")]
    [InlineData("{% case a %}{% when 1 %}{{ a | markdownify }}{% endcase %}")]
    public void AFilterInAnyTag_IsFound(string source)
    {
        Assert.False(RestrictedLiquid.TryValidate(source, out var error), source);
        Assert.Contains("markdownify", error, StringComparison.Ordinal);
    }

    private static AIProfileLiquidHandler Handler()
        => new(new PassThroughStringLocalizer<AIProfileLiquidHandler>());

    /// <summary>
    /// The profiles made from a template take its instructions, so a template is held to the same filters however it is saved.
    /// </summary>
    [Theory]
    [InlineData("Help {{ User.UserName | markdownify }}.", false)]
    [InlineData("Help {{ User.UserName | upcase }}.", true)]
    [InlineData(null, true)]
    public async Task ATemplate_IsHeldToTheSameFilters(string instructions, bool valid)
    {
        // Arrange
        var template = new AIProfileTemplate { ItemId = "t1", Name = "support", DisplayText = "Support", Source = "Profile" };
        template.Put(new ProfileTemplateMetadata { SystemMessage = instructions });
        var handler = new AIProfileTemplateHandler(new HttpContextAccessor(), Mock.Of<INamedCatalog<AIProfileTemplate>>(), Mock.Of<IClock>(), new PassThroughStringLocalizer<AIProfileTemplateHandler>());
        var context = new ValidatingContext<AIProfileTemplate>(template);

        // Act
        await handler.ValidatingAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(!valid, context.Result.Errors.Any(error => error.MemberNames.Contains(nameof(ProfileTemplateMetadata.SystemMessage))));
    }
}
