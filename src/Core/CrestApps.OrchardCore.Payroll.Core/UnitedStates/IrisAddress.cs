using System.Globalization;
using System.Text;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>An address of the IRIS file.</summary>
/// <param name="Line1">The first line.</param>
/// <param name="Line2">The second line, or <see langword="null"/>.</param>
/// <param name="City">The city.</param>
/// <param name="State">The two-letter state.</param>
/// <param name="Zip">The ZIP code.</param>
/// <param name="Country">The country, or <see langword="null"/> for the United States.</param>
public sealed record IrisAddress(string Line1, string Line2, string City, string State, string Zip, string Country);
