using CrestApps.OrchardCore.Consent.Core.Services;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.PhoneNumbers.Core.Services;
using CrestApps.OrchardCore.Tests.Architecture;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Modules;
using static CrestApps.OrchardCore.Tests.OutboundRules.OutboundRulesKit;

namespace CrestApps.OrchardCore.Tests.OutboundRules;

/// <summary>
/// Tests that what a rule asks, what was known and where a contact came from are told in words, never in keys.
/// </summary>
public sealed class OutboundRuleTextsTests
{
    [Fact]
    public void EveryRule_IsToldInWords()
    {
        // Arrange
        var names = CreateNames();
        var texts = new OutboundRuleTexts(names, new PassThroughStringLocalizer<OutboundRuleTexts>());

        // Assert
        Assert.All(RuleSet.Definitions, definition =>
        {
            Assert.NotEqual(definition.Family, names.DescribeFamily(definition.Family));
            Assert.NotEqual(definition.Jurisdiction, names.DescribePlace(definition.Jurisdiction));
            AssertWords(texts.DescribeScope(definition.AppliesTo));
            Assert.All(definition.Versions, version => AssertWords(texts.DescribeVersion(definition.Family, version)));
        });
    }

    [Fact]
    public async Task EveryFact_IsToldInWords()
    {
        // Arrange
        var clock = new Mock<ILocalClock>();
        clock.Setup(item => item.ConvertToLocalAsync(It.IsAny<DateTimeOffset>())).ReturnsAsync((DateTimeOffset value) => value);
        var texts = new OutboundFactTexts(CreateNames(), clock.Object, new PassThroughStringLocalizer<OutboundFactTexts>());

        // Act
        var lines = await texts.DescribeAsync(Facts("US-FL", "US-TX"));

        // Assert
        Assert.NotEmpty(lines);
        Assert.DoesNotContain(lines, line => line.Key == CrestApps.OrchardCore.OutboundRules.Facts.OutboundFactKeys.SiteRules);
        AssertWords(lines.Select(line => line.Label));
        Assert.All(lines, line => AssertWords(line.Lines));
    }

    [Fact]
    public void EverySource_SaysHowItIsCalled()
    {
        // Arrange: each module that contacts people registers how, and the page of the decisions names it.
        var registrations = Directory
            .EnumerateFiles(Path.Combine(ProjectReferenceRulesTests.FindRepositoryRoot(), "src"), "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .SelectMany(path => File.ReadAllText(path).Split(".AddOutboundSource(").Skip(1))
            .ToArray();

        // Assert
        Assert.NotEmpty(registrations);
        Assert.All(registrations, registration => Assert.Contains("DisplayName = ", registration[..registration.IndexOf("})", StringComparison.Ordinal)], StringComparison.Ordinal));
    }

    private static void AssertWords(IEnumerable<string> lines)
    {
        Assert.NotEmpty(lines);
        Assert.All(lines, line =>
        {
            Assert.False(string.IsNullOrWhiteSpace(line));
            Assert.DoesNotContain("CrestApps.", line, StringComparison.Ordinal);
            Assert.DoesNotContain('{', line);
            Assert.DoesNotContain("  ", line, StringComparison.Ordinal);
            Assert.DoesNotMatch("^[a-z-]+$", line);
        });
    }

    private static OutboundRuleNames CreateNames()
    {
        var factory = new Mock<IStringLocalizerFactory>();
        factory.Setup(item => item.Create(It.IsAny<Type>())).Returns(new PassThroughStringLocalizer<OutboundRuleTextsTests>());
        factory.Setup(item => item.Create(It.IsAny<string>(), It.IsAny<string>())).Returns(new PassThroughStringLocalizer<OutboundRuleTextsTests>());

        return new OutboundRuleNames(
            new EmbeddedOutboundRuleSetProvider(),
            new ConsentPurposeNames(new PassThroughStringLocalizer<ConsentPurposeNames>()),
            new DefaultPhoneNumberService(),
            factory.Object,
            Options.Create(new OutboundSourceOptions()),
            new PassThroughStringLocalizer<OutboundRuleNames>());
    }
}
