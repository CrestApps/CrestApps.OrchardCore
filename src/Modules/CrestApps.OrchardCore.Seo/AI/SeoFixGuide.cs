namespace CrestApps.OrchardCore.Seo.AI;

/// <summary>
/// Says, for each audit check, who can fix a page that fails it and with which tools, so the SEO Expert can act on
/// "fix all findings": it drafts the fixes it can, asks for the facts it must not invent, changes the settings the user
/// may change and names what needs a person.
/// </summary>
internal static class SeoFixGuide
{
    /// <summary>
    /// The assistant can draft the fix alone. Content changes go to drafts.
    /// </summary>
    public const string Assistant = "assistant";

    /// <summary>
    /// The assistant can draft the fix once the user gives facts it must not invent, such as sources or figures.
    /// </summary>
    public const string AssistantWithFacts = "assistantWithFacts";

    /// <summary>
    /// The fix is a settings change, of the site or of the content type, which the assistant can make for a user
    /// allowed to change those settings.
    /// </summary>
    public const string Settings = "settings";

    /// <summary>
    /// The fix needs a person: a decision, the theme, the hosting or a file only a person can choose.
    /// </summary>
    public const string Person = "person";

    private static readonly Dictionary<string, SeoFix> _fixes = new(StringComparer.Ordinal)
    {
        ["content.title"] = new(Assistant, ["updateSeoMetadata"], "Write a unique title of 30 to 60 characters with the focus keyphrase near the start."),
        ["content.meta-description"] = new(Assistant, ["updateSeoMetadata"], "Write a meta description of 70 to 160 characters that holds the focus keyphrase and says what the page offers."),
        ["content.headings"] = new(Assistant, ["proposeContentEdit"], "Fix the outline of the body: one main heading, then subheadings in order without skipped levels."),
        ["content.keyphrase-placement"] = new(Assistant, ["updateSearchOptimization", "updateSeoMetadata", "proposeContentEdit"], "Set a focus keyphrase if the page has none, then use it in the title, the meta description, the first paragraph and a subheading."),
        ["content.keyphrase-density"] = new(Assistant, ["proposeContentEdit"], "Use the focus keyphrase where it reads naturally, or replace some repeats with synonyms. Never stuff keywords."),
        ["content.length"] = new(AssistantWithFacts, ["proposeContentEdit"], "The page needs more substance. Propose the sections to add and ask the user for the facts; never pad the text."),
        ["content.section-length"] = new(Assistant, ["proposeContentEdit"], "Split long sections with descriptive subheadings."),
        ["content.readability"] = new(Assistant, ["proposeContentEdit"], "Shorten long sentences and replace jargon with plain words, keeping the meaning."),
        ["content.internal-links"] = new(Assistant, ["searchForContentItems", "findSeoPages", "proposeContentEdit"], "Find related pages of the site and link to them from the body with descriptive link text."),
        ["content.social-cards"] = new(Person, [], "An editor must pick a share image of at least 1200 x 630 pixels in the page's SEO part."),
        ["answers.question-headings"] = new(Assistant, ["proposeContentEdit", "updateSearchOptimization"], "Phrase some subheadings as the questions readers ask, and save those questions as target questions."),
        ["answers.direct-answer"] = new(Assistant, ["proposeContentEdit"], "Add a paragraph of 40 to 60 words that answers the question on its own right under the heading, and one at the start of the page."),
        ["answers.lists-tables"] = new(Assistant, ["proposeContentEdit"], "Rewrite steps as a numbered list and comparisons as a table."),
        ["generative.cites-sources"] = new(AssistantWithFacts, ["proposeContentEdit"], "Ask the user for the sources that back the claims, then link them. Never invent a source."),
        ["generative.statistics"] = new(AssistantWithFacts, ["proposeContentEdit"], "Ask the user for figures with their source, then add them. Never invent a figure."),
        ["generative.quotations"] = new(AssistantWithFacts, ["proposeContentEdit"], "Ask the user for a quote from a named expert, then add it. Never invent a quote."),
        ["generative.self-contained"] = new(Assistant, ["proposeContentEdit"], "Make each section understandable on its own: name the subject instead of 'it' or 'as said above'."),
        ["generative.dates"] = new(Settings, ["getSchemaOrgOptions", "configureContentTypeSchemaOrg"], "Map datePublished and dateModified in the content type's schema.org settings. Showing the date on the page is a theme change."),
        ["structured-data.valid"] = new(Settings, ["getContentItemStructuredData", "getSchemaOrgOptions", "configureContentTypeSchemaOrg", "setContentItemSchemaOrg"], "Read the page's JSON-LD, then fix the content type's schema.org mapping or the page's own values."),
        ["structured-data.required"] = new(Settings, ["getSchemaOrgOptions", "configureContentTypeSchemaOrg", "setContentItemSchemaOrg"], "Map the missing required properties to fields of the content type, or fill them in on the page."),
        ["structured-data.recommended"] = new(Settings, ["getSchemaOrgOptions", "configureContentTypeSchemaOrg", "setContentItemSchemaOrg"], "Map the missing recommended properties when the content has them."),
        ["structured-data.publisher"] = new(Settings, ["configureSiteStructuredData"], "Ask the user for the logo URL and the URLs of the publisher's profiles on other sites, then save them."),
        ["structured-data.breadcrumbs"] = new(Settings, ["configureSiteStructuredData"], "Turn on breadcrumbs in the site's structured data settings."),
        ["structured-data.author"] = new(Settings, ["getSchemaOrgOptions", "configureContentTypeSchemaOrg", "setContentItemSchemaOrg"], "Map the author property in the content type's schema.org settings, or fill it in on the page."),
        ["structured-data.matches-page"] = new(Settings, ["getSchemaOrgOptions", "configureContentTypeSchemaOrg"], "Map the name or headline to the field the page shows as its title."),
        ["technical.http-status"] = new(Person, [], "A person must find why the page does not answer with status 200: it may be unpublished, redirected or blocked."),
        ["technical.indexable"] = new(Person, [], "'noindex' may be intended. A person decides, then removes it from the page's SEO part."),
        ["technical.canonical"] = new(Person, [], "A person sets the canonical URL in the page's SEO part, or fixes the theme that writes it."),
        ["technical.crawlable-links"] = new(Assistant, ["proposeContentEdit"], "Rewrite links of the body as plain <a href> links. Links in menus or scripts are a theme change for a person."),
        ["technical.link-text"] = new(Assistant, ["proposeContentEdit"], "Replace link texts such as 'click here' with words that say where the link goes."),
        ["technical.image-alt"] = new(Assistant, ["proposeContentEdit"], "Add alt text to the images of the body. Images in media fields get their alt text from an editor."),
        ["technical.viewport"] = new(Person, [], "The theme must write a viewport meta tag."),
        ["technical.html-lang"] = new(Person, [], "The theme or the site's culture settings must set the page language."),
        ["technical.url-slug"] = new(Person, [], "Changing a URL needs a redirect decision by a person. Never change it from chat."),
        ["technical.https"] = new(Person, [], "The site must be served over HTTPS, which is a hosting change."),
        ["technical.server-text"] = new(Person, [], "The page's text must be in the HTML the server sends, which is a theme change."),
        ["ai.crawlers-allowed"] = new(Settings, ["configureAICrawlers"], "Allow AI search and assistant crawlers in the AI crawler settings; training crawlers can stay blocked."),
        ["ai.markdown"] = new(Settings, ["configureLlmsTxt"], "Turn on the Markdown copies of pages in the llms.txt settings."),
        ["ai.llms-txt"] = new(Settings, ["configureLlmsTxt"], "Turn on llms.txt in its settings and give it a summary of the site."),
    };

    /// <summary>
    /// Gets how a failed check is fixed.
    /// </summary>
    /// <param name="checkId">The id of the check.</param>
    /// <returns>The fix; a check the guide does not know, such as one another module adds, needs a person.</returns>
    public static SeoFix Get(string checkId)
        => checkId is not null && _fixes.TryGetValue(checkId, out var fix)
            ? fix
            : new SeoFix(Person, [], "Follow the check's recommendation; no tool fixes this check.");

    /// <summary>
    /// Gets the ids of the checks the guide knows.
    /// </summary>
    internal static IEnumerable<string> KnownCheckIds => _fixes.Keys;
}

/// <summary>
/// How a failed check is fixed.
/// </summary>
/// <param name="By">Who fixes it: <see cref="SeoFixGuide.Assistant"/>, <see cref="SeoFixGuide.AssistantWithFacts"/>,
/// <see cref="SeoFixGuide.Settings"/> or <see cref="SeoFixGuide.Person"/>.</param>
/// <param name="Tools">The tools that make the fix, in the order to use them.</param>
/// <param name="How">What to do.</param>
internal sealed record SeoFix(string By, IReadOnlyList<string> Tools, string How);
