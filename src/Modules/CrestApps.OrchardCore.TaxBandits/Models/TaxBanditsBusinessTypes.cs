namespace CrestApps.OrchardCore.TaxBandits.Models;

/// <summary>
/// The kinds of business TaxBandits files employment returns for, each with the titles the Internal Revenue Service lets
/// sign for it, from the list of values of the TaxBandits API 1.7.3.
/// </summary>
public static class TaxBanditsBusinessTypes
{
    /// <summary>The kinds, each with the titles that may sign for it.</summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> SignerTitles = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
    {
        ["ESTE"] =
        [
            "ADMINISTRATOR",
            "EXECUTOR",
            "TRUSTEE",
            "FIDUCIARY",
        ],
        ["PART"] =
        [
            "PARTNER",
            "GENERALPARTNER",
            "LIMITEDPARTNER",
            "LLCMEMBER",
            "MANAGINGMEMBER",
            "MEMBER",
            "MANAGER",
            "PRESIDENT",
            "OWNER",
            "TAXMATTERPARTNER",
        ],
        ["CORP"] =
        [
            "PRESIDENT",
            "VICEPRESIDENT",
            "TREASURER",
            "ASSISTANTTREASURER",
            "CHIEFACCOUNTINGOFFICER",
            "TAXOFFICER",
            "CHIEFOPERATINGOFFICER",
            "CORPORATESECRETARY",
            "SECRETARYTREASURER",
            "CORPORATEOFFICER",
            "MEMBER",
        ],
        ["EORG"] =
        [
            "PRESIDENT",
            "VICEPRESIDENT",
            "CORPORATETREASURER",
            "TREASURER",
            "ASSISTANTTREASURER",
            "CHIEFACCOUNTINGOFFICER",
            "CHIEFEXECUTIVEOFFICER",
            "CHIEFFINANCIALOFFICER",
            "TAXOFFICER",
            "CHIEFOPERATINGOFFICER",
            "CORPORATEOFFICER",
            "EXECUTIVEDIRECTOR",
            "DIRECTOR",
            "CHAIRMAN",
            "EXECUTIVEADMINISTRATOR",
            "ADMINISTRATOR",
            "RECEIVER",
            "TRUSTEE",
            "PASTOR",
            "ASSISTANTTORELIGIOUSLEADER",
            "REVEREND",
            "PRIEST",
            "MINISTER",
            "RABBI",
            "LEADEROFRELIGIOUSORGANIZATION",
            "SECRETARY",
            "DIRECTOROFTAXATION",
            "DIRECTOROFPERSONNEL",
        ],
        ["SPRO"] =
        [
            "OWNER",
            "SOLEPROPRIETOR",
            "MEMBER",
            "SOLEMEMBER",
        ],
        ["SLGOV"] =
        [
            "PRESIDENT",
            "VICEPRESIDENT",
            "CORPORATETREASURER",
            "TREASURER",
            "ASSISTANTTREASURER",
            "CHIEFACCOUNTINGOFFICER",
            "CHIEFEXECUTIVEOFFICER",
            "CHIEFFINANCIALOFFICER",
            "TAXOFFICER",
            "CHIEFOPERATINGOFFICER",
            "CORPORATEOFFICER",
            "EXECUTIVEDIRECTOR",
            "DIRECTOR",
            "CHAIRMAN",
            "EXECUTIVEADMINISTRATOR",
            "ADMINISTRATOR",
            "RECEIVER",
            "TRUSTEE",
            "PASTOR",
            "ASSISTANTTORELIGIOUSLEADER",
            "REVEREND",
            "PRIEST",
            "MINISTER",
            "RABBI",
            "LEADEROFRELIGIOUSORGANIZATION",
            "SECRETARY",
            "DIRECTOROFTAXATION",
            "DIRECTOROFPERSONNEL",
            "EXECUTOR",
            "FIDUCIARY",
            "OWNER",
            "SOLEPROPRIETOR",
            "SOLEMEMBER",
            "MEMBER",
            "CORPORATESECRETARY",
            "SECRETARYTREASURER",
            "PARTNER",
            "GENERALPARTNER",
            "LIMITEDPARTNER",
            "MANAGINGMEMBER",
            "MANAGER",
            "TAXMATTERPARTNER",
            "LLCMEMBER",
        ],
    };

    /// <summary>
    /// Gets whether a title may sign for a kind of business.
    /// </summary>
    /// <param name="businessType">The kind of business.</param>
    /// <param name="signerTitle">The title.</param>
    /// <returns><see langword="true"/> when it may.</returns>
    public static bool Allows(string businessType, string signerTitle)
        => businessType is not null && signerTitle is not null && SignerTitles.TryGetValue(businessType, out var titles) && titles.Contains(signerTitle, StringComparer.Ordinal);
}
