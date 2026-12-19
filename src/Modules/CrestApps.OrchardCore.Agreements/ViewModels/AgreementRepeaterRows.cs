using System.Globalization;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using OrchardCore.DisplayManagement.ModelBinding;

namespace CrestApps.OrchardCore.Agreements.ViewModels;

/// <summary>
/// The view data of one row of an agreement editor's list (an entitlement, rule, recurring line or milestone), drawn by
/// the row's partial for a saved row and for the shared repeater's template, so a row added in the browser has every
/// field a saved row has. The row's fields are named <c>Rows[key].Field</c> through the view data's field prefix.
/// </summary>
public static class AgreementRepeaterRows
{
    /// <summary>The key the repeater replaces with a new row's key in its template.</summary>
    public const string TemplateKey = "__KEY__";

    /// <summary>The view data entry holding the card's view model, such as its choices.</summary>
    public const string EditorKey = "AgreementRepeater.Editor";

    /// <summary>The view data entry holding the list's field name, such as <c>AgreementCoverage.Rows</c>.</summary>
    public const string ListNameKey = "AgreementRepeater.ListName";

    /// <summary>The view data entry holding the row's key.</summary>
    public const string RowKeyKey = "AgreementRepeater.RowKey";

    /// <summary>The view data entry holding the row's number on the page, from 1; 0 for a new row.</summary>
    public const string NumberKey = "AgreementRepeater.Number";

    /// <summary>
    /// Creates the view data of one row.
    /// </summary>
    /// <typeparam name="TRow">The row's view model.</typeparam>
    /// <param name="parent">The card's view data.</param>
    /// <param name="editor">The card's view model.</param>
    /// <param name="listName">The list's field name.</param>
    /// <param name="key">The row's key: <see cref="KeyOf"/> for a saved row, <see cref="TemplateKey"/> for the template.</param>
    /// <param name="row">The row.</param>
    /// <param name="number">The row's number on the page, from 1; 0 for a new row.</param>
    /// <returns>The row's view data.</returns>
    public static ViewDataDictionary<TRow> For<TRow>(ViewDataDictionary parent, object editor, string listName, string key, TRow row, int number)
    {
        ArgumentNullException.ThrowIfNull(parent);

        var data = new ViewDataDictionary<TRow>(parent, row);
        data.TemplateInfo.HtmlFieldPrefix = $"{listName}[{key}]";
        data[EditorKey] = editor;
        data[ListNameKey] = listName;
        data[RowKeyKey] = key;
        data[NumberKey] = number;

        return data;
    }

    /// <summary>
    /// Gives the key a row is drawn under: the key it was posted under when the page comes back after a refused save,
    /// else its position. A posted row's fields keep their posted values in the model state under that key, so a row
    /// drawn under another row's key would show, and post again, the other row's values.
    /// </summary>
    /// <param name="postedKeys">The keys of the rows kept from the post, in the order they are drawn; empty when the
    /// editor is not shown after a post.</param>
    /// <param name="position">The row's position in the list, from 0.</param>
    /// <returns>The row's key.</returns>
    public static string KeyOf(IReadOnlyList<string> postedKeys, int position)
        => postedKeys is not null && position < postedKeys.Count && !string.IsNullOrEmpty(postedKeys[position])
            ? postedKeys[position]
            : position.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Reads the keys the rows of a list were posted under (the list's <c>.Index</c> fields), in the order the model
    /// binder binds the rows.
    /// </summary>
    /// <param name="updater">The updater of the post.</param>
    /// <param name="listName">The list's field name, such as <c>AgreementCoverage.Rows</c>.</param>
    /// <returns>The keys; empty when the post has none.</returns>
    public static async Task<IReadOnlyList<string>> ReadPostedKeysAsync(IUpdateModel updater, string listName)
    {
        ArgumentNullException.ThrowIfNull(updater);

        var posted = new PostedRowKeys();

        return await updater.TryUpdateModelAsync(posted, listName) ? posted.Index ?? [] : [];
    }

    /// <summary>
    /// Keeps, of the rows posted, the keys of those the card keeps, in order.
    /// </summary>
    /// <typeparam name="TRow">The row's view model.</typeparam>
    /// <param name="rows">The rows posted.</param>
    /// <param name="postedKeys">The keys they were posted under.</param>
    /// <param name="keeps">Whether the card keeps a row.</param>
    /// <returns>The keys of the rows kept.</returns>
    public static IReadOnlyList<string> KeysOfKept<TRow>(IReadOnlyList<TRow> rows, IReadOnlyList<string> postedKeys, Func<TRow, bool> keeps)
    {
        ArgumentNullException.ThrowIfNull(keeps);

        var kept = new List<string>();

        for (var position = 0; position < (rows?.Count ?? 0); position++)
        {
            if (keeps(rows[position]))
            {
                kept.Add(KeyOf(postedKeys, position));
            }
        }

        return kept;
    }

    /// <summary>
    /// The keys of a list's posted rows.
    /// </summary>
    public sealed class PostedRowKeys
    {
        /// <summary>Gets or sets the keys, in the order they were posted.</summary>
        public List<string> Index { get; set; } = [];
    }
}
