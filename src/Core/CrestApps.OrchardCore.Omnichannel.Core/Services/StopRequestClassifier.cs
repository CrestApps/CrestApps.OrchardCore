using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Omnichannel.Core.Models;

namespace CrestApps.OrchardCore.Omnichannel.Core.Services;

/// <summary>
/// Recognizes a request to stop in any wording, in English, Spanish and French. The law lets a person say it in any
/// reasonable way, so a message that could be one is never dropped: it is <see cref="StopRequestKind.Unclear"/>, which
/// a person reads. The phrases are fixed, so that the same words always get the same answer.
/// </summary>
public static partial class StopRequestClassifier
{
    // One clear phrase anywhere in the message is enough.
    private static readonly Regex[] _requests =
    [
        // English.
        Phrase(@"(stop|quit|cease|end) (all |with |sending |making )*(the |these |those |your |any |more )*(calls?|calling|texts?|texting|txts?|messages?|messaging|msgs?|contact|contacting|emails?|emailing|sending|spam|spamming|bothering|bugging|harassing|harassment|ringing|dialing|this)\b"),
        Phrase(@"(don t|dont|do not|never|please not) (you )?(ever )?(call|text|txt|message|msg|contact|ring|phone|bother|email|dial|send)\b(?! (until|before|after|back before))"),
        Phrase(@"(take|remove|delete|scrub|drop|erase) (me|my name|my number|my phone|my cell|this number|us)\b( \w+){0,2} ?(off|from|out of|list|please|now|number|$)"),
        Phrase(@"get (me|my name|my number|us) (off|out)\b"),
        Phrase(@"(remove|delete|erase|lose|forget) (me|my number|my phone number|this number)\b"),
        Phrase(@"(no|any) (more|further|longer) (\w+ )?(calls?|texts?|messages?|msgs?|contact|emails?)\b"),
        Phrase(@"(un ?sub(scribe)?|opt(ing)? ?(me )?out|opt ?out)\b"),
        Phrase(@"(i )?(do not|don t|dont|no longer|never) (want|wanna|wish|agree|consent) (to (get|receive|be|hear)|any|your|you|these|more|calls|texts)\b"),
        Phrase(@"(leave|let) me (alone|be)\b"),
        Phrase(@"(revoke|withdraw|cancel|take back) (my |all |any )*(consent|permission|subscription|opt in)\b"),
        Phrase(@"(put|add|place) (me|my number|this number|us) (\w+ )?on (your|the) (do not call|dnc|no call)\b"),
        Phrase(@"(do not call|dnc) list\b"),
        Phrase(@"(stop|quit) it\b"),
        Phrase(@"not interested (\w+ ){0,3}(stop|remove|do not|don t|dont)\b"),

        // Spanish.
        Phrase(@"no (me|nos) (vuelvan? a |siga[ns]? )?(llam\w+|escrib\w+|mand\w+|envi\w+|contact\w+|molest\w+|marqu\w+|text\w+)\b"),
        Phrase(@"(ya )?(dejen?|deja|pare[n]?|para|basta) de (llam\w+|escrib\w+|mand\w+|envi\w+|contact\w+|molest\w+|marcar\w*|text\w+)\b"),
        Phrase(@"no (mas|quiero mas|quiero recibir|quiero que|deseo recibir|deseo que|deseo mas)( me)? ?(\w+ )?(llam\w+|mensaj\w+|text\w+|correos?|sms|contact\w+)?\b(?<!no mas|no quiero que)"),
        Phrase(@"(quit\w*|borr\w*|elimin\w*|saqu\w*|sac\w*)(me| mi numero| mi telefono| este numero)\b"),
        Phrase(@"(dejen?me|dejame) (en paz|tranquil[oa])\b"),
        Phrase(@"(cancel\w*|dar(me)?) (mi |la |de )*(suscripcion|baja)\b"),

        // French.
        Phrase(@"ne (m |me |nous )?(appel\w*|contact\w*|ecri\w*|envoy\w*|telephon\w*|derang\w*|text\w*)( moi| nous)? (plus|pas|jamais)\b"),
        Phrase(@"(arret\w*|cess\w*) (de |d )?(m |me |nous |vos |ces |les )*(appel\w*|contact\w*|ecri\w*|envoy\w*|envoi\w*|telephon\w*|derang\w*|harcel\w*|messages?|textos?|sms)\b"),
        Phrase(@"(plus|aucun) (d |de )?(\w+ )?(appels?|messages?|textos?|sms)\b"),
        Phrase(@"(retir\w*|enlev\w*|supprim\w*|efface\w*|ray\w*)( moi| mon numero| mon nom| ce numero)\b"),
        Phrase(@"(desabonn\w*|desinscri\w*)"),
        Phrase(@"(laiss\w*|fich\w*)( moi| nous) (tranquilles?|la paix|en paix)\b"),
        Phrase(@"je (ne )?(veux|souhaite|desire) (plus|pas) (\w+ )?(\w+ )?(recevoir|appels?|messages?|etre|que|vous)\b"),
        Phrase(@"(retir\w*|revoqu\w*) (mon |le )?consentement\b"),
    ];

