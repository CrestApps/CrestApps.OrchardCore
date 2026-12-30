using System.Text.Json.Serialization;
using CrestApps.Core;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Addresses.Models;

namespace CrestApps.OrchardCore.Payroll.Models;

/// <summary>
/// A legal entity that employs people and pays them: its names, tax id, address, country pack, currency, the bank
/// account it pays from and its tax registrations.
/// </summary>
public sealed class Employer : CatalogItem, INameAwareModel, IModifiedUtcAwareModel
{
    /// <summary>
    /// Gets or sets the name it is known by.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the legal name printed on statements, checks and forms.
    /// </summary>
    public string LegalName { get; set; }

    /// <summary>
    /// Gets or sets the employer's own tax id, such as its employer identification number. Not a person's.
    /// </summary>
    public string TaxId { get; set; }

    /// <summary>
    /// Gets or sets the address printed on statements and checks.
    /// </summary>
    public Address Address { get; set; }

    /// <summary>
    /// Gets or sets the logo, a path in the media library.
    /// </summary>
    public string LogoPath { get; set; }

    /// <summary>
    /// Gets or sets the country pack the employer's taxes and forms come from, such as US.
    /// </summary>
    public string CountryPack { get; set; }

    /// <summary>
    /// Gets or sets the currency people are paid in.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets the bank account pay is sent from, with Banking on.
    /// </summary>
    public string FundingBankAccountId { get; set; }

    /// <summary>
    /// Gets or sets the name printed as the signatory of checks.
    /// </summary>
    public string SignatoryName { get; set; }

    /// <summary>
    /// Gets or sets the signatory's title.
    /// </summary>
    public string SignatoryTitle { get; set; }

    /// <summary>
    /// Gets or sets the payroll contact's name.
    /// </summary>
    public string ContactName { get; set; }

    /// <summary>
    /// Gets or sets the payroll contact's email.
    /// </summary>
    public string ContactEmail { get; set; }

    /// <summary>
    /// Gets or sets the payroll contact's phone.
    /// </summary>
    public string ContactPhone { get; set; }

    /// <summary>
    /// Gets or sets the employer's tax registrations.
    /// </summary>
    public IList<EmployerTaxRegistration> Registrations { get; set; } = [];

    /// <summary>
    /// Gets or sets the values the agencies assigned the employer for taxes whose rule takes each payer's own value, by
    /// the rule's tax code: an unemployment insurance rate (US-TX-SUI), Quebec's health services fund rate (CA-QC-HSF)
    /// or a reduced Employment Insurance multiplier (CA-EI-ER), each from a day on.
    /// </summary>
    public IList<EmployerTaxValue> TaxValues { get; set; } = [];

    /// <summary>
    /// Gets or sets how many people the employer has in a jurisdiction, each from a day on, for contributions that go by the
    /// employer's size, such as paid leave.
    /// </summary>
    public IList<EmployerHeadcount> Headcounts { get; set; } = [];

    /// <summary>
    /// Gets or sets the employer's approved private plans, which replace a state's program, such as US-CT-PFML.
    /// </summary>
    public IList<EmployerPrivatePlan> PrivatePlans { get; set; } = [];

    /// <summary>
    /// Gets or sets the taxes the employer has calculated outside this site, each until a last day: a pay run that misses
    /// one says so and goes on instead of stopping.
    /// </summary>
    public IList<EmployerTaxException> TaxExceptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the tax jurisdictions where the employer's people work when their pay profile names no work site
    /// team, or the team has no Payroll jurisdictions, such as US-MI and US-MI-DETROIT: a business with one location
    /// says where people work without the Teams feature. A work site team's jurisdictions come first.
    /// </summary>
    public IList<string> WorkJurisdictions { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the employer runs payroll.
    /// </summary>
    public EmployerStatus Status { get; set; } = EmployerStatus.Active;

    /// <summary>
    /// Gets or sets the years closed at year end: no pay run with a pay date in them is opened, calculated or processed,
    /// and no statement of them is voided.
    /// </summary>
    public IList<int> ClosedYears { get; set; } = [];

    /// <summary>
    /// Gets or sets when it was added.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when it last changed.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }

    /// <summary>
    /// Gets the name to print: the legal name, or the name.
    /// </summary>
    public string PrintedName
        => string.IsNullOrWhiteSpace(LegalName) ? Name : LegalName;

    /// <summary>
    /// Gets the exception that covers a tax paid on a day, or <see langword="null"/>.
    /// </summary>
    /// <param name="jurisdiction">The tax's jurisdiction.</param>
    /// <param name="taxCode">The tax code, or <see langword="null"/> for a jurisdiction's taxes together.</param>
    /// <param name="payDate">The pay date.</param>
    /// <returns>The exception.</returns>
    public EmployerTaxException TaxExceptionOn(string jurisdiction, string taxCode, DateOnly payDate)
        => TaxExceptions?.FirstOrDefault(exception => exception is not null && exception.Covers(jurisdiction, taxCode, payDate));
}

/// <summary>
/// Whether an employer runs payroll.
/// </summary>
public enum EmployerStatus
{
    /// <summary>
    /// It runs payroll.
    /// </summary>
    Active,

