using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;

namespace CrestApps.OrchardCore.Tests.Staff;

/// <summary>
/// Pins the core field rules the staff editor moved into <see cref="StaffMemberEditorRules"/>: the user account is linked
/// once, a linked person's name and e-mail come from the account, a new home base drops the old coordinates, and only the
/// offered capabilities change.
/// </summary>
public sealed class StaffMemberEditorRulesTests
{
    /// <summary>
    /// A staff member without an account is linked to the posted one, trimmed; a blank one leaves it unlinked.
    /// </summary>
    [Fact]
    public void LinkUser_WithoutAnAccount_LinksThePostedOne()
    {
        // Arrange
        var linked = new StaffMember();
        var blank = new StaffMember();

        // Act
        StaffMemberEditorRules.LinkUser(linked, " user-1 ");
        StaffMemberEditorRules.LinkUser(blank, "  ");

        // Assert
        Assert.Equal("user-1", linked.UserId);
        Assert.Null(blank.UserId);
    }

    /// <summary>
    /// A staff member keeps the account it was linked to, whatever is posted.
    /// </summary>
    [Fact]
    public void LinkUser_AlreadyLinked_KeepsTheAccount()
    {
        // Arrange
        var staff = new StaffMember { UserId = "user-1" };

        // Act
        StaffMemberEditorRules.LinkUser(staff, "user-2");
        StaffMemberEditorRules.LinkUser(staff, null);

        // Assert
        Assert.Equal("user-1", staff.UserId);
    }

    /// <summary>
    /// A person without an account takes the posted name and e-mail as typed; a linked person keeps theirs.
    /// </summary>
    [Fact]
    public void SetNameAndEmail_OnlyWithoutAnAccount()
    {
        // Arrange
        var unlinked = new StaffMember { DisplayName = "Old", Email = "old@example.com" };
        var linked = new StaffMember { UserId = "user-1", DisplayName = "From account", Email = "account@example.com" };

        // Act
        StaffMemberEditorRules.SetNameAndEmail(unlinked, " Ada ", "ada@example.com");
        StaffMemberEditorRules.SetNameAndEmail(linked, "Typed", "typed@example.com");

        // Assert
        Assert.Equal((" Ada ", "ada@example.com"), (unlinked.DisplayName, unlinked.Email));
        Assert.Equal(("From account", "account@example.com"), (linked.DisplayName, linked.Email));
    }

    /// <summary>
    /// The same address keeps its coordinates, a new address drops them, and a blank one removes the home base.
    /// </summary>
    [Fact]
    public void SetHomeBase_NewAddressDropsTheCoordinates()
    {
        // Arrange
        var same = new StaffMember { HomeBase = new StaffLocation { Address = "1 Main St", Latitude = 42.3, Longitude = -71.1 } };
        var moved = new StaffMember { HomeBase = new StaffLocation { Address = "1 Main St", Latitude = 42.3, Longitude = -71.1 } };
        var cleared = new StaffMember { HomeBase = new StaffLocation { Address = "1 Main St" } };
        var added = new StaffMember();

        // Act
        StaffMemberEditorRules.SetHomeBase(same, " 1 Main St ");
        StaffMemberEditorRules.SetHomeBase(moved, "2 High St");
        StaffMemberEditorRules.SetHomeBase(cleared, " ");
        StaffMemberEditorRules.SetHomeBase(added, "3 Elm St");

        // Assert
        Assert.Equal(("1 Main St", 42.3, -71.1), (same.HomeBase.Address, same.HomeBase.Latitude, same.HomeBase.Longitude));
        Assert.Equal(("2 High St", null, null), (moved.HomeBase.Address, moved.HomeBase.Latitude, moved.HomeBase.Longitude));
        Assert.Null(cleared.HomeBase);
        Assert.Equal("3 Elm St", added.HomeBase.Address);
        Assert.Null(added.HomeBase.Latitude);
    }

    /// <summary>
    /// The offered capabilities are replaced by the chosen ones; one a module set and doesn't offer stays, and a chosen
    /// one that isn't offered is ignored.
    /// </summary>
    [Fact]
    public void SetCapabilities_ChangesOnlyTheOfferedOnes()
    {
        // Arrange
        var staff = new StaffMember { Capabilities = ["Forklift", "Hidden", "FirstAid"] };
        var offered = new HashSet<string>(["Forklift", "FirstAid", "Driving"], StringComparer.OrdinalIgnoreCase);

        // Act
        StaffMemberEditorRules.SetCapabilities(staff, offered, ["driving", "Driving", "Unoffered"]);

        // Assert
        Assert.Equal(["Hidden", "driving"], staff.Capabilities);
    }

    /// <summary>
    /// Choosing nothing turns every offered capability off.
    /// </summary>
    [Fact]
    public void SetCapabilities_NothingChosen_RemovesTheOfferedOnes()
    {
        // Arrange
        var staff = new StaffMember { Capabilities = ["Forklift", "Hidden"] };
        var offered = new HashSet<string>(["Forklift"], StringComparer.OrdinalIgnoreCase);

        // Act
        StaffMemberEditorRules.SetCapabilities(staff, offered, null);

        // Assert
        Assert.Equal(["Hidden"], staff.Capabilities);
    }
}
