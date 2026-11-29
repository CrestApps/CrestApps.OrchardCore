using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Tests.Core.Security;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.Tests.Surveys.Access;

public sealed class PasswordRuleAttemptTests
{
    [Fact]
    public async Task WrongPasswordsSentTogether_CheckNoMoreThanTheLimit()
    {
        // Arrange: a burst of wrong passwords that all pass the lockout check before any of them is counted.
        var rule = new PasswordRule(SecretAttemptLimiterTests.Create(new SlowReadDistributedCache()));
        var collector = Collector();
        var identity = new SurveyRespondentIdentity { IpAddress = "203.0.113.7" };

        // Act
        var decisions = await Task.WhenAll(Enumerable.Range(0, SecretAttemptLimiter.MaxFailures * 4).Select(_ => Task.Run(() => rule.CheckStartAsync(Context(collector, identity, "guess")), TestContext.Current.CancellationToken)));

        // Assert
        Assert.Equal(SecretAttemptLimiter.MaxFailures, decisions.Count(decision => decision.Error == SurveyErrorCode.PasswordInvalid));
        Assert.All(decisions.Where(decision => decision.Error != SurveyErrorCode.PasswordInvalid), decision => Assert.Equal(SurveyErrorCode.PasswordLockedOut, decision.Error));
    }

    [Fact]
    public async Task ARightPasswordAfterWrongOnes_ClearsTheCount()
    {
        // Arrange
        var rule = new PasswordRule(SecretAttemptLimiterTests.Create(Cache()));
        var collector = Collector();
        var identity = new SurveyRespondentIdentity { UserId = "user-1" };

        for (var i = 0; i < SecretAttemptLimiter.MaxFailures - 1; i++)
        {
            await rule.CheckStartAsync(Context(collector, identity, "guess"));
        }

        // Act
        var right = await rule.CheckStartAsync(Context(collector, identity, "open sesame"));
        var wrongAgain = await rule.CheckStartAsync(Context(collector, identity, "guess"));

        // Assert
        Assert.True(right.IsAllowed);
        Assert.Equal(SurveyErrorCode.PasswordInvalid, wrongAgain.Error);
    }

    [Theory]
    [InlineData("open sesame ")]
    [InlineData("open sesame\n")]
    [InlineData("\topen sesame\r\n")]
    public async Task APastedPasswordWithSpaceAroundIt_IsAccepted(string typed)
    {
        // Arrange: a quiz access code and a link's password are both saved trimmed.
        var rule = new PasswordRule(SecretAttemptLimiterTests.Create(Cache()));
        var collector = new SurveyCollector { ItemId = "collector" };
        SurveyCollectorManager.SetPassword(collector, " open sesame ");

        // Act
        var decision = await rule.CheckStartAsync(Context(collector, new SurveyRespondentIdentity { UserId = "user-1" }, typed));

        // Assert
        Assert.True(decision.IsAllowed);
    }

    [Fact]
    public async Task APasswordSavedWithSpaceAroundItBefore_StillOpensWithWhatWasSaved()
    {
        // Arrange: a link's password saved as typed, spaces and all, before passwords were trimmed.
        var rule = new PasswordRule(SecretAttemptLimiterTests.Create(Cache()));
        var collector = new SurveyCollector { ItemId = "collector" };
        collector.PasswordHash = PasswordRule.HashPassword(collector, " open sesame ");

        // Act
        var asSaved = await rule.CheckStartAsync(Context(collector, new SurveyRespondentIdentity { UserId = "user-1" }, " open sesame "));
        var spacesOnly = await rule.CheckStartAsync(Context(collector, new SurveyRespondentIdentity { UserId = "user-1" }, "   "));

        // Assert
        Assert.True(asSaved.IsAllowed);
        Assert.Equal(SurveyErrorCode.PasswordRequired, spacesOnly.Error);
    }

    [Fact]
    public void SetPassword_SpacesOnly_ClearsThePassword()
    {
        // Arrange
        var collector = new SurveyCollector { ItemId = "collector" };
        SurveyCollectorManager.SetPassword(collector, "open sesame");

        // Act
        SurveyCollectorManager.SetPassword(collector, "   ");

        // Assert
        Assert.Null(collector.PasswordHash);
    }

    private static SurveyCollector Collector()
    {
        var collector = new SurveyCollector { ItemId = "collector" };
        collector.PasswordHash = PasswordRule.HashPassword(collector, "open sesame");

        return collector;
    }

    private static SurveyAccessContext Context(SurveyCollector collector, SurveyRespondentIdentity identity, string password)
        => new()
        {
            Survey = new Survey(),
            Collector = collector,
            Identity = identity,
            Password = password,
        };

    private static MemoryDistributedCache Cache()
        => new(Options.Create(new MemoryDistributedCacheOptions()));
}