    /// <summary>
    /// It no longer does; its history stays.
    /// </summary>
    Inactive,
}

/// <summary>
/// An employer's own record that a jurisdiction's taxes, or one of them, are calculated elsewhere until a day.
/// </summary>
public sealed class EmployerTaxException
{
    /// <summary>
    /// Gets or sets the jurisdiction, such as US-CA. It covers that jurisdiction only, not the ones in it.
    /// </summary>
    public string Jurisdiction { get; set; }

    /// <summary>
    /// Gets or sets the tax it covers, such as US-CA-SDI, or <see langword="null"/> for every tax of the jurisdiction.
    /// </summary>
    public string TaxCode { get; set; }

    /// <summary>
    /// Gets or sets why, such as the provider that calculates and pays the tax.
    /// </summary>
    public string Reason { get; set; }

    /// <summary>
    /// Gets or sets the last pay date it covers.
    /// </summary>
    public DateOnly LastDay { get; set; }

    /// <summary>
    /// Gets or sets the name of the user who recorded it, or <see langword="null"/> for a recipe.
    /// </summary>
    public string RecordedBy { get; set; }

    /// <summary>
    /// Gets or sets when it was recorded.
    /// </summary>
    public DateTime? RecordedUtc { get; set; }

    /// <summary>
    /// Gets whether it covers a tax paid on a day.
    /// </summary>
    /// <param name="jurisdiction">The tax's jurisdiction.</param>
    /// <param name="taxCode">The tax code, or <see langword="null"/> for a jurisdiction's taxes together.</param>
    /// <param name="payDate">The pay date.</param>
    /// <returns>Whether it does.</returns>
    public bool Covers(string jurisdiction, string taxCode, DateOnly payDate)
        => payDate <= LastDay
            && !string.IsNullOrEmpty(jurisdiction)
            && string.Equals(Jurisdiction, jurisdiction, StringComparison.OrdinalIgnoreCase)
            && (string.IsNullOrEmpty(TaxCode) || string.Equals(TaxCode, taxCode, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// An employer's account with a tax agency in a jurisdiction and how often it deposits.
/// </summary>
public sealed class EmployerTaxRegistration
{
    /// <summary>
    /// Gets or sets the jurisdiction, such as US or US-CA.
    /// </summary>
    public string Jurisdiction { get; set; }

    /// <summary>
    /// Gets or sets the agency, such as the state's employment department.
    /// </summary>
    public string Agency { get; set; }

    /// <summary>
    /// Gets or sets the employer's account id with the agency.
    /// </summary>
    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets how often taxes are deposited, such as Monthly or SemiWeekly.
    /// </summary>
    public string DepositFrequency { get; set; }

    /// <summary>
    /// Gets or sets the tax categories the registration covers, such as IncomeTax or Unemployment, when the employer has
    /// several registrations in one jurisdiction (a state's income tax withholding account and its unemployment
    /// insurance account); empty for any.
    /// </summary>
    public IList<string> Categories { get; set; } = [];

    /// <summary>
    /// Gets or sets the id of the sales tax registration (<c>MerchantTaxRegistration</c>) whose return also reports the
    /// income tax withheld in the jurisdiction, such as Michigan's combined sales, use and withholding return, or
    /// <see langword="null"/> when the withholding has a return of its own.
    /// </summary>
    public string CombinedReturnRegistrationId { get; set; }

    /// <summary>
    /// Gets or sets the rates a registration carried before rates moved to <see cref="Employer.TaxValues"/>, by tax code.
    /// Kept only so employers saved, exported or written in recipes before then still read; Payroll moves them to the
    /// taxes whose rules read them and clears this. Never written.
    /// </summary>
    [Obsolete("Rates are kept by tax code in Employer.TaxValues.")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IList<DatedRate> Rates { get; set; }
}

/// <summary>
/// How many people an employer has in a jurisdiction from a day on, counted the way the agency counts them.
/// </summary>
public sealed class EmployerHeadcount
{
    /// <summary>
    /// Gets or sets the jurisdiction, such as US-WA, or a country for the whole business.
    /// </summary>
    public string Jurisdiction { get; set; }

    /// <summary>
    /// Gets or sets the first pay date the number applies to.
    /// </summary>
    public DateOnly EffectiveFrom { get; set; }

    /// <summary>
    /// Gets or sets the number of people.
    /// </summary>
    public int Employees { get; set; }
}

/// <summary>
/// A private plan an agency approved in place of its program: the program's contributions aren't taken while it lasts.
/// </summary>
public sealed class EmployerPrivatePlan
{
    /// <summary>
    /// Gets or sets the program, as the rule names it, such as US-CT-PFML, or the code of a tax.
    /// </summary>
    public string Program { get; set; }

    /// <summary>
    /// Gets or sets the approval, such as its number, or the insurer.
    /// </summary>
    public string Approval { get; set; }

    /// <summary>
    /// Gets or sets the first pay date it covers.
    /// </summary>
    public DateOnly EffectiveFrom { get; set; }

    /// <summary>
    /// Gets or sets the last pay date it covers, or <see langword="null"/>.
    /// </summary>
    public DateOnly? EffectiveTo { get; set; }
}

/// <summary>
/// A value an agency assigned the employer for one tax, by the tax rule's code, with its history.
/// </summary>
public sealed class EmployerTaxValue
{
    /// <summary>
    /// Gets or sets the tax's code, such as US-TX-SUI or CA-EI-ER: the same for every yearly version of the rule.
    /// </summary>
    public string TaxCode { get; set; }

    /// <summary>
    /// Gets or sets the values, each from a day on: a percent for a rule that takes a rate, a multiplier for one that
    /// takes a multiplier.
    /// </summary>
    public IList<DatedRate> Rates { get; set; } = [];

    /// <summary>
    /// Gets the value in effect on a day.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <returns>The value, or <see langword="null"/>.</returns>
    public decimal? RateOn(DateOnly day)
        => (Rates ?? []).Where(rate => rate.EffectiveFrom <= day).OrderByDescending(rate => rate.EffectiveFrom).FirstOrDefault()?.Rate;
}

/// <summary>
/// A value from a day on: a rate as a percent (2.7) or a multiplier (1.2).
/// </summary>
public sealed class DatedRate
{
    /// <summary>
    /// Gets or sets the first day of the value.
    /// </summary>
    public DateOnly EffectiveFrom { get; set; }

    /// <summary>
    /// Gets or sets the value: a percent such as 2.7, or a multiplier such as 1.2.
    /// </summary>
    public decimal Rate { get; set; }
}

/// <summary>
/// Payroll's settings on a team: its ledger code as a cost center and, on a work site, its tax jurisdictions.
/// </summary>
public sealed class PayrollTeamSettings
{
    /// <summary>
    /// Gets or sets the ledger code the team's pay costs go to.
    /// </summary>
    public string LedgerCode { get; set; }

    /// <summary>
    /// Gets or sets the tax jurisdictions of a work site, such as US-CA and US-CA-SF.
    /// </summary>
    public IList<string> Jurisdictions { get; set; } = [];
}

/// <summary>
/// Payroll's site settings.
/// </summary>
public sealed class PayrollSettings
{
    /// <summary>
    /// Gets or sets whether the person who prepared a pay run may approve it. Off by default; on for a one-person
    /// business.
    /// </summary>
    public bool AllowPreparerToApprove { get; set; }

    /// <summary>
    /// Gets or sets whether people may change their own pay rate, pay items, inputs and garnishments through the admin
    /// pages. Off by default.
    /// </summary>
    public bool AllowChangingOwnPay { get; set; }

    /// <summary>
    /// Gets or sets whether employees review their coming pay in My Pay after a run is calculated and before it is
    /// submitted for approval: each is told, may say it is right or ask about it, and the run shows their answers.
    /// </summary>
    public bool EmployeeReview { get; set; }

    /// <summary>
    /// Gets or sets the country pack of a new employer.
    /// </summary>
    public string DefaultCountryPack { get; set; }

    /// <summary>
    /// Gets or sets the currency of a new employer.
    /// </summary>
    public string DefaultCurrency { get; set; }

    /// <summary>
    /// Gets or sets the name of the tax provider that works out taxes, or <see langword="null"/> for the only one
    /// there is.
    /// </summary>
    public string TaxProvider { get; set; }

    /// <summary>
    /// Gets or sets the least net pay a statement may have; deductions taken after tax are cut below it.
    /// </summary>
    public decimal MinimumNetPay { get; set; }

    /// <summary>
    /// Gets or sets the least an hour a tipped person must earn with their tips, or <see langword="null"/> for no tip
    /// credit check (7.25 under the federal law of the United States, more in many states).
    /// </summary>
    public decimal? MinimumHourlyWage { get; set; }

    /// <summary>
    /// Gets or sets the most an hour of tips counts toward the minimum wage (5.12 under the federal law of the United
    /// States: 7.25 less the 2.13 cash wage).
    /// </summary>
    public decimal? MaximumTipCredit { get; set; }

    /// <summary>
    /// Gets or sets the employer that is the site's own company: the one Payroll pays its staff as, and the one a new
    /// pay run or pay profile belongs to unless another employer is chosen (with Multiple Employers on).
    /// <see langword="null"/> takes the oldest employer.
    /// </summary>
    public string CompanyEmployerId { get; set; }
}

/// <summary>
/// How Payroll shows employers. The Multiple Employers feature turns <see cref="MultipleEmployers"/> on.
/// </summary>
public sealed class PayrollEmployerOptions
{
    /// <summary>
    /// Gets or sets whether the site pays people of more than one employer, so pages name the employer of what they
    /// show. Off, Payroll is the company's own and never shows an employer.
    /// </summary>
    public bool MultipleEmployers { get; set; }
}
