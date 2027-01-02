using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;

namespace CrestApps.OrchardCore.AI.Agent.ThemeDesign;

/// <summary>
/// Compares the contact details and the price sign of a starter design with what the person wrote and what the site says. A
/// design without them looks finished, and the agent that makes it can't know what it was not told.
/// </summary>
internal sealed class StarterDesignDetails
{
    /// <summary>
    /// The value with the sign before a price.
    /// </summary>
    public const string PriceSign = "priceSign";

    private readonly Dictionary<string, string> _written;
    private readonly IReadOnlyList<ThemeStarterDesignPrice> _prices;

    private readonly IReadOnlyCollection<string> _privateEmails;
    private readonly IReadOnlyCollection<string> _unclearEmails;

    private StarterDesignDetails(ThemeStarterDesign design, Dictionary<string, string> written, IReadOnlyCollection<string> privateEmails, IReadOnlyCollection<string> unclearEmails, IReadOnlyList<ThemeStarterDesignPrice> prices, string sign)
    {
        _written = written;
        _privateEmails = privateEmails;
        _unclearEmails = unclearEmails;
        _prices = prices;
        Sign = sign;
        Contact = design.Parameters.Where(parameter => parameter.MustBeAnswered).Select(parameter => parameter.Name).ToArray();
    }

    /// <summary>
    /// Gets the names of the contact details the design has a place for.
    /// </summary>
    public IReadOnlyList<string> Contact { get; }

    /// <summary>
    /// Gets the sign the person wrote before a price of the site, or <see langword="null"/>.
    /// </summary>
    public string Sign { get; }

    /// <summary>
    /// Gets whether the site shows prices that are only a number, and the design can show a sign before them.
    /// </summary>
    public bool HasPrices => _prices.Count > 0;

    /// <summary>
    /// Reads what there is to compare with.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="manager">The manager of the designs.</param>
    /// <param name="design">The design.</param>
    public static async Task<StarterDesignDetails> ReadAsync(IServiceProvider services, IThemeStarterDesignManager manager, ThemeStarterDesign design)
    {
        var messages = await ChatUserWords.ReadAsync(services);
        IReadOnlyList<ThemeStarterDesignPrice> prices = design.Parameters.Exists(parameter => parameter.Name == PriceSign) ? await manager.ListPricesAsync() : [];

        return new StarterDesignDetails(design, WrittenDetails.FindContactDetails(messages), WrittenDetails.FindPrivateEmails(messages), WrittenDetails.FindUnclearEmails(messages), prices, WrittenDetails.FindPriceSign(messages, prices));
    }

    /// <summary>
    /// Gets the sentence in which the person gave a contact detail, or <see langword="null"/>.
    /// </summary>
    /// <param name="name">The name of the value.</param>
    public string FindWritten(string name)
        => _written.GetValueOrDefault(name);

    /// <summary>
    /// Finds the values that show visitors an e-mail address the person only gave for the messages of a form.
    /// </summary>
    /// <param name="values">The values of the design.</param>
    /// <returns>The name of each value, with the address.</returns>
    public IReadOnlyList<(string Name, string Email)> FindPrivate(IReadOnlyDictionary<string, string> values)
        => FindEmails(values, _privateEmails);

    /// <summary>
    /// Says which address visitors see that the person may have meant for the messages of a form only.
    /// </summary>
    /// <param name="values">The values of the design.</param>
    /// <returns>A sentence for each.</returns>
    public IEnumerable<string> DescribeUnclear(IReadOnlyDictionary<string, string> values)
        => FindEmails(values, _unclearEmails)
            .Select(value => $"Visitors see {value.Email} ({value.Name}). The user wrote it in a sentence about a form or messages, so tell the user that the site shows it, in case it is only for the messages.");

    private static IReadOnlyList<(string Name, string Email)> FindEmails(IReadOnlyDictionary<string, string> values, IReadOnlyCollection<string> emails)
        => [.. (values ?? new Dictionary<string, string>())
            .Select(value => (Name: value.Key, Email: WrittenDetails.FindEmail(value.Value, emails)))
            .Where(value => value.Email is not null)];

    /// <summary>
    /// Says what the design leaves out although the person wrote it or a page says it, and how to put it right.
    /// </summary>
    /// <param name="values">The values of the design.</param>
    /// <param name="pages">What pages of the site say, by the name of the value.</param>
    /// <returns>A sentence for each.</returns>
    public IReadOnlyList<string> FindProblems(IReadOnlyDictionary<string, string> values, IReadOnlyDictionary<string, string> pages = null)
    {
        var problems = FindPrivate(values)
            .Select(value => $"{value.Name} shows {value.Email} to every visitor, and the user gave that address only for the messages of a form. Call {ApplyStarterDesignTool.TheName} with {value.Name} without it, such as an empty text, and tell the user that it was left out. When visitors should have it, the user says so.")
            .ToList();

        foreach (var name in Contact.Where(name => IsEmpty(values, name)))
        {
            var source = FindWritten(name) is { } written ? $"the user wrote: \"{written}\""
                : pages?.GetValueOrDefault(name) is { } said ? $"the site says: {said}"
                : null;

            if (source is not null)
            {
                problems.Add($"The design shows no {name}, and {source}. Call {ApplyStarterDesignTool.TheName} with only {name}, as it is given there, unless the user wants it left out or it belongs to something else.");
            }
        }

        if (HasPrices && IsEmpty(values, PriceSign))
        {
            problems.Add($"Prices show without a currency, such as {_prices[0].Amount} for '{_prices[0].Title}'. " + (Sign is null
                ? $"Call {ApplyStarterDesignTool.TheName} with only {PriceSign}, as the user wrote the prices. Never guess it from the language or the place: when nobody said it, tell the user that it is missing."
                : $"The user wrote them with {Sign}. Call {ApplyStarterDesignTool.TheName} with only {PriceSign}, set to {Sign}, unless the user wants none."));
        }

        return problems;
    }

    /// <summary>
    /// Lists the contact details the design leaves out.
    /// </summary>
    /// <param name="values">The values of the design.</param>
    public IReadOnlyList<string> FindEmpty(IReadOnlyDictionary<string, string> values)
        => Contact.Where(name => IsEmpty(values, name)).ToArray();

    private static bool IsEmpty(IReadOnlyDictionary<string, string> values, string name)
        => string.IsNullOrWhiteSpace(values?.GetValueOrDefault(name));
}
