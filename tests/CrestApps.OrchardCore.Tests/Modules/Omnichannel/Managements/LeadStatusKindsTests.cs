using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Managements.Services;
using CrestApps.OrchardCore.Omnichannel.Managements.ViewModels;

namespace CrestApps.OrchardCore.Tests.Modules.Omnichannel.Managements;

/// <summary>
/// The lead status editor's kind rule, which moved from <c>LeadStatusDisplayDriver</c> into
/// <see cref="LeadStatusKinds"/>. These pin what the editor did before the move: the kind sets the converted and closed
/// flags; the default box counts only for an open status; and the contacted box counts only for an open status that is
/// not the default.
/// </summary>
public sealed class LeadStatusKindsTests
{
    /// <summary>
    /// An open status may be the default; a default status is never the contacted one.
    /// </summary>
    [Fact]
    public void Apply_WhenAnOpenStatusIsTheDefault_KeepsTheDefaultAndDropsContacted()
    {
        // Arrange
        var status = new LeadStatus();

        // Act
        LeadStatusKinds.Apply(status, LeadStatusKind.Open, isDefault: true, isContacted: true);

        // Assert
        Assert.False(status.IsConverted);
        Assert.False(status.IsClosed);
        Assert.True(status.IsDefault);
        Assert.False(status.IsContacted);
    }

    /// <summary>
    /// An open status that is not the default may be the contacted one.
    /// </summary>
    [Fact]
    public void Apply_WhenAnOpenStatusIsNotTheDefault_KeepsContacted()
    {
        // Arrange
        var status = new LeadStatus();

        // Act
        LeadStatusKinds.Apply(status, LeadStatusKind.Open, isDefault: false, isContacted: true);

        // Assert
        Assert.False(status.IsDefault);
        Assert.True(status.IsContacted);
    }

    /// <summary>
    /// A closed status is closed, not converted, and the hidden default and contacted boxes don't count.
    /// </summary>
    [Fact]
    public void Apply_WhenTheStatusIsClosed_IgnoresTheDefaultAndContactedBoxes()
    {
        // Arrange
        var status = new LeadStatus { IsDefault = true, IsContacted = true, IsConverted = true };

        // Act
        LeadStatusKinds.Apply(status, LeadStatusKind.Closed, isDefault: true, isContacted: true);

        // Assert
        Assert.True(status.IsClosed);
        Assert.False(status.IsConverted);
        Assert.False(status.IsDefault);
        Assert.False(status.IsContacted);
    }

    /// <summary>
    /// A converted status is converted and closed, and the hidden default and contacted boxes don't count.
    /// </summary>
    [Fact]
    public void Apply_WhenTheStatusIsConverted_ClosesItAndIgnoresTheDefaultAndContactedBoxes()
    {
        // Arrange
        var status = new LeadStatus();

        // Act
        LeadStatusKinds.Apply(status, LeadStatusKind.Converted, isDefault: true, isContacted: true);

        // Assert
        Assert.True(status.IsConverted);
        Assert.True(status.IsClosed);
        Assert.False(status.IsDefault);
        Assert.False(status.IsContacted);
    }

    /// <summary>
    /// The kind shown is read back from the flags: converted before closed, and open otherwise.
    /// </summary>
    [Fact]
    public void GetKind_ReadsTheKindFromTheFlags()
    {
        // Act
        var converted = LeadStatusKinds.GetKind(new LeadStatus { IsConverted = true, IsClosed = true });
        var closed = LeadStatusKinds.GetKind(new LeadStatus { IsClosed = true });
        var open = LeadStatusKinds.GetKind(new LeadStatus());

        // Assert
        Assert.Equal(LeadStatusKind.Converted, converted);
        Assert.Equal(LeadStatusKind.Closed, closed);
        Assert.Equal(LeadStatusKind.Open, open);
    }
}
