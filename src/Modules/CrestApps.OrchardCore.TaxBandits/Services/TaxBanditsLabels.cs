using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// What people see of the kinds of business and of the titles that sign.
/// </summary>
internal static class TaxBanditsLabels
{
    public static string BusinessType(string value, IStringLocalizer S)
        => value switch
        {
            "ESTE" => S["Estate"],
            "PART" => S["Partnership"],
            "CORP" => S["Corporation"],
            "EORG" => S["Exempt organization"],
            "SPRO" => S["Sole proprietor"],
            "SLGOV" => S["State or local government"],
            _ => value,
        };

    public static string SignerTitle(string value, IStringLocalizer S)
        => value switch
        {
            "ADMINISTRATOR" => S["Administrator"],
            "EXECUTOR" => S["Executor"],
            "TRUSTEE" => S["Trustee"],
            "FIDUCIARY" => S["Fiduciary"],
            "PARTNER" => S["Partner"],
            "GENERALPARTNER" => S["General partner"],
            "LIMITEDPARTNER" => S["Limited partner"],
            "LLCMEMBER" => S["LLC member"],
            "MANAGINGMEMBER" => S["Managing member"],
            "MEMBER" => S["Member"],
            "MANAGER" => S["Manager"],
            "PRESIDENT" => S["President"],
            "OWNER" => S["Owner"],
            "TAXMATTERPARTNER" => S["Tax matter partner"],
            "VICEPRESIDENT" => S["Vice president"],
            "TREASURER" => S["Treasurer"],
            "ASSISTANTTREASURER" => S["Assistant treasurer"],
            "CHIEFACCOUNTINGOFFICER" => S["Chief accounting officer"],
            "TAXOFFICER" => S["Tax officer"],
            "CHIEFOPERATINGOFFICER" => S["Chief operating officer"],
            "CORPORATESECRETARY" => S["Corporate secretary"],
            "SECRETARYTREASURER" => S["Secretary treasurer"],
            "CORPORATEOFFICER" => S["Corporate officer"],
            "CORPORATETREASURER" => S["Corporate treasurer"],
            "CHIEFEXECUTIVEOFFICER" => S["Chief executive officer"],
            "CHIEFFINANCIALOFFICER" => S["Chief financial officer"],
            "EXECUTIVEDIRECTOR" => S["Executive director"],
            "DIRECTOR" => S["Director"],
            "CHAIRMAN" => S["Chairman"],
            "EXECUTIVEADMINISTRATOR" => S["Executive administrator"],
            "RECEIVER" => S["Receiver"],
            "PASTOR" => S["Pastor"],
            "ASSISTANTTORELIGIOUSLEADER" => S["Assistant religious leader"],
            "REVEREND" => S["Reverend"],
            "PRIEST" => S["Priest"],
            "MINISTER" => S["Minister"],
            "RABBI" => S["Rabbi"],
            "LEADEROFRELIGIOUSORGANIZATION" => S["Leader of religious organization"],
            "SECRETARY" => S["Secretary"],
            "DIRECTOROFTAXATION" => S["Director of taxation"],
            "DIRECTOROFPERSONNEL" => S["Director of personnel"],
            "SOLEPROPRIETOR" => S["Sole proprietor"],
            "SOLEMEMBER" => S["Sole member"],
            _ => value,
        };

    /// <summary>
    /// Gets the name of a kind of employer of Form W-3.
    /// </summary>
    /// <param name="kind">The kind as stored.</param>
    /// <param name="S">The string localizer.</param>
    /// <returns>The name.</returns>
    public static string KindOfEmployer(string kind, IStringLocalizer S)
        => kind switch
        {
            "FEDERALGOVT" => S["Federal government"],
            "STATEORLOCAL501C" => S["State or local tax-exempt employer (501c)"],
            "NONGOVT501C" => S["Tax-exempt organization (501c)"],
            "STATEORLOCALNON501C" => S["State or local government (not 501c)"],
            _ => S["None of the others"],
        };

    /// <summary>
    /// Gets the name of a kind of payer of Form W-3.
    /// </summary>
    /// <param name="kind">The kind as stored.</param>
    /// <param name="S">The string localizer.</param>
    /// <returns>The name.</returns>
    public static string KindOfPayer(string kind, IStringLocalizer S)
        => kind switch
        {
            "REGULAR944" => S["Files Form 944"],
            "AGRICULTURAL943" => S["Farm employer, files Form 943"],
            "HOUSEHOLD" => S["Household employer"],
            "MILITARY" => S["Military"],
            "MEDICAREQUALGOVEM" => S["Government employer with Medicare only"],
            "RAILROADFORMCT1" => S["Railroad employer, files Form CT-1"],
            _ => S["Files Form 941"],
        };
}
