using System.Text.Json.Nodes;
using CrestApps.OrchardCore.ContentFields.Taxonomies;
using OrchardCore;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Learning.Core.Services;

/// <summary>
/// Finds and adds course categories in a taxonomy's stored terms (<c>TaxonomyPart.Terms</c>, children under each
/// term's <c>Terms</c>), the way Orchard Core keeps them.
/// </summary>
public static class CourseCategoryTerms
{
    /// <summary>
    /// Finds a category, or adds it. One name is looked for anywhere in the tree (the first in tree order), and added at
    /// the top when no term has it; a path of names is followed from the top, adding the levels that are missing. Names
    /// are compared without case.
    /// </summary>
    /// <param name="taxonomy">The taxonomy; its JSON changes when a term is added.</param>
    /// <param name="names">The name, or the path of names from the top.</param>
    /// <param name="termContentType">The content type of a term that is added.</param>
    /// <param name="added">Whether a term was added.</param>
    /// <returns>The id of the category, or <see langword="null"/> when no name was given.</returns>
    public static string FindOrAdd(ContentItem taxonomy, IReadOnlyList<string> names, string termContentType, out bool added)
    {
        ArgumentNullException.ThrowIfNull(taxonomy);

        added = false;

        var path = (names ?? []).Select(name => name?.Trim()).Where(name => !string.IsNullOrEmpty(name)).ToList();

        if (path.Count == 0)
        {
            return null;
        }

        if (path.Count == 1 && TaxonomyTermTree.From(taxonomy).Nodes.FirstOrDefault(node => Same(node.Name, path[0])) is { } existing)
        {
            return existing.Id;
        }

        var level = RootTerms(taxonomy);
        string id = null;

        foreach (var name in path)
        {
            var term = level.OfType<JsonObject>().FirstOrDefault(candidate => Same(NameOf(candidate), name));

            if (term is null)
            {
                term = Term(IdGenerator.GenerateId(), name, termContentType);
                level.Add(term);
                added = true;
            }

            id = term["ContentItemId"]?.GetValue<string>();

            if (term["Terms"] is not JsonArray children)
            {
                children = [];
                term["Terms"] = children;
            }

            level = children;
        }

        return id;
    }

    /// <summary>
    /// Adds a category, also when another one has the same name.
    /// </summary>
    /// <param name="taxonomy">The taxonomy; its JSON changes.</param>
    /// <param name="parentId">The category it goes under, or <see langword="null"/> for the top level.</param>
    /// <param name="name">The name.</param>
    /// <param name="termContentType">The content type of a term.</param>
    /// <returns>The id of the category, or <see langword="null"/> when the parent does not exist.</returns>
    public static string Add(ContentItem taxonomy, string parentId, string name, string termContentType)
    {
        ArgumentNullException.ThrowIfNull(taxonomy);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var level = RootTerms(taxonomy);

        if (!string.IsNullOrEmpty(parentId))
        {
            if (TaxonomyTermTree.From(taxonomy).Find(parentId) is not { } parent)
            {
                return null;
            }

            if (parent.Content["Terms"] is not JsonArray children)
            {
                children = [];
                parent.Content["Terms"] = children;
            }

            level = children;
        }

        var id = IdGenerator.GenerateId();

        level.Add(Term(id, name.Trim(), termContentType));

        return id;
    }

    /// <summary>
    /// Gives a category another name.
    /// </summary>
    /// <param name="taxonomy">The taxonomy; its JSON changes.</param>
    /// <param name="categoryId">The category.</param>
    /// <param name="name">The name.</param>
    /// <returns><see langword="true"/> when the category exists.</returns>
    public static bool Rename(ContentItem taxonomy, string categoryId, string name)
    {
        ArgumentNullException.ThrowIfNull(taxonomy);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        if (TaxonomyTermTree.From(taxonomy).Find(categoryId) is not { } category)
        {
            return false;
        }

        category.Content["DisplayText"] = name.Trim();

        if (category.Content["TitlePart"] is JsonObject title)
        {
            title["Title"] = name.Trim();
        }

        return true;
    }

    /// <summary>
    /// Gets a category and every category under it, so choosing a category lists the courses of its sub-categories too.
    /// </summary>
    /// <param name="tree">The categories.</param>
    /// <param name="categoryId">The category.</param>
    /// <returns>The ids, the category first; empty when the category does not exist.</returns>
    public static IReadOnlyList<string> WithDescendants(TaxonomyTermTree tree, string categoryId)
    {
        ArgumentNullException.ThrowIfNull(tree);

        if (tree.Find(categoryId) is null)
        {
            return [];
        }

        return [.. tree.Nodes
            .Where(node => node.Id == categoryId || node.AncestorIds.Contains(categoryId, StringComparer.Ordinal))
            .Select(node => node.Id)];
    }

    private static JsonArray RootTerms(ContentItem taxonomy)
    {
        var content = (JsonObject)taxonomy.Content;

        if (content["TaxonomyPart"] is not JsonObject part)
        {
            part = [];
            content["TaxonomyPart"] = part;
        }

        if (part["Terms"] is not JsonArray terms)
        {
            terms = [];
            part["Terms"] = terms;
        }

        return terms;
    }

    private static string NameOf(JsonObject term)
        => term["DisplayText"]?.GetValue<string>() ?? term["TitlePart"]?["Title"]?.GetValue<string>();

    private static bool Same(string left, string right)
        => string.Equals(left?.Trim(), right?.Trim(), StringComparison.OrdinalIgnoreCase);

    // A term as a taxonomy keeps it: a content item of the term type, with its title.
    private static JsonObject Term(string id, string name, string contentType)
        => new()
        {
            ["ContentItemId"] = id,
            ["ContentItemVersionId"] = IdGenerator.GenerateId(),
            ["ContentType"] = contentType,
            ["DisplayText"] = name,
            ["Latest"] = true,
            ["Published"] = true,
            ["TitlePart"] = new JsonObject { ["Title"] = name },
            ["Terms"] = new JsonArray(),
        };
}
