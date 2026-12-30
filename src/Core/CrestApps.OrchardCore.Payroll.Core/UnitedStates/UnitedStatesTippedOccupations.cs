using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>
/// The tipped occupations of the Treasury's list, whose codes a W-2's box 14b and a 1099-NEC's box 1c report with the
/// cash tips of a person: 71 occupations, and 000 for one that is not on the list, whose tips don't qualify.
/// </summary>
public sealed class UnitedStatesTippedOccupations
{
    /// <summary>The code of an occupation that is not on the list.</summary>
    public const string NonqualifyingCode = "000";

    /// <summary>The most codes a statement has.</summary>
    public const int MaximumCodes = 2;

    private UnitedStatesTippedOccupations()
    {
    }

    /// <summary>
    /// Gets the occupations by code.
    /// </summary>
    public static IReadOnlyList<(string Code, LocalizationSource Title)> All { get; } =
    [
        ("101", LocalizationSource.Create<UnitedStatesTippedOccupations>("Bartenders")),
        ("102", LocalizationSource.Create<UnitedStatesTippedOccupations>("Wait staff")),
        ("103", LocalizationSource.Create<UnitedStatesTippedOccupations>("Food or beverage servers, non-restaurant")),
        ("104", LocalizationSource.Create<UnitedStatesTippedOccupations>("Dining room and cafeteria attendants and bartender helpers")),
        ("105", LocalizationSource.Create<UnitedStatesTippedOccupations>("Chefs and cooks")),
        ("106", LocalizationSource.Create<UnitedStatesTippedOccupations>("Food preparation workers")),
        ("107", LocalizationSource.Create<UnitedStatesTippedOccupations>("Fast food and counter workers")),
        ("108", LocalizationSource.Create<UnitedStatesTippedOccupations>("Dishwashers")),
        ("109", LocalizationSource.Create<UnitedStatesTippedOccupations>("Host staff, restaurant, lounge, and coffee shop")),
        ("110", LocalizationSource.Create<UnitedStatesTippedOccupations>("Bakers")),
        ("201", LocalizationSource.Create<UnitedStatesTippedOccupations>("Gambling dealers")),
        ("202", LocalizationSource.Create<UnitedStatesTippedOccupations>("Gambling change persons and booth cashiers")),
        ("203", LocalizationSource.Create<UnitedStatesTippedOccupations>("Gambling cage workers")),
        ("204", LocalizationSource.Create<UnitedStatesTippedOccupations>("Gambling and sports book writers and runners")),
        ("205", LocalizationSource.Create<UnitedStatesTippedOccupations>("Dancers")),
        ("206", LocalizationSource.Create<UnitedStatesTippedOccupations>("Musicians and singers")),
        ("207", LocalizationSource.Create<UnitedStatesTippedOccupations>("Disc jockeys, except radio")),
        ("208", LocalizationSource.Create<UnitedStatesTippedOccupations>("Entertainers and performers")),
        ("209", LocalizationSource.Create<UnitedStatesTippedOccupations>("Digital content creators")),
        ("210", LocalizationSource.Create<UnitedStatesTippedOccupations>("Ushers, lobby attendants, and ticket takers")),
        ("211", LocalizationSource.Create<UnitedStatesTippedOccupations>("Locker room, coatroom, and dressing room attendants")),
        ("301", LocalizationSource.Create<UnitedStatesTippedOccupations>("Baggage porters and bellhops")),
        ("302", LocalizationSource.Create<UnitedStatesTippedOccupations>("Concierges")),
        ("303", LocalizationSource.Create<UnitedStatesTippedOccupations>("Hotel, motel, and resort desk clerks")),
        ("304", LocalizationSource.Create<UnitedStatesTippedOccupations>("Maids and housekeeping cleaners")),
        ("401", LocalizationSource.Create<UnitedStatesTippedOccupations>("Home maintenance and repair workers")),
        ("402", LocalizationSource.Create<UnitedStatesTippedOccupations>("Home landscaping and groundskeeping workers")),
        ("403", LocalizationSource.Create<UnitedStatesTippedOccupations>("Home electricians")),
        ("404", LocalizationSource.Create<UnitedStatesTippedOccupations>("Home plumbers")),
        ("405", LocalizationSource.Create<UnitedStatesTippedOccupations>("Home heating and air conditioning mechanics and installers")),
        ("406", LocalizationSource.Create<UnitedStatesTippedOccupations>("Home appliance installers and repairers")),
        ("407", LocalizationSource.Create<UnitedStatesTippedOccupations>("Home cleaning service workers")),
        ("408", LocalizationSource.Create<UnitedStatesTippedOccupations>("Locksmiths")),
        ("409", LocalizationSource.Create<UnitedStatesTippedOccupations>("Roadside assistance workers")),
        ("501", LocalizationSource.Create<UnitedStatesTippedOccupations>("Personal care and service workers")),
        ("502", LocalizationSource.Create<UnitedStatesTippedOccupations>("Private event planners")),
        ("503", LocalizationSource.Create<UnitedStatesTippedOccupations>("Private event and portrait photographers")),
        ("504", LocalizationSource.Create<UnitedStatesTippedOccupations>("Private event videographers")),
        ("505", LocalizationSource.Create<UnitedStatesTippedOccupations>("Event officiants")),
        ("506", LocalizationSource.Create<UnitedStatesTippedOccupations>("Pet and show animal caretakers")),
        ("507", LocalizationSource.Create<UnitedStatesTippedOccupations>("Tutors")),
        ("508", LocalizationSource.Create<UnitedStatesTippedOccupations>("Nannies and babysitters")),
        ("509", LocalizationSource.Create<UnitedStatesTippedOccupations>("Visual artists")),
        ("510", LocalizationSource.Create<UnitedStatesTippedOccupations>("Floral designers")),
        ("601", LocalizationSource.Create<UnitedStatesTippedOccupations>("Skincare specialists")),
        ("602", LocalizationSource.Create<UnitedStatesTippedOccupations>("Massage therapists")),
        ("603", LocalizationSource.Create<UnitedStatesTippedOccupations>("Barbers, hairdressers, hairstylists, and cosmetologists")),
        ("604", LocalizationSource.Create<UnitedStatesTippedOccupations>("Shampooers")),
        ("605", LocalizationSource.Create<UnitedStatesTippedOccupations>("Manicurists and pedicurists")),
        ("606", LocalizationSource.Create<UnitedStatesTippedOccupations>("Eyebrow and eyelash technicians")),
        ("607", LocalizationSource.Create<UnitedStatesTippedOccupations>("Makeup artists")),
        ("608", LocalizationSource.Create<UnitedStatesTippedOccupations>("Exercise trainers and group fitness instructors")),
        ("609", LocalizationSource.Create<UnitedStatesTippedOccupations>("Tattoo artists and piercers")),
        ("610", LocalizationSource.Create<UnitedStatesTippedOccupations>("Tailors")),
        ("611", LocalizationSource.Create<UnitedStatesTippedOccupations>("Shoe and leather workers and repairers")),
        ("701", LocalizationSource.Create<UnitedStatesTippedOccupations>("Golf caddies")),
        ("702", LocalizationSource.Create<UnitedStatesTippedOccupations>("Self-enrichment teachers")),
        ("703", LocalizationSource.Create<UnitedStatesTippedOccupations>("Recreational and tour pilots")),
        ("704", LocalizationSource.Create<UnitedStatesTippedOccupations>("Tour guides")),
        ("705", LocalizationSource.Create<UnitedStatesTippedOccupations>("Travel guides")),
        ("706", LocalizationSource.Create<UnitedStatesTippedOccupations>("Sports and recreation instructors")),
        ("801", LocalizationSource.Create<UnitedStatesTippedOccupations>("Parking and valet attendants")),
        ("802", LocalizationSource.Create<UnitedStatesTippedOccupations>("Taxi and rideshare drivers and chauffeurs")),
        ("803", LocalizationSource.Create<UnitedStatesTippedOccupations>("Shuttle drivers")),
        ("804", LocalizationSource.Create<UnitedStatesTippedOccupations>("Goods delivery people")),
        ("805", LocalizationSource.Create<UnitedStatesTippedOccupations>("Personal vehicle and equipment cleaners")),
        ("806", LocalizationSource.Create<UnitedStatesTippedOccupations>("Private and charter bus drivers")),
        ("807", LocalizationSource.Create<UnitedStatesTippedOccupations>("Water taxi operators and charter boat workers")),
        ("808", LocalizationSource.Create<UnitedStatesTippedOccupations>("Rickshaw, pedicab, and carriage drivers")),
        ("809", LocalizationSource.Create<UnitedStatesTippedOccupations>("Home movers")),
        ("810", LocalizationSource.Create<UnitedStatesTippedOccupations>("Gas pump attendant")),
        (NonqualifyingCode, LocalizationSource.Create<UnitedStatesTippedOccupations>("Not on the list: the tips don't qualify")),
    ];

    /// <summary>
    /// Gets whether a code has the shape of an occupation code: three digits.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <returns>Whether it has.</returns>
    public static bool IsCode(string code)
        => code is { Length: 3 } && code.All(char.IsAsciiDigit);
}
