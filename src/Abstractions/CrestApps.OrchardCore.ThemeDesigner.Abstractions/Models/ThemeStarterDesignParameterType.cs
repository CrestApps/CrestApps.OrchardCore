using System.Text.Json.Serialization;

namespace CrestApps.OrchardCore.ThemeDesigner.Models;

/// <summary>
/// What a parameter of a starter design takes. None of them can hold Liquid, CSS or a script.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<ThemeStarterDesignParameterType>))]
public enum ThemeStarterDesignParameterType
{
    /// <summary>
    /// One line of text, shown as it is written.
    /// </summary>
    Text,

    /// <summary>
    /// Text of several lines, shown as it is written.
    /// </summary>
    MultilineText,

    /// <summary>
    /// A color such as #1f5fd6.
    /// </summary>
    Color,

    /// <summary>
    /// The name of a list of fonts visitors' devices have. No font is requested from another site.
    /// </summary>
    Font,

    /// <summary>
    /// An address: a path of the site, a web address, or an e-mail or phone link.
    /// </summary>
    Link,

    /// <summary>
    /// The path of a picture in the site's media library.
    /// </summary>
    Image,

    /// <summary>
    /// An e-mail address.
    /// </summary>
    Email,

    /// <summary>
    /// A phone number.
    /// </summary>
    Phone,

    /// <summary>
    /// True or false.
    /// </summary>
    Boolean,
}
