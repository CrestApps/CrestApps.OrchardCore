using CrestApps.OrchardCore.Payroll.Core;
using CrestApps.OrchardCore.Payroll.Core.Canada;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// The parts of a name that agencies' files ask for.
/// </summary>
public sealed class PersonNamesTests
{
    [Theory]
    [InlineData("John Smith", "John", null, "Smith", null)]
    [InlineData("Ann  Marie Park ", "Ann", "Marie", "Park", null)]
    [InlineData("John Smith Jr.", "John", null, "Smith", "Jr")]
    [InlineData("John Q. Smith, III", "John", "Q.", "Smith", "III")]
    [InlineData("Maria de la Cruz", "Maria", null, "de la Cruz", null)]
    [InlineData("Jan Pieter van den Berg Sr", "Jan", "Pieter", "van den Berg", "Sr")]
    [InlineData("Amy St. James", "Amy", null, "St. James", null)]
    [InlineData("Van Morrison", "Van", null, "Morrison", null)]
    [InlineData("John Smith Jr. PhD", "John", null, "Smith", "Jr")]
    [InlineData("John Smith, Sr., MD", "John", null, "Smith", "Sr")]
    [InlineData("Ann Park, PhD", "Ann", null, "Park", null)]
    [InlineData("Hung Van Nguyen", "Hung", "Van", "Nguyen", null)]
    [InlineData("HUNG VAN NGUYEN", "HUNG", "VAN", "NGUYEN", null)]
    [InlineData("Hung Van Vuong", "Hung", "Van", "Vuong", null)]
    [InlineData("Hung Van Nguy\u1ec5n", "Hung", "Van", "Nguy\u1ec5n", null)]
    [InlineData("Nam Van \u0110\u1eb7ng", "Nam", "Van", "\u0110\u1eb7ng", null)]
    [InlineData("Martin Van Buren", "Martin", null, "Van Buren", null)]
    [InlineData("DICK VAN DYKE", "DICK", null, "VAN DYKE", null)]
    [InlineData("John Smith 3rd", "John", null, "Smith", "III")]
    [InlineData("Dick van Dyke", "Dick", null, "van Dyke", null)]
    [InlineData("Eva Van Den Berg", "Eva", null, "Van Den Berg", null)]
    [InlineData("Lee Jr", "Lee", null, "Jr", null)]
    [InlineData("Cher", null, null, "Cher", null)]
    [InlineData(" ", null, null, null, null)]
    [InlineData(null, null, null, null, null)]
    public void AName_IsSplitByItsSurname(string name, string first, string middle, string last, string suffix)
        => Assert.Equal((first, middle, last, suffix), PersonNames.Split(name));

    [Fact]
    public void ASlipsGivenNames_AreEverythingBeforeTheSurname()
    {
        Assert.Equal(("Jan Pieter", "van den Berg"), CanadaFilingSums.Names("Jan Pieter van den Berg"));
        Assert.Equal((null, "Cher"), CanadaFilingSums.Names("Cher"));
    }
}
