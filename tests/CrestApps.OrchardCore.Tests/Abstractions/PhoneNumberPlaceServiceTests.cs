using CrestApps.OrchardCore.PhoneNumbers;
using CrestApps.OrchardCore.PhoneNumbers.Core.Services;

namespace CrestApps.OrchardCore.Tests.Abstractions;

/// <summary>
/// The places an area code belongs to.
/// </summary>
public sealed class PhoneNumberPlaceServiceTests
{
    private readonly DefaultPhoneNumberPlaceService _service = new(new DefaultPhoneNumberService());

    [Theory]
    [InlineData("+12125550101", "US-NY", "America/New_York")]
    [InlineData("+17865550101", "US-FL", "America/New_York")]
    [InlineData("+16895550101", "US-FL", "America/New_York")]
    [InlineData("+18505550101", "US-FL", "America/Chicago,America/New_York")]
    [InlineData("+14165550101", "CA-ON", "America/Toronto")]
    [InlineData("+17095550101", "CA-NL", "America/Halifax,America/St_Johns")]
    [InlineData("+17875550101", "US-PR", "America/Puerto_Rico")]
    public void AnAreaCode_GivesItsStateAndEveryZoneOfIt(string number, string place, string timeZoneIds)
    {
        // Act
        var places = _service.GetPlaces(PhoneNumber.FromE164(number));

        // Assert
        Assert.True(places.IsGeographic);
        Assert.Equal([place], places.Subdivisions);
        Assert.Equal(timeZoneIds, string.Join(',', places.TimeZoneIds.Order(StringComparer.Ordinal)));
    }

    [Theory]
    [InlineData("+18005550101")]
    [InlineData("+18885550101")]
    [InlineData("+19005550101")]
    public void ANumberOfNoPlace_GivesNone(string number)
    {
        // Act
        var places = _service.GetPlaces(PhoneNumber.FromE164(number));

        // Assert
        Assert.False(places.IsGeographic);
        Assert.Empty(places.Subdivisions);
    }

    [Fact]
    public void NoNumber_GivesNone()
    {
        // Act & Assert
        Assert.False(_service.GetPlaces(default).IsGeographic);
    }
}
