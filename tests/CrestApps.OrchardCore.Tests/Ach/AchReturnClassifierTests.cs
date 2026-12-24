using CrestApps.OrchardCore.Ach;
using CrestApps.OrchardCore.Ach.Models;
using CrestApps.OrchardCore.Ach.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Ach;

/// <summary>
/// The return classifier's table, the return rates each code counts toward, trace numbers, and the library's
/// registration.
/// </summary>
public sealed class AchReturnClassifierTests
{
    private readonly AchReturnClassifier _classifier = new();

    [Theory]
    [InlineData("R01", AchReturnAction.Retry, 2, false)]
    [InlineData("R09", AchReturnAction.Retry, 2, false)]
    [InlineData("R02", AchReturnAction.AccountUnusable, 0, false)]
    [InlineData("R03", AchReturnAction.AccountUnusable, 0, false)]
    [InlineData("R04", AchReturnAction.AccountUnusable, 0, false)]
    [InlineData("R05", AchReturnAction.AuthorizationRevoked, 0, true)]
    [InlineData("R07", AchReturnAction.AuthorizationRevoked, 0, true)]
    [InlineData("R10", AchReturnAction.AuthorizationRevoked, 0, true)]
    [InlineData("R11", AchReturnAction.AuthorizationRevoked, 0, true)]
    [InlineData("R29", AchReturnAction.AuthorizationRevoked, 0, true)]
    [InlineData("R08", AchReturnAction.Other, 0, true)]
    [InlineData("R16", AchReturnAction.Other, 0, true)]
    [InlineData("R61", AchReturnAction.Other, 0, true)]
    public void Classify_FollowsTheReturnTable(string code, AchReturnAction action, int representments, bool review)
    {
        // Act
        var classification = _classifier.Classify(code);

        // Assert
        Assert.Equal(action, classification.Action);
        Assert.Equal(representments, classification.MaxRepresentments);
        Assert.Equal(review, classification.RequiresReview);
        Assert.True(classification.IsKnown);
    }

    [Theory]
    [InlineData("R05", true, false)]
    [InlineData("R51", true, false)]
    [InlineData("R02", false, true)]
    [InlineData("R04", false, true)]
    [InlineData("R01", false, false)]
    public void Classify_TellsTheReturnRateTheCodeCountsToward(string code, bool unauthorized, bool administrative)
    {
        // Act
        var classification = _classifier.Classify(code);

        // Assert
        Assert.Equal(unauthorized, classification.IsUnauthorized);
        Assert.Equal(administrative, classification.IsAdministrative);
    }

    [Theory]
    [InlineData("R67", AchReturnKind.Dishonored)]
    [InlineData("R64", AchReturnKind.Dishonored)]
    [InlineData("R74", AchReturnKind.Contested)]
    [InlineData("R79", AchReturnKind.Contested)]
    [InlineData("R17", AchReturnKind.Return)]
    [InlineData(null, AchReturnKind.Return)]
    public void Classify_TellsTheKindOfReturn(string code, AchReturnKind kind)
        => Assert.Equal(kind, _classifier.Classify(code).Kind);

    [Theory]
    [InlineData("r01")]
    [InlineData(" R01 ")]
    public void Classify_ReadsTheCodeInAnyCase(string code)
        => Assert.Equal(AchReturnAction.Retry, _classifier.Classify(code).Action);

    [Theory]
    [InlineData("R48")]
    [InlineData("X01")]
    [InlineData(null)]
    public void Classify_AnUnknownCode_IsOther_AndNotKnown(string code)
    {
        // Act
        var classification = _classifier.Classify(code);

        // Assert
        Assert.Equal(AchReturnAction.Other, classification.Action);
        Assert.False(classification.IsKnown);
        Assert.True(classification.RequiresReview);
    }

    [Fact]
    public void Classify_EveryCodeOutsideTheTable_GoesToReview_AndIsNeverRetried()
    {
        // Arrange: R00 to R99, less the codes the table gives an action.
        string[] table = ["R01", "R02", "R03", "R04", "R05", "R07", "R09", "R10", "R11", "R29"];
        var codes = Enumerable.Range(0, 100).Select(number => $"R{number:00}").Except(table).Concat(["", " ", "R1", "R011", "C01"]);

        // Act + Assert
        Assert.All(codes, code =>
        {
            var classification = _classifier.Classify(code);

            Assert.Equal(AchReturnAction.Other, classification.Action);
            Assert.True(classification.RequiresReview);
            Assert.Equal(0, classification.MaxRepresentments);
        });
    }

    [Fact]
    public void TraceNumbers_AreTheOriginatingBankAndASevenDigitSequence()
    {
        // Act
        var trace = AchTraceNumbers.Create(AchTraceNumbers.OriginatingDfiOf("021000021"), 42);

        // Assert
        Assert.Equal("021000020000042", trace);
        Assert.True(AchTraceNumbers.TryParse(trace, out var originatingDfi, out var sequence));
        Assert.Equal("02100002", originatingDfi);
        Assert.Equal(42, sequence);
        Assert.False(AchTraceNumbers.TryParse("12345", out _, out _));
        Assert.Throws<ArgumentException>(() => AchTraceNumbers.OriginatingDfiOf("1234"));
    }

    [Fact]
    public async Task AddAchCore_RegistersTheLibraryOnce()
    {
        // Arrange
        var services = new ServiceCollection();

        services.AddSingleton(RecipeRoundTrip.Localizer<ManualAchFileTransport>());
        services.AddAchCore();
        services.AddAchCore();

        // Act
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var transports = scope.ServiceProvider.GetServices<IAchFileTransport>().ToList();
        var transmission = await transports[0].SendAsync(new AchTransportOriginator(), new AchOutgoingFile { FileName = "ach.txt", Content = [] }, TestContext.Current.CancellationToken);

        // Assert
        Assert.IsType<AchFileWriter>(provider.GetRequiredService<IAchFileWriter>());
        Assert.IsType<AchFileReader>(provider.GetRequiredService<IAchFileReader>());
        Assert.IsType<AchReturnClassifier>(provider.GetRequiredService<IAchReturnClassifier>());
        Assert.IsType<FederalReserveBankingCalendar>(provider.GetRequiredService<IBankingCalendar>());
        Assert.Equal(ManualAchFileTransport.TransportName, Assert.Single(transports).Name);
        Assert.Equal(AchTransmissionStatus.AwaitingManualUpload, transmission.Status);
        Assert.True(transmission.Succeeded);
        Assert.Empty(await transports[0].ReceiveAsync(new AchTransportOriginator(), TestContext.Current.CancellationToken));
    }
}