    // Words that ask for a pause, not an end, or that only sound like the keyword.
    private static readonly Regex _condition = Phrase(@"(until|till|before|after|tomorrow|tonight|today|this (week|morning|afternoon|evening|month)|right now|for now|at work|at this (hour|time)|so (early|late|often|much)|while i|hasta|antes|despues|ahora|hoy|manana|esta semana|jusqu|avant|apres|demain|aujourd|maintenant|cette semaine|au travail)\b");

    private static readonly Regex _keywordContinues = Phrase(@"^(stop|end|cancel|quit|para|alto|fin|arret) (by|in|over|at|of|on|off|sign|my|the|our|that|this|it|an?|for|to|la|el|mi|un|una|le|mon|ma|au|a)\b");

    private static readonly Regex _sounds = Phrase(@"\b(stop|stopped|stops|quit|cease|cancel\w*|unsub\w*|revok\w*|remove\w*|enough|harass\w*|spam\w*|scam\w*|lawyer|attorney|sue|suing|report(ing)? you|complain\w*|illegal|ftc|fcc|crtc|tcpa|do not call|don t call|dont call|don t text|dont text|block(ing|ed)?|wrong (number|person)|who gave you|how did you get (my|this)|why (are|do) you (keep )?(call\w*|text\w*)|annoy\w*|leave me|alto|basta|parar?|paren|dejen?|cancel\w*|molest\w*|acoso|estafa|abogado|numero equivocado|denunci\w*|arret\w*|cess\w*|harcel\w*|arnaque|avocat|mauvais numero|faux numero|plainte|derang\w*)\b");

    // Uses of those words that are about something else altogether.
    private static readonly Regex _somethingElse = Phrase(@"\b((bus|truck|train|pit|rest|full|next|last|first|one|short|door) stops?|non ?stop|can t stop|cannot stop|couldn t stop|won t stop|never stop (loving|using|going)|stop ?watch|stop sign|cancel(l?ed|l?ing)? (my|the|our|an?|this|that) (\w+ )?(appointment|order|booking|reservation|meeting|visit|flight|plan|policy|card|check|delivery|class|event|trip)|remove (the|a|an) \w+|para (el|la|los|las|mi|que|un|una|ti|usted|manana|hoy|cuando)|parada|para$)\b");

    private static readonly Regex _polite = Phrase(@"^(please|pls|plz|ok|okay|hey|hi|hello|no|yes|just|now|all|thanks|thank|you|thx|ty|sir|maam|immediately|asap|already|por favor|ya|gracias|svp|s il vous plait|merci)$");

    /// <summary>
    /// Says whether a message asks to stop.
    /// </summary>
    /// <param name="message">What the person wrote or said.</param>
    /// <param name="keywords">The words that stop on their own, such as <c>STOP</c>.</param>
    /// <param name="isSpoken">
    /// Whether the person said it. A single "stop" in a talk often only interrupts, so it is unclear there, while as a
    /// text it is the request every carrier honors.
    /// </param>
    /// <returns>The answer.</returns>
    public static StopRequestKind Classify(string message, IEnumerable<string> keywords, bool isSpoken = false)
    {
        ArgumentNullException.ThrowIfNull(keywords);

        var text = Normalize(message);

        if (text.Length == 0)
        {
            return StopRequestKind.None;
        }

        if (_requests.Any(request => request.IsMatch(text)))
        {
            // "Don't call me before noon" is a wish about the time. A person decides what it means.
            return _condition.IsMatch(text) ? StopRequestKind.Unclear : StopRequestKind.Stop;
        }

        var keyword = keywords.Select(Normalize).FirstOrDefault(word => word.Length > 0 && IsKeyword(text, word));

        if (keyword is not null)
        {
            return isSpoken || _keywordContinues.IsMatch(text) || _condition.IsMatch(text)
                ? StopRequestKind.Unclear
                : StopRequestKind.Stop;
        }

        return _sounds.IsMatch(text) && (!_somethingElse.IsMatch(text) || _sounds.Count(text) > _somethingElse.Count(text))
            ? StopRequestKind.Unclear
            : StopRequestKind.None;
    }

    // The keyword begins the message, or nothing but politeness stands around it.
    private static bool IsKeyword(string text, string keyword)
    {
        if (text.StartsWith(keyword, StringComparison.Ordinal) && (text.Length == keyword.Length || text[keyword.Length] == ' '))
        {
            return true;
        }

        var index = $" {text} ".IndexOf($" {keyword} ", StringComparison.Ordinal);

        return index >= 0 && $"{text[..index]} {text[Math.Min(text.Length, index + keyword.Length)..]}"
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .All(word => _polite.IsMatch(word) || word == keyword);
    }

    private static string Normalize(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(text.Length);

        foreach (var character in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(char.IsLetterOrDigit(character) ? char.ToLowerInvariant(character) : ' ');
            }
        }

        return Spaces().Replace(builder.ToString(), " ").Trim();
    }

    // The text comes from outside, so no expression may take long on it.
    private static Regex Phrase(string pattern)
        => new($@"(?<!\w)(?:{pattern})", RegexOptions.CultureInvariant | RegexOptions.Compiled | RegexOptions.ExplicitCapture, TimeSpan.FromSeconds(1));

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Spaces();
}
