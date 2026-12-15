using Microsoft.AspNetCore.Mvc.ViewFeatures;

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
    /// <param name="key">The row's key: its position for a saved row, <see cref="TemplateKey"/> for the template.</param>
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
}
