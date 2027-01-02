using System.Security.Cryptography;
using System.Text;

namespace CrestApps.OrchardCore.ThemeDesigner.Models;

internal static class ThemeProfileHashing
{
    public static string GetHashText(this string value)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
