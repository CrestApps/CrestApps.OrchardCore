// Escapes a value for use in HTML text and in a quoted attribute: all five of & < > " '. The textContent-then-innerHTML
// trick leaves quotes alone, which is safe in text but lets a quote close an attribute, so it is not used here.
export function escapeHtml(value) {
    return String(value === undefined || value === null ? '' : value)
        .replace(/&/g, '&amp;')
        .replace(/</g, '&lt;')
        .replace(/>/g, '&gt;')
        .replace(/"/g, '&quot;')
        .replace(/'/g, '&#39;');
}

// The escaped <optgroup> and <option> markup of a list for a <select>: one group for each name groupOf(item) returns, in
// alphabetical order, with the items in the order they came. Each item has an id, and a name to show if it has one.
export function groupedOptions(items, groupOf) {
    const groups = new Map();

    items.forEach(item => {
        const group = groupOf(item);
        groups.set(group, [...(groups.get(group) || []), item]);
    });

    return [...groups.keys()].sort().map(group => {
        const options = groups.get(group).map(item => `<option value="${escapeHtml(item.id)}">${escapeHtml(item.name || item.id)}</option>`);

        return `<optgroup label="${escapeHtml(group)}">${options.join('')}</optgroup>`;
    }).join('');
}
