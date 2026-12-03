using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Managements.Services;

namespace CrestApps.OrchardCore.Tests.Modules.Omnichannel.Managements;

/// <summary>
/// The address editor's capability rule, which moved from <c>OmnichannelChannelEndpointDisplayDriver</c> into
/// <see cref="OmnichannelAddressCapabilities"/>. These pin what the editor did before the move: the capabilities ticked
/// are kept only when offered for the address type (any case, saved with the offered name), and a capability whose
/// feature is off is kept as it was rather than dropped.
/// </summary>
public sealed class OmnichannelAddressCapabilitiesTests
{
    /// <summary>
    /// The ticked capabilities offered for the type are saved with their offered names, and one not offered is ignored.
    /// </summary>
    [Fact]
    public void Merge_KeepsOnlyTheTickedCapabilitiesOfferedForTheType()
    {
        // Arrange
        var endpoint = new OmnichannelChannelEndpoint { AddressType = "Phone", Capabilities = ["Voice"] };

        // Act
        var capabilities = OmnichannelAddressCapabilities.Merge(Options(), endpoint, [" sms ", "VOICE", "Email", "", null, "Sms"]);

        // Assert
        Assert.Equal(["Sms", "Voice"], capabilities);
    }

    /// <summary>
    /// A capability the address has whose feature is off isn't on the form, and is kept as it was.
    /// </summary>
    [Fact]
    public void Merge_KeepsACapabilityWhoseFeatureIsOff()
    {
        // Arrange
        var endpoint = new OmnichannelChannelEndpoint { AddressType = "Phone", Capabilities = ["Voice", "WhatsApp"] };

        // Act
        var capabilities = OmnichannelAddressCapabilities.Merge(Options(), endpoint, ["Sms"]);

        // Assert
        Assert.Equal(["Sms", "WhatsApp"], capabilities);
    }

    /// <summary>
    /// Clearing every box drops the offered capabilities and keeps only those whose feature is off.
    /// </summary>
    [Fact]
    public void Merge_WhenNothingIsTicked_DropsTheOfferedCapabilities()
    {
        // Arrange
        var endpoint = new OmnichannelChannelEndpoint { AddressType = "Phone", Capabilities = ["Sms", "Voice", "WhatsApp"] };

        // Act
        var capabilities = OmnichannelAddressCapabilities.Merge(Options(), endpoint, null);

        // Assert
        Assert.Equal(["WhatsApp"], capabilities);
    }

    private static OmnichannelAddressOptions Options()
    {
        var options = new OmnichannelAddressOptions();

        options.Capabilities["Sms"] = new OmnichannelAddressCapability { Name = "Sms", AddressType = "Phone" };
        options.Capabilities["Voice"] = new OmnichannelAddressCapability { Name = "Voice", AddressType = "Phone" };
        options.Capabilities["Email"] = new OmnichannelAddressCapability { Name = "Email", AddressType = "EmailAddress" };

        return options;
    }
}
