using CrestApps.OrchardCore.Consent.Core.Services;
using CrestApps.OrchardCore.Consent.Grants;
using CrestApps.OrchardCore.PhoneNumbers;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Consent.Services;

/// <summary>
/// Names the parts of a consent for people.
/// </summary>
public sealed class ConsentGrantDescriptions
{
    private readonly IPhoneNumberService _phoneNumbers;
    private readonly ConsentPurposeNames _purposes;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ConsentGrantDescriptions"/> class.
    /// </summary>
    /// <param name="phoneNumbers">The phone number service.</param>
    /// <param name="purposes">The names of the purposes.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ConsentGrantDescriptions(
        IPhoneNumberService phoneNumbers,
        ConsentPurposeNames purposes,
        IStringLocalizer<ConsentGrantDescriptions> stringLocalizer)
    {
        _phoneNumbers = phoneNumbers;
        _purposes = purposes;
        S = stringLocalizer;
    }

    /// <summary>
    /// Returns an address as people write it.
    /// </summary>
    /// <param name="grant">The consent.</param>
    public string DescribeAddress(ConsentGrant grant)
    {
        ArgumentNullException.ThrowIfNull(grant);

        return DescribeAddress(grant.Address);
    }

    /// <summary>
    /// Describes an address.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <returns>The phone number as people write it, or the address as it is.</returns>
    public string DescribeAddress(string address)
        => PhoneNumber.IsE164(address) ? _phoneNumbers.FormatForDisplay(address) : address;

    /// <summary>
    /// Returns the name of a channel.
    /// </summary>
    /// <param name="channel">The channel.</param>
    public string DescribeChannel(string channel)
        => channel switch
        {
            ConsentChannels.Phone => S["Calls"],
            ConsentChannels.Sms => S["Texts"],
            ConsentChannels.Email => S["E-mails"],
            _ => channel,
        };

    /// <summary>
    /// Returns the name of a kind of consent.
    /// </summary>
    /// <param name="kind">The kind.</param>
    public string DescribeKind(ConsentGrantKind kind)
        => kind switch
        {
            ConsentGrantKind.ExpressWritten => S["Given in writing"],
            ConsentGrantKind.Express => S["Given by word"],
            _ => S["Implied"],
        };

    /// <summary>
    /// Returns the name of a purpose.
    /// </summary>
    /// <param name="purpose">The purpose.</param>
    public string DescribePurpose(string purpose)
        => _purposes.Describe(purpose);

    /// <summary>
    /// Returns the name of a technology.
    /// </summary>
    /// <param name="technology">The technology.</param>
    public string DescribeTechnology(string technology)
        => technology switch
        {
            ConsentTechnologies.AutomatedDialing => S["Automated dialing and texting"],
            ConsentTechnologies.ArtificialVoice => S["An artificial or AI voice"],
            ConsentTechnologies.PrerecordedVoice => S["A recorded message"],
            _ => technology,
        };

    /// <summary>
    /// Returns the name of a way to give consent.
    /// </summary>
    /// <param name="method">The way.</param>
    public string DescribeMethod(string method)
        => method switch
        {
            ConsentGrantMethods.WebForm => S["On a web form"],
            ConsentGrantMethods.Paper => S["On paper"],
            ConsentGrantMethods.Signature => S["In a signed document"],
            ConsentGrantMethods.PhoneCall => S["On a call"],
            ConsentGrantMethods.Message => S["In a text or an e-mail"],
            ConsentGrantMethods.InPerson => S["In person"],
            ConsentGrantMethods.Implied => S["By what the person did"],
            _ => method,
        };

    /// <summary>
    /// Returns the name of the basis of an implied consent.
    /// </summary>
    /// <param name="basis">The basis.</param>
    public string DescribeBasis(string basis)
        => basis switch
        {
            ConsentBases.Purchase => S["A purchase"],
            ConsentBases.Inquiry => S["A question or a request"],
            ConsentBases.Relationship => S["A contract, an account or a membership"],
            _ => basis,
        };

    /// <summary>
    /// Returns what a person has to do about a problem.
    /// </summary>
    /// <param name="problem">The problem.</param>
    public string DescribeProblem(ConsentGrantProblem problem)
        => problem switch
        {
            ConsentGrantProblem.Channel => S["Choose what the consent is for: calls, texts or e-mails."],
            ConsentGrantProblem.Address => S["Enter a phone number with its country code, or an e-mail address when the consent is for e-mails."],
            ConsentGrantProblem.Purpose => S["Choose at least one purpose."],
            ConsentGrantProblem.Wording => S["Enter the exact wording the person agreed to."],
            ConsentGrantProblem.Given => S["Enter when the consent was given."],
            ConsentGrantProblem.GivenInTheFuture => S["The consent can't be given in the future."],
            ConsentGrantProblem.Method => S["Choose how the consent was given."],
            ConsentGrantProblem.Basis => S["Choose what the implied consent follows from."],
            ConsentGrantProblem.End => S["Enter when the implied consent ends."],
            _ => S["The consent must end after it was given."],
        };
}
