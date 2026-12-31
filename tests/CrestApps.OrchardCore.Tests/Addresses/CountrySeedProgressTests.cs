using CrestApps.OrchardCore.Addresses;
using CrestApps.OrchardCore.Addresses.Services;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;

namespace CrestApps.OrchardCore.Tests.Addresses;

/// <summary>
/// The seed of the countries tries each one once before it waits longer and longer, so that a few countries that fail don't
/// hold up the others, and a handler that always fails is not called every minute.
/// </summary>
public sealed class CountrySeedProgressTests
{
    [Fact]
    public void Read_StepThatHasNotRun_HasEveryCountryLeft()
    {
        // Act
        var progress = CountrySeedProgress.Read(new ResumableStepContext());

        // Assert
        Assert.Equal(CountryProvider.GetCountries().Select(country => country.Code), progress.Remaining);
        Assert.Equal(0, progress.RunsToSkip);
    }

    [Fact]
    public void Fail_CountriesNotTriedYet_DoesNotWait()
    {
        // Arrange
        var progress = new CountrySeedProgress { Remaining = ["AF", "AL", "DZ"] };

        // Act and assert: each one is tried once, and then the waits begin.
        Assert.Equal([0, 0, 0, 1, 3, 7, 15, 31, 60, 60], Enumerable.Range(0, 10).Select(_ =>
        {
            progress.Fail(seededAny: false);

            return progress.RunsToSkip;
        }));
    }

    [Fact]
    public void Fail_AfterACountryWasSeeded_StartsOver()
    {
        // Arrange
        var progress = new CountrySeedProgress { Remaining = ["AF"], FailedRuns = 9 };

        // Act
        progress.Fail(seededAny: true);

        // Assert
        Assert.Equal(0, progress.RunsToSkip);
    }

    [Fact]
    public void Write_KeepsTheProgressInTheCursor()
    {
        // Arrange
        var context = new ResumableStepContext();

        // Act
        new CountrySeedProgress { Remaining = ["DE", "FR"], FailedRuns = 3, RunsToSkip = 1 }.Write(context);
        var progress = CountrySeedProgress.Read(context);

        // Assert
        Assert.Equal(["DE", "FR"], progress.Remaining);
        Assert.Equal(["FR", "DE"], progress.GetRemainingCountries().Select(country => country.Code));
        Assert.Equal(3, progress.FailedRuns);
        Assert.Equal(1, progress.RunsToSkip);
    }
}
