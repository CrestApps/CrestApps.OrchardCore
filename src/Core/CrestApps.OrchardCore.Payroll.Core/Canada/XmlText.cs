using System.Text;
using System.Xml;

namespace CrestApps.OrchardCore.Payroll.Core.Canada;

/// <summary>
/// Text typed by people, made fit for an XML file.
/// </summary>
internal static class XmlText
{
    /// <summary>
    /// Leaves out the characters XML can't hold, such as a control character pasted into a comment: one would stop the
    /// whole file from being written.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns>The text without them, or <see langword="null"/>.</returns>
    public static string Clean(string value)
    {
        if (value is null)
        {
            return null;
        }

        var text = new StringBuilder(value.Length);

        for (var i = 0; i < value.Length; i++)
        {
            if (XmlConvert.IsXmlChar(value[i]))
            {
                text.Append(value[i]);
            }
            else if (i + 1 < value.Length && XmlConvert.IsXmlSurrogatePair(value[i + 1], value[i]))
            {
                text.Append(value[i]).Append(value[++i]);
            }
        }

        return text.ToString();
    }
}
