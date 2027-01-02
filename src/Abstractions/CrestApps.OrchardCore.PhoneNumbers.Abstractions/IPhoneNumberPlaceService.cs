namespace CrestApps.OrchardCore.PhoneNumbers;

/// <summary>
/// Says which places a telephone number can belong to, by its own digits. It says nothing about where its owner is: a
/// mobile number moves with them.
/// </summary>
public interface IPhoneNumberPlaceService
{
    /// <summary>
    /// Returns the places of a number. A number that belongs to no place, such as a toll-free one, has none.
    /// </summary>
    /// <param name="number">The number.</param>
    PhoneNumberPlaces GetPlaces(PhoneNumber number);
}
