using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Addresses.Core.Editing;
using CrestApps.OrchardCore.Addresses.Models;

namespace CrestApps.OrchardCore.Tests.Modules.Accounts;

/// <summary>
/// The account locations editor saves through <see cref="AccountLocationRules"/>. These tests pin what the editor did
/// before the rules moved there: a location is addressed to the account, a new one starts in the first location's
/// country, the second billing location is refused, and a saved location keeps its id and is named after its city when
/// it has no name.
/// </summary>
public sealed class AccountLocationRulesTests
{
    /// <summary>
    /// The address editor of a location hides the recipient and the company, and starts in the first given country.
    /// </summary>
    [Fact]
    public void EditorOptions_HidesTheRecipientAndTheCompany_AndStartsInTheFirstGivenCountry()
    {
        // Act
        var options = AccountLocationRules.EditorOptions([null, " ", "CA", "US"]);

        // Assert
        Assert.False(options.ShowName);
        Assert.False(options.ShowCompany);
        Assert.Equal("CA", options.DefaultCountry);
    }

    /// <summary>
    /// An account with no location yet has no default country.
    /// </summary>
    [Fact]
    public void EditorOptions_WithoutCountries_HasNoDefaultCountry()
    {
        // Act
        var options = AccountLocationRules.EditorOptions(null);

        // Assert
        Assert.Null(options.DefaultCountry);
    }

    /// <summary>
    /// A location's address goes to the account: the recipient typed is dropped and the account is the company.
    /// </summary>
    [Fact]
    public void AddressToAccount_DropsTheRecipient_AndMakesTheAccountTheCompany()
    {
        // Arrange
        var address = new AddressEditorViewModel { Name = "Jane Doe", Company = "Someone else", City = "Toronto" };

        // Act
        AccountLocationRules.AddressToAccount(address, "Acme");

        // Assert
        Assert.Null(address.Name);
        Assert.Equal("Acme", address.Company);
        Assert.Equal("Toronto", address.City);
    }

    /// <summary>
    /// Only a location marked as billing while another one already is breaks the one-billing-location rule.
    /// </summary>
    [Theory]
    [InlineData(false, 0, false)]
    [InlineData(false, 2, false)]
    [InlineData(true, 0, false)]
    [InlineData(true, 1, true)]
    [InlineData(true, 3, true)]
    public void IsExtraBillingLocation_RefusesOnlyASecondBillingLocation(bool isBilling, int otherBillingLocations, bool expected)
    {
        // Act
        var refused = AccountLocationRules.IsExtraBillingLocation(isBilling, otherBillingLocations);

        // Assert
        Assert.Equal(expected, refused);
    }

    /// <summary>
    /// Counted the way the editor counts its rows, every billing row after the first is refused, as on main, where the
    /// editor refused a row when <c>row.IsBilling &amp;&amp; ++billingCount &gt; 1</c>.
    /// </summary>
    [Fact]
    public void IsExtraBillingLocation_CountedRowByRow_RefusesEveryBillingRowAfterTheFirst()
    {
        // Arrange
        bool[] rows = [false, true, false, true, true];
        var refused = new List<int>();
        var billingCount = 0;

        // Act
        for (var i = 0; i < rows.Length; i++)
        {
            if (AccountLocationRules.IsExtraBillingLocation(rows[i], billingCount))
            {
                refused.Add(i);
            }

            if (rows[i])
            {
                billingCount++;
            }
        }

        // Assert
        Assert.Equal([3, 4], refused);
    }

    /// <summary>
    /// A saved location keeps its id, its trimmed name, its checked address and its billing flag.
    /// </summary>
    [Fact]
    public void CreateLocation_KeepsTheIdOfASavedLocation_AndItsTrimmedName()
    {
        // Arrange
        var address = new Address { City = "Toronto", Country = "CA" };

        // Act
        var location = AccountLocationRules.CreateLocation("location-1", "  Head office  ", address, isBilling: true);

        // Assert
        Assert.Equal("location-1", location.LocationId);
        Assert.Equal("Head office", location.Name);
        Assert.Same(address, location.Address);
        Assert.True(location.IsBilling);
    }

    /// <summary>
    /// A new location gets a new id, and a location with no name is named after its city.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void CreateLocation_ForANewLocationWithoutAName_GetsAnIdAndTheCityAsItsName(string name)
    {
        // Arrange
        var address = new Address { City = "Montreal" };

        // Act
        var location = AccountLocationRules.CreateLocation(null, name, address, isBilling: false);

        // Assert
        Assert.False(string.IsNullOrEmpty(location.LocationId));
        Assert.Equal("Montreal", location.Name);
        Assert.False(location.IsBilling);
    }
}
