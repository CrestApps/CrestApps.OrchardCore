using System.Globalization;

namespace CrestApps.OrchardCore.Omnichannel.Voice.Services;

/// <summary>
/// The words an automated call begins with when the law asks it to say that an artificial voice speaks, for whom, and
/// that the call is recorded.
/// </summary>
/// <remarks>
/// They are fixed, and not written by the model, because a duty is met by what was said and not by what was meant. A
/// language without a text of its own is answered in English.
/// </remarks>
public static class CallOpeningNotice
{
    private static readonly Dictionary<string, Words> _languages = new(StringComparer.OrdinalIgnoreCase)
    {
        ["en"] = new("Hello, this is an AI assistant.", "Hello, this is an AI assistant calling for {0}.", "This call is recorded."),
        ["es"] = new("Hola, soy un asistente de inteligencia artificial.", "Hola, soy un asistente de inteligencia artificial y llamo de parte de {0}.", "Esta llamada se está grabando."),
        ["fr"] = new("Bonjour, je suis un assistant d'intelligence artificielle.", "Bonjour, je suis un assistant d'intelligence artificielle et j'appelle pour {0}.", "Cet appel est enregistré."),
        ["de"] = new("Guten Tag, hier spricht ein KI-Assistent.", "Guten Tag, hier spricht ein KI-Assistent im Auftrag von {0}.", "Dieser Anruf wird aufgezeichnet."),
        ["it"] = new("Salve, sono un assistente di intelligenza artificiale.", "Salve, sono un assistente di intelligenza artificiale e chiamo per conto di {0}.", "Questa chiamata è registrata."),
        ["pt"] = new("Olá, sou um assistente de inteligência artificial.", "Olá, sou um assistente de inteligência artificial e estou ligando em nome de {0}.", "Esta chamada está sendo gravada."),
        ["nl"] = new("Hallo, u spreekt met een AI-assistent.", "Hallo, u spreekt met een AI-assistent namens {0}.", "Dit gesprek wordt opgenomen."),
        ["el"] = new("Γεια σας, είμαι ένας βοηθός τεχνητής νοημοσύνης.", "Γεια σας, είμαι ένας βοηθός τεχνητής νοημοσύνης και καλώ εκ μέρους της εταιρείας {0}.", "Η κλήση καταγράφεται."),
        ["pl"] = new("Dzień dobry, mówi asystent sztucznej inteligencji.", "Dzień dobry, mówi asystent sztucznej inteligencji w imieniu firmy {0}.", "Ta rozmowa jest nagrywana."),
        ["ar"] = new("مرحبا، معك مساعد يعمل بالذكاء الاصطناعي.", "مرحبا، معك مساعد يعمل بالذكاء الاصطناعي ويتصل نيابة عن {0}.", "هذه المكالمة مسجلة."),
    };

    /// <summary>
    /// The languages with a text of their own.
    /// </summary>
    public static IReadOnlyCollection<string> Languages => _languages.Keys;

    /// <summary>
    /// Returns the sentence that says an artificial voice speaks.
    /// </summary>
    /// <param name="language">The language of the call, such as <c>fr-CA</c>.</param>
    /// <param name="callerName">The business the call is made for, when it's known.</param>
    public static string GetArtificialVoice(string language, string callerName = null)
    {
        var words = Find(language);

        return string.IsNullOrWhiteSpace(callerName)
            ? words.ArtificialVoice
            : string.Format(CultureInfo.InvariantCulture, words.ArtificialVoiceFor, callerName.Trim());
    }

    /// <summary>
    /// Returns the sentence that says the call is recorded, for a site without words of its own.
    /// </summary>
    /// <param name="language">The language of the call.</param>
    public static string GetRecording(string language)
        => Find(language).Recorded;

    private static Words Find(string language)
    {
        var separator = language?.IndexOfAny(['-', '_']) ?? -1;
        var key = (separator > 0 ? language[..separator] : language)?.Trim();

        return !string.IsNullOrEmpty(key) && _languages.TryGetValue(key, out var words) ? words : _languages["en"];
    }

    private sealed record Words(string ArtificialVoice, string ArtificialVoiceFor, string Recorded);
}
