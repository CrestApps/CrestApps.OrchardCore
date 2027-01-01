using Microsoft.Extensions.Localization;
using Moq;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle;

/// <summary>
/// The localizer of the Moodle tests.
/// </summary>
internal static class MoodleTestLocalizer
{
    /// <summary>
    /// A localizer that gives the text as it is written in the code.
    /// </summary>
    public static IStringLocalizer Create()
    {
        var localizer = new Mock<IStringLocalizer>();
        localizer.Setup(value => value[It.IsAny<string>()]).Returns((string name) => new LocalizedString(name, name));
        localizer.Setup(value => value[It.IsAny<string>(), It.IsAny<object[]>()]).Returns((string name, object[] arguments) => new LocalizedString(name, string.Format(System.Globalization.CultureInfo.InvariantCulture, name, arguments)));

        return localizer.Object;
    }
}
