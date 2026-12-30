using System.Globalization;
using System.Text;
using System.Xml;
using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Core.Canada;

/// <summary>
/// Who a record of employment is about and who issues it, as the payroll extract writes them.
/// </summary>
/// <param name="BusinessNumber">The employer's business number with its payroll account (block 5).</param>
/// <param name="Sin">The person's social insurance number (block 8).</param>
/// <param name="FirstName">The person's given name (block 9).</param>
/// <param name="LastName">The person's surname (block 9).</param>
/// <param name="AddressLines">The person's address, up to three lines (block 9).</param>
/// <param name="PostalCode">The person's postal code (block 9).</param>
/// <param name="ContactFirstName">The given name of the contact (block 16).</param>
/// <param name="ContactLastName">The surname of the contact (block 16).</param>
/// <param name="ContactPhone">The phone number of the contact (blocks 16 and 21).</param>
/// <param name="PayrollReference">The employer's reference for the person (block 3).</param>
public sealed record RoeXmlParties(string BusinessNumber, string Sin, string FirstName, string LastName, IReadOnlyList<string> AddressLines, string PostalCode, string ContactFirstName, string ContactLastName, string ContactPhone, string PayrollReference);
