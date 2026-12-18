/*
 * The canvas of the report builder: the Columns, Rows and Filters shelves that fields are dropped on, the sort and row
 * limit, the properties of the selected column or filter, and the visuals of the report.
 */
(function (root) {
    'use strict';

    var designer = root.CrestAppsReportDesigner;
    var ui = designer.ui;
    var h = ui.h;
    var app = designer.app;

    var PILL_MIME = 'application/x-report-pill';

    // The last id given to a field of the properties panel, so each label points to its own field.
    var lastFieldId = 0;

    function newFieldId() {
        lastFieldId++;

        return 'rd-field-' + lastFieldId;
    }

    function dropIndex(zone, event) {
        var pills = Array.prototype.slice.call(zone.querySelectorAll('[data-pill-index]'));

        for (var index = 0; index < pills.length; index++) {
            var box = pills[index].getBoundingClientRect();

            if (event.clientY < box.top || (event.clientY <= box.bottom && event.clientX < box.left + box.width / 2)) {
                return index;
            }
        }

        return pills.length;
    }

    // The shelf a column of the Columns or Rows shelf zone is placed on.
    function shelfName(kind) {
        return kind === 'rows' ? 'Rows' : 'Columns';
    }

    function shelf(kind, title, hint, items, renderPill) {
        var query = app.design.query;
        var zone = h('div', {
            className: 'report-designer-shelf-zone d-flex flex-wrap gap-1 align-items-center',
            dataset: { shelf: kind },
            ondragover: function (event) {
                var types = Array.prototype.slice.call(event.dataTransfer.types || []);

                if (types.indexOf(designer.FIELD_MIME) >= 0 || types.indexOf(PILL_MIME) >= 0) {
                    event.preventDefault();
                    zone.classList.add('is-over');
                }
            },
            ondragleave: function () {
                zone.classList.remove('is-over');
            },
            ondrop: function (event) {
                event.preventDefault();
                zone.classList.remove('is-over');

                var fieldKey = event.dataTransfer.getData(designer.FIELD_MIME);
                var pill = event.dataTransfer.getData(PILL_MIME);
                var index = dropIndex(zone, event);
                var fields = app.fields();

                if (fieldKey && fields[fieldKey]) {
                    if (kind === 'filters') {
                        app.selection = { kind: 'filter', id: designer.addFilter(query, fields[fieldKey]).id };
                    } else {
                        app.selection = { kind: 'column', id: designer.addColumn(query, fields[fieldKey], index, shelfName(kind)).id };
                    }

                    app.changed();

                    return;
                }

                if (!pill) {
                    return;
                }

                var moved = JSON.parse(pill);

                if (kind === 'filters') {
                    if (moved.shelf === 'filters') {
                        designer.move(query.filters, moved.index, moved.index < index ? index - 1 : index);
                        app.changed();

                        return;
                    }

                    var column = query.columns.filter(function (candidate) {
                        return candidate.id === moved.id;
                    })[0];

                    if (column) {
                        app.filterOnColumn(column);
                    }

                    return;
                }

                if (moved.shelf === 'filters') {
                    return;
                }

                // Moving a column later on its own shelf: the drop position counts the column itself.
                var from = moved.shelf === kind ? moved.index : -1;

                designer.placeColumn(query, moved.id, shelfName(kind), from >= 0 && from < index ? index - 1 : index);
                app.changed();
            }
        });

        items.forEach(function (item, index) {
            var pill = renderPill(item, index);

            pill.dataset.pillIndex = String(index);
            pill.setAttribute('draggable', 'true');
            pill.addEventListener('dragstart', function (event) {
                event.dataTransfer.setData(PILL_MIME, JSON.stringify({ shelf: kind, index: index, id: item.id }));
                event.dataTransfer.effectAllowed = 'move';
            });
            zone.appendChild(pill);
        });

        if (!items.length) {
            zone.appendChild(h('span', { className: 'text-muted small' }, hint));
        }

        return h('div', { className: 'report-designer-shelf mb-2' },
            h('div', { className: 'report-designer-shelf-label small fw-semibold text-muted text-uppercase' }, title),
            zone);
    }

    // A pill on a shelf: its label, a badge such as the aggregate, a menu of what can be done with it (also opened by
    // right-clicking the pill), and a button that removes it.
    function pill(label, badge, selected, isMeasure, onSelect, onRemove, onMenu) {
        var tone = isMeasure ? 'btn-success' : 'btn-primary';

        return h('span', {
            className: 'report-designer-pill btn-group btn-group-sm' + (selected ? ' is-selected' : '') + (isMeasure ? ' is-measure' : ''),
            oncontextmenu: onMenu ? function (event) {
                event.preventDefault();
                onMenu(event.clientX, event.clientY);
            } : null
        },
        h('button', { type: 'button', className: 'btn ' + tone, onclick: onSelect },
            badge ? h('span', { className: 'badge text-bg-light me-1' }, badge) : null, label),
        onMenu ? h('button', {
            type: 'button',
            className: 'btn ' + tone + ' rd-pill-menu',
            title: app.t('Column options'),
            'aria-label': app.t('Column options') + ': ' + label,
            'aria-haspopup': 'true',
            onclick: function (event) {
                var box = event.currentTarget.getBoundingClientRect();

                onMenu(box.left, box.bottom + 2);
            }
        }, ui.icon('fa-caret-down')) : null,
        h('button', { type: 'button', className: 'btn ' + tone, 'aria-label': app.t('Remove') + ': ' + label, onclick: onRemove }, ui.icon('fa-xmark')));
    }

    // Adds a filter on a column and selects it: a dimension filters the rows, and a measure the result, under the
    // column's header.
    app.filterOnColumn = function (column) {
        var described = app.columns().filter(function (candidate) {
            return candidate.id === column.id;
        })[0];
        var filter = designer.addColumnFilter(app.design.query, described ? Object.assign({}, column, { label: column.label || described.label }) : column, app.fields()[column.field]);

        if (filter) {
            app.selection = { kind: 'filter', id: filter.id };
            app.changed();
        }
    };

    // The names of the quick table calculations a column can show its values as.
    function showAsLabel(value) {
        switch (value) {
            case 'PercentOfTotal':
                return app.t('Percent of total');
            case 'RunningTotal':
                return app.t('Running total');
            case 'DifferenceFromPrevious':
                return app.t('Difference from previous');
            case 'PercentDifference':
                return app.t('Percent difference from previous');
            case 'Rank':
                return app.t('Rank');
            default:
                return app.t('Value');
        }
    }

    // The names of the directions a calculation is computed along.
    function directionLabel(value) {
        switch (value) {
            case 'Across':
                return app.t('Across the columns');
            case 'Table':
                return app.t('Over the whole table');
            default:
                return app.t('Down the rows');
        }
    }

    // The menu of a column pill: group by it or aggregate it, transform it, show it as a calculation, sort by it, filter
    // on it, move it to the other shelf, change its format and colors, hide or remove it.
    app.columnMenu = function (column, x, y) {
        var query = app.design.query;
        var fields = app.fields();
        var field = fields[column.field] || { dataType: 'Text', label: column.field };
        var labels = app.config.aggregateLabels;
        var transforms = app.config.transformLabels;
        var aggregate = column.aggregate || 'None';
        var set = function (name, value) {
            return function () {
                column[name] = value;
                app.changed();
            };
        };
        var sort = (query.sorts || []).filter(function (candidate) {
            return candidate.columnId === column.id;
        })[0];
        var other = designer.shelfOf(column) === 'Rows' ? 'Columns' : 'Rows';
        var items = [{ header: designer.columnLabel(column, field, labels) }];

        if (!field.isAggregate) {
            items.push(
                { label: app.t('Dimension'), checked: aggregate === 'None', action: set('aggregate', 'None') },
                {
                    label: app.t('Measure'),
                    checked: aggregate !== 'None',
                    items: designer.aggregatesFor(field.dataType).filter(function (value) {
                        return value !== 'None';
                    }).map(function (value) {
                        return { label: labels[value] || value, checked: aggregate === value, action: set('aggregate', value) };
                    })
                });
        }

        var transformChoices = designer.transformsFor(field.dataType);

        if (transformChoices.length > 1) {
            items.push({
                label: app.t('Transform'),
                items: transformChoices.map(function (value) {
                    return { label: transforms[value] || value, checked: (column.transform || 'None') === value, action: set('transform', value) };
                })
            });
        }

        var described = app.columns().filter(function (candidate) {
            return candidate.id === column.id;
        })[0];

        if (designer.canShowAs(described, app.columns())) {
            var showAs = column.showAs || 'Value';

            items.push({
                label: app.t('Show as'),
                icon: 'fa-percent',
                items: designer.SHOW_AS.map(function (value) {
                    return { label: showAsLabel(value), checked: showAs === value, action: function () {
                        designer.setShowAs(column, value);
                        app.changed();
                    } };
                })
            });

            if (showAs !== 'Value') {
                items.push({
                    label: app.t('Compute along'),
                    items: designer.SHOW_AS_DIRECTIONS.map(function (value) {
                        return { label: directionLabel(value), checked: (column.showAsDirection || 'Down') === value, action: function () {
                            designer.setShowAs(column, showAs, value);
                            app.changed();
                        } };
                    })
                });
            }
        }

        items.push(
            { divider: true },
            { label: app.t('Sort ascending'), icon: 'fa-arrow-up-short-wide', checked: !!sort && !sort.descending, action: function () {
                designer.sortBy(query, column.id, false);
                app.changed();
            } },
            { label: app.t('Sort descending'), icon: 'fa-arrow-down-wide-short', checked: !!sort && sort.descending, action: function () {
                designer.sortBy(query, column.id, true);
                app.changed();
            } },
            fields[column.field] ? { label: app.t('Filter on this field'), icon: 'fa-filter', action: function () {
                app.filterOnColumn(column);
            } } : null,
            { divider: true },
            { label: other === 'Rows' ? app.t('Move to Rows') : app.t('Move to Columns'), icon: other === 'Rows' ? 'fa-grip-lines' : 'fa-grip-lines-vertical', action: function () {
                designer.placeColumn(query, column.id, other);
                app.changed();
            } },
            { label: app.t('Format and colors…'), icon: 'fa-palette', action: function () {
                app.select('column', column.id);
            } },
            { label: app.t('Link…'), icon: 'fa-link', checked: !!(column.link && column.link.url), action: function () {
                app.select('column', column.id);
                app.focusLinkEditor = true;
            } },
            { label: app.t('Hide from tables'), checked: !!column.hidden, action: set('hidden', !column.hidden) },
            { divider: true },
            { label: app.t('Remove'), icon: 'fa-xmark', action: function () {
                designer.removeColumn(app.design, column.id);
                app.selection = null;
                app.changed();
            } });

        ui.menu(items, x, y);
    };

    app.renderShelves = function () {
        var target = app.elements.shelves;
        var query = app.design.query;
        var fields = app.fields();
        var columns = app.columns();
        var selection = app.selection || {};

        ui.clear(target);

        if (query.dataSets.length > 1) {
            target.appendChild(h('div', { className: 'report-designer-shelf mb-2' },
                h('div', { className: 'report-designer-shelf-label small fw-semibold text-muted text-uppercase' }, app.t('Joins')),
                h('div', { className: 'report-designer-shelf-zone rd-joins-zone d-flex flex-wrap gap-1 align-items-center' }, query.dataSets.slice(1).map(function (dataSet) {
                    var summary = app.joinSummary(dataSet.alias);
                    var join = designer.findJoin(query, dataSet.alias) || { type: 'Inner' };
                    var selected = selection.kind === 'join' && selection.id === dataSet.alias;

                    return h('button', {
                        type: 'button',
                        className: 'btn btn-sm rd-join-pill ' + (summary.complete ? 'btn-outline-primary' : 'btn-outline-danger') + (selected ? ' active' : ''),
                        title: summary.complete ? summary.text : app.t('Add the columns that must match.'),
                        onclick: function () {
                            app.editJoin(dataSet.alias);
                        }
                    }, ui.icon(summary.complete ? 'fa-link' : 'fa-link-slash'), ' ',
                    h('span', { className: 'fw-semibold' }, app.dataSetLabel(dataSet.alias)), ' ',
                    h('span', { className: 'badge text-bg-light' }, app.config.joinLabels[join.type] || join.type),
                    summary.complete ? h('span', { className: 'small ms-1 rd-join-summary' }, summary.text) : h('span', { className: 'small ms-1' }, app.t('Not joined yet')));
                }))));
        }

        var columnPill = function (column) {
            var index = query.columns.indexOf(column);
            var aggregate = column.aggregate && column.aggregate !== 'None' ? app.config.aggregateLabels[column.aggregate] || column.aggregate : null;
            // A column without a header of its own is named after its calculation; one with its own header gets a badge.
            var calculation = column.label ? designer.showAsBadge(column) : null;

            if (calculation) {
                aggregate = aggregate ? aggregate + ' ' + calculation : calculation;
            }

            return pill(columns[index].label, aggregate, selection.kind === 'column' && selection.id === column.id, columns[index].isMeasure, function () {
                app.select('column', column.id);
            }, function () {
                designer.removeColumn(app.design, column.id);
                app.selection = null;
                app.changed();
            }, function (x, y) {
                app.columnMenu(column, x, y);
            });
        };

        target.appendChild(shelf('columns', app.t('Columns'), app.t('Drag fields here. Numbers are summed; add a dimension to group them.'), designer.shelfColumns(query, 'Columns'), columnPill));
        target.appendChild(shelf('rows', app.t('Rows'), app.t('Drag dimensions here to head the rows. The dimensions on Columns then spread across the top.'), designer.shelfColumns(query, 'Rows'), columnPill));

        target.appendChild(shelf('filters', app.t('Filters'), app.t('Drag fields here to filter the data.'), query.filters, function (filter) {
            var label = filter.label || (filter.stage === 'Result'
                ? (columns.filter(function (column) {
                    return column.id === filter.field;
                })[0] || {}).label
                : (fields[filter.field] || {}).label) || filter.field;

            return pill(label, filter.exposed ? app.t('Viewer') : null, selection.kind === 'filter' && selection.id === filter.id, false, function () {
                app.select('filter', filter.id);
            }, function () {
                query.filters = query.filters.filter(function (other) {
                    return other.id !== filter.id;
                });
                app.selection = null;
                app.changed();
            });
        }));

        var sorts = h('div', { className: 'd-flex flex-wrap gap-1 align-items-center' });

        query.sorts.forEach(function (sort, index) {
            var column = columns.filter(function (candidate) {
                return candidate.id === sort.columnId;
            })[0];

            sorts.appendChild(h('span', { className: 'btn-group btn-group-sm' },
                h('button', { type: 'button', className: 'btn btn-outline-secondary', title: app.t('Change direction'), onclick: function () {
                    sort.descending = !sort.descending;
                    app.changed();
                } }, ui.icon(sort.descending ? 'fa-arrow-down-wide-short' : 'fa-arrow-up-short-wide'), ' ', column ? column.label : sort.columnId),
                h('button', { type: 'button', className: 'btn btn-outline-secondary', 'aria-label': app.t('Remove'), onclick: function () {
                    query.sorts.splice(index, 1);
                    app.changed();
                } }, ui.icon('fa-xmark'))));
        });

        var unsorted = columns.filter(function (column) {
            return !query.sorts.some(function (sort) {
                return sort.columnId === column.id;
            });
        });

        if (unsorted.length) {
            sorts.appendChild(ui.select([{ value: '', text: app.t('Add sort…') }].concat(unsorted.map(function (column) {
                return { value: column.id, text: column.label };
            })), '', {
                className: 'form-select form-select-sm w-auto',
                'aria-label': app.t('Add sort'),
                onchange: function (event) {
                    if (event.target.value) {
                        query.sorts.push({ columnId: event.target.value, descending: false });
                        app.changed();
                    }
                }
            }));
        }

        target.appendChild(h('div', { className: 'd-flex flex-wrap gap-3 align-items-center mt-2' },
            h('div', { className: 'd-flex gap-2 align-items-center' }, h('span', { className: 'small fw-semibold text-muted text-uppercase' }, app.t('Sort')), sorts),
            h('div', { className: 'd-flex gap-2 align-items-center' },
                h('label', { className: 'small fw-semibold text-muted text-uppercase', for: 'report-designer-limit' }, app.t('Top rows')),
                h('input', {
                    id: 'report-designer-limit',
                    type: 'number',
                    min: '1',
                    className: 'form-control form-control-sm w-auto',
                    value: query.limit == null ? '' : String(query.limit),
                    placeholder: app.t('All'),
                    onchange: function (event) {
                        var value = parseInt(event.target.value, 10);

                        query.limit = value > 0 ? value : null;
                        app.changed({ render: false });
                    }
                }))));
    };

    function labelled(text, control, hint) {
        var attrs = { className: 'form-label small mb-1' };
        var fields = !control || !control.tagName ? []
            : /^(INPUT|SELECT|TEXTAREA)$/.test(control.tagName) ? [control]
                : control.querySelectorAll('input:not([type="hidden"]), select, textarea');

        if (fields.length === 1 && !fields[0].hasAttribute('aria-label')) {
            fields[0].id = fields[0].id || newFieldId();
            attrs.for = fields[0].id;
        } else if (fields.length > 1 && !control.hasAttribute('role')) {
            // Several fields under one label, such as the two ends of a range.
            control.setAttribute('role', 'group');
            control.setAttribute('aria-label', text);
        }

        return h('div', { className: 'mb-2' },
            h('label', attrs, text),
            control,
            hint ? h('div', { className: 'form-text' }, hint) : null);
    }

    function check(text, value, onChange, hint) {
        var id = newFieldId();

        return h('div', { className: 'form-check mb-2' },
            h('input', { type: 'checkbox', className: 'form-check-input', id: id, checked: !!value, onchange: function (event) {
                onChange(event.target.checked);
            } }),
            h('label', { className: 'form-check-label', for: id }, text),
            hint ? h('span', { className: 'hint dashed' }, hint) : null);
    }

    function textInput(value, onChange, attrs) {
        return h('input', Object.assign({
            type: 'text',
            className: 'form-control form-control-sm',
            value: value || '',
            onchange: function (event) {
                onChange(event.target.value.trim() || null);
            }
        }, attrs || {}));
    }

    // The common formats offered next to a column's format, by what the column holds. The examples are those of the
    // en-US culture; the report uses the site's culture.
    function numberFormats() {
        return [
            ['N0', app.t('Whole number, such as 1,235')],
            ['N2', app.t('Two decimals, such as 1,234.57')],
            ['C2', app.t('Currency, such as $1,234.57')],
            ['P1', app.t('Percentage of a fraction, such as 0.123 as 12.3%')],
            ['0.0', app.t('One decimal without separators, such as 1234.6')]
        ];
    }

    function dateFormats() {
        return [
            ['d', app.t('Short date, such as 10/9/2026')],
            ['yyyy-MM-dd', app.t('Year, month and day, such as 2026-10-09')],
            ['MMM yyyy', app.t('Month and year, such as Oct 2026')],
            ['dddd', app.t('Day of the week, such as Friday')],
            ['g', app.t('Date and time, such as 10/9/2026 2:30 PM')],
            ['HH:mm', app.t('Time of day, such as 14:30')]
        ];
    }

    // The format box of a column, with a help button that lists common formats; picking one fills the box.
    function formatEditor(column, field) {
        var dataType = field.dataType;
        var counts = column.aggregate === 'Count' || column.aggregate === 'CountDistinct';
        var numbers = counts || dataType === 'Integer' || dataType === 'Decimal' || column.transform === 'Length';
        var dates = !counts && (dataType === 'Date' || dataType === 'DateTime');
        var groups = [];

        if (numbers || !dates) {
            groups.push({ title: app.t('Numbers'), formats: numberFormats() });
        }

        if (dates || !numbers) {
            groups.push({ title: app.t('Dates and times'), formats: dateFormats() });
        }

        var input = textInput(column.format, function (value) {
            column.format = value;
            app.changed({ render: false });
        }, { placeholder: 'N2, C2, P1, yyyy-MM-dd', list: 'report-designer-formats', 'aria-label': app.t('Format') });
        var panelId = 'rd-format-help-' + column.id;
        var panel = h('div', { className: 'rd-format-help card card-body p-2 mt-1 d-none', id: panelId });
        var button = h('button', {
            type: 'button',
            className: 'btn btn-outline-secondary',
            title: app.t('Common formats'),
            'aria-label': app.t('Common formats'),
            'aria-expanded': 'false',
            'aria-controls': panelId,
            onclick: function () {
                var open = panel.classList.toggle('d-none') === false;

                button.setAttribute('aria-expanded', open ? 'true' : 'false');
            }
        }, ui.icon('fa-circle-question'));

        groups.forEach(function (group) {
            panel.appendChild(h('div', { className: 'small fw-semibold text-muted mb-1' }, group.title));
            group.formats.forEach(function (format) {
                panel.appendChild(h('button', {
                    type: 'button',
                    className: 'rd-format-option btn btn-sm btn-link text-start text-decoration-none d-flex gap-2 w-100 p-1',
                    onclick: function () {
                        column.format = format[0];
                        input.value = format[0];
                        panel.classList.add('d-none');
                        button.setAttribute('aria-expanded', 'false');
                        app.changed({ render: false });
                    }
                }, h('code', { className: 'text-nowrap' }, format[0]), h('span', { className: 'text-body' }, format[1])));
            });
        });

        return h('div', null, h('div', { className: 'input-group input-group-sm' }, input, button), panel);
    }

    // A color box: the chosen color, which opens a palette of common colors with a custom color and None.
    function colorPicker(value, onChange, label) {
        var choose = function (color) {
            ui.closeMenu();
            onChange(color ? String(color).toUpperCase() : null);
        };

        return h('button', {
            type: 'button',
            className: 'btn btn-sm btn-outline-secondary rd-color-button d-inline-flex align-items-center gap-1',
            title: label,
            'aria-label': label + ': ' + (value || app.t('None')),
            onclick: function (event) {
                var box = event.currentTarget.getBoundingClientRect();
                var custom = h('input', {
                    type: 'color',
                    className: 'form-control form-control-color form-control-sm',
                    value: /^#[0-9A-Fa-f]{6}$/.test(value || '') ? value : '#0D6EFD',
                    'aria-label': app.t('Custom color'),
                    onchange: function (changeEvent) {
                        choose(changeEvent.target.value);
                    }
                });

                ui.popup(h('div', { className: 'dropdown-menu show rd-palette p-2 shadow-sm' },
                    h('div', { className: 'rd-swatches' }, designer.COLOR_SWATCHES.map(function (color) {
                        return h('button', {
                            type: 'button',
                            className: 'rd-swatch' + (value && value.toUpperCase() === color ? ' is-selected' : ''),
                            style: { backgroundColor: color },
                            title: color,
                            'aria-label': color,
                            onclick: function () {
                                choose(color);
                            }
                        });
                    })),
                    h('div', { className: 'd-flex align-items-center gap-2 mt-2' },
                        h('label', { className: 'small mb-0' }, app.t('Custom color')), custom,
                        h('button', { type: 'button', className: 'btn btn-sm btn-link ms-auto p-0', onclick: function () {
                            choose(null);
                        } }, app.t('None')))), box.left, box.bottom + 2);
            }
        }, h('span', { className: 'rd-color-chip' + (value ? '' : ' is-empty'), style: value ? { backgroundColor: value } : null }),
        h('span', { className: 'small' }, value || app.t('None')));
    }

    function targetSelect(value, onChange) {
        return ui.select([
            { value: 'Background', text: app.t('Fill the cell') },
            { value: 'Text', text: app.t('Color the text') }
        ], value || 'Background', {
            className: 'form-select form-select-sm w-auto',
            'aria-label': app.t('Paint'),
            onchange: function (event) {
                onChange(event.target.value);
            }
        });
    }

    // The value boxes of a color rule, by how many values its operator takes.
    function ruleValues(rule, dataType) {
        var arity = designer.valueArity(rule.operator);
        var type = designer.isTemporal(dataType) ? (dataType === 'DateTime' ? 'datetime-local' : 'date') : (designer.isNumeric(dataType) ? 'number' : 'text');
        var input = function (index, placeholder) {
            return h('input', {
                type: type,
                step: type === 'number' ? 'any' : null,
                className: 'form-control form-control-sm',
                value: (rule.values || [])[index] || '',
                placeholder: placeholder,
                'aria-label': placeholder || app.t('Value'),
                onchange: function (event) {
                    var values = (rule.values || []).slice();

                    while (values.length <= index) {
                        values.push('');
                    }

                    values[index] = event.target.value;
                    rule.values = values;
                    app.changed({ render: false });
                }
            });
        };

        if (arity === 0) {
            return null;
        }

        if (arity === 2) {
            return h('div', { className: 'd-flex gap-1' }, input(0, app.t('From')), input(1, app.t('To')));
        }

        return input(0, app.t('Value'));
    }

    // The colors of a column: its header, every cell, a color scale over its numbers, and rules that color the cells
    // whose value meets a condition, such as red below 20, orange up to 50 and green from 50.
    function colorProperties(column, dataType) {
        var colors = column.colors || {};
        var numeric = designer.isNumeric(dataType);
        var update = function (apply, render) {
            apply(designer.ensureColors(column));
            designer.pruneColors(column);
            app.changed({ render: render !== false });
        };
        var colorRow = function (text, name) {
            return h('div', { className: 'd-flex align-items-center justify-content-between gap-2 mb-1' },
                h('span', { className: 'small' }, text),
                colorPicker(colors[name], function (value) {
                    update(function (target) {
                        target[name] = value;
                    });
                }, text));
        };
        var parts = [
            h('div', { className: 'small fw-semibold text-muted text-uppercase mt-3 mb-1 border-top pt-2' }, app.t('Colors')),
            colorRow(app.t('Header text'), 'headerColor'),
            colorRow(app.t('Header fill'), 'headerBackgroundColor'),
            colorRow(app.t('Cell text'), 'color'),
            colorRow(app.t('Cell fill'), 'backgroundColor')
        ];

        if (numeric) {
            var scale = colors.scale;
            var presetOf = function () {
                var match = '';

                Object.keys(designer.COLOR_SCALES).forEach(function (name) {
                    var preset = designer.COLOR_SCALES[name];

                    if (scale && scale.lowColor === preset[0] && (scale.midColor || null) === preset[1] && scale.highColor === preset[2]) {
                        match = name;
                    }
                });

                return scale ? (match || 'Custom') : '';
            };

            parts.push(labelled(app.t('Color scale'), ui.select([
                { value: '', text: app.t('None') },
                { value: 'RedToGreen', text: app.t('Red, yellow, green (low to high)') },
                { value: 'GreenToRed', text: app.t('Green, yellow, red (low to high)') },
                { value: 'WhiteToBlue', text: app.t('White to blue') },
                { value: 'WhiteToRed', text: app.t('White to red') },
                { value: 'Custom', text: app.t('Custom') }
            ], presetOf(), {
                onchange: function (event) {
                    var name = event.target.value;

                    update(function (target) {
                        if (!name) {
                            target.scale = null;

                            return;
                        }

                        var preset = designer.COLOR_SCALES[name] || [(scale && scale.lowColor) || '#FFFFFF', null, (scale && scale.highColor) || '#6EA8FE'];

                        target.scale = { lowColor: preset[0], midColor: preset[1], highColor: preset[2], target: (scale && scale.target) || 'Background' };
                    });
                }
            }), app.t('Shades each number from the low color at the smallest value to the high color at the largest.')));

            if (scale) {
                parts.push(h('div', { className: 'd-flex flex-wrap align-items-center gap-1 mb-2' },
                    colorPicker(scale.lowColor, function (value) {
                        update(function (target) {
                            target.scale.lowColor = value || '#FFFFFF';
                        });
                    }, app.t('Low')),
                    colorPicker(scale.midColor, function (value) {
                        update(function (target) {
                            target.scale.midColor = value;
                        });
                    }, app.t('Middle')),
                    colorPicker(scale.highColor, function (value) {
                        update(function (target) {
                            target.scale.highColor = value || '#6EA8FE';
                        });
                    }, app.t('High')),
                    targetSelect(scale.target, function (value) {
                        update(function (target) {
                            target.scale.target = value;
                        });
                    })));
            }
        }

        var rules = colors.rules || [];
        var list = h('div', { className: 'rd-color-rules' });

        rules.forEach(function (rule, index) {
            list.appendChild(h('div', { className: 'rd-color-rule border rounded p-1 mb-1' },
                h('div', { className: 'd-flex gap-1 mb-1' },
                    ui.select(designer.colorOperatorsFor(dataType).map(function (value) {
                        return { value: value, text: app.config.operatorLabels[value] || value };
                    }), rule.operator, {
                        'aria-label': app.t('Condition'),
                        onchange: function (event) {
                            rule.operator = event.target.value;
                            app.changed();
                        }
                    }),
                    h('button', { type: 'button', className: 'btn btn-sm btn-link text-reset p-0 px-1', 'aria-label': app.t('Move up'), disabled: index === 0, onclick: function () {
                        designer.move(rules, index, index - 1);
                        app.changed();
                    } }, ui.icon('fa-arrow-up')),
                    h('button', { type: 'button', className: 'btn btn-sm btn-link text-reset p-0 px-1', 'aria-label': app.t('Remove'), onclick: function () {
                        update(function (target) {
                            target.rules.splice(index, 1);
                        });
                    } }, ui.icon('fa-xmark'))),
                ruleValues(rule, dataType),
                h('div', { className: 'd-flex align-items-center gap-1 mt-1' },
                    colorPicker(rule.color, function (value) {
                        rule.color = value || rule.color;
                        app.changed();
                    }, app.t('Color')),
                    targetSelect(rule.target, function (value) {
                        rule.target = value;
                        app.changed({ render: false });
                    }))));
        });

        parts.push(labelled(app.t('Color rules'), h('div', null,
            rules.length ? list : h('div', { className: 'form-text mt-0 mb-1' }, app.t('Color the cells whose value meets a condition. The first rule a value meets wins.')),
            h('div', { className: 'd-flex flex-wrap gap-1' },
                h('button', { type: 'button', className: 'btn btn-sm btn-outline-primary', onclick: function () {
                    update(function (target) {
                        target.rules.push({ operator: numeric ? 'LessThan' : 'Equals', values: [''], color: '#F8D7DA', target: 'Background' });
                    });
                } }, ui.icon('fa-plus'), ' ', app.t('Add rule')),
                numeric ? h('button', { type: 'button', className: 'btn btn-sm btn-outline-primary', title: app.t('Red below a value, orange between two values, green from the second value.'), onclick: function () {
                    designer.addTrafficLightRules(column);
                    app.changed();
                } }, ui.icon('fa-traffic-light'), ' ', app.t('Add red, orange, green')) : null))));

        return parts;
    }

    function columnProperties(column) {
        var field = app.fields()[column.field] || { dataType: 'Text', label: column.field };
        var labels = app.config.aggregateLabels;
        var transforms = app.config.transformLabels;
        var described = app.columns().filter(function (candidate) {
            return candidate.id === column.id;
        })[0];

        return [
            h('div', { className: 'small text-muted mb-2' }, app.t('Field') + ': ', h('code', null, column.field)),
            labelled(app.t('Shelf'), ui.select([
                { value: 'Columns', text: app.t('Columns') },
                { value: 'Rows', text: app.t('Rows') }
            ], designer.shelfOf(column), {
                onchange: function (event) {
                    designer.placeColumn(app.design.query, column.id, event.target.value);
                    app.changed();
                }
            }), app.t('Dimensions on Rows head the rows; dimensions on Columns then spread across the top.')),
            labelled(app.t('Header'), textInput(column.label, function (value) {
                column.label = value;
                app.changed();
            }, { placeholder: designer.columnLabel(column, field, labels), maxlength: '200' })),
            field.isAggregate ? null : labelled(app.t('Aggregate'), ui.select(designer.aggregatesFor(field.dataType).map(function (value) {
                return { value: value, text: labels[value] || value };
            }), column.aggregate || 'None', {
                onchange: function (event) {
                    column.aggregate = event.target.value;
                    app.changed();
                }
            }), app.t('Pick None to group the result by this column.')),
            labelled(app.t('Transform'), ui.select(designer.transformsFor(field.dataType).map(function (value) {
                return { value: value, text: transforms[value] || value };
            }), column.transform || 'None', {
                onchange: function (event) {
                    column.transform = event.target.value;
                    app.changed();
                }
            })),
            labelled(app.t('Format'), formatEditor(column, field), app.t('How values are shown. Click the question mark for common formats.')),
            designer.canShowAs(described, app.columns()) ? labelled(app.t('Show as'), ui.select(designer.SHOW_AS.map(function (value) {
                return { value: value, text: showAsLabel(value) };
            }), column.showAs || 'Value', {
                onchange: function (event) {
                    designer.setShowAs(column, event.target.value);
                    app.changed();
                }
            }), app.t('A quick table calculation over the values each table and chart shows. Totals rows keep the plain totals.')) : null,
            designer.canShowAs(described, app.columns()) && column.showAs ? labelled(app.t('Compute along'), ui.select(designer.SHOW_AS_DIRECTIONS.map(function (value) {
                return { value: value, text: directionLabel(value) };
            }), column.showAsDirection || 'Down', {
                onchange: function (event) {
                    designer.setShowAs(column, column.showAs, event.target.value);
                    app.changed();
                }
            }), app.t('The values it runs over: down each column, across each row, or every cell. In a chart, the series are its columns.')) : null,
            check(app.t('Hide from tables'), column.hidden, function (value) {
                column.hidden = value;
                app.changed({ render: false });
            }, app.t('A hidden column still groups the data and can feed charts.')),
            colorProperties(column, described ? described.dataType : field.dataType),
            linkProperties(column)
        ];
    }

    // The link of a column, like a URL action in Tableau: the address and the text are templates, with {value} for the
    // cell's value and {columnId} for another column of the row, so a name can open its record or an address mail it.
    function linkProperties(column) {
        var link = column.link || null;
        var preset = designer.linkPreset(link);
        var ids = app.columns().map(function (candidate) {
            return candidate.id;
        }).filter(function (id) {
            return id !== column.id;
        });
        var update = function (apply, render) {
            column.link = column.link || { url: null, text: null, openInNewTab: false };
            apply(column.link);

            if (!column.link.url) {
                column.link = null;
            }

            app.changed({ render: render !== false });
        };
        var urlInput = textInput(link ? link.url : '', function (value) {
            update(function (target) {
                target.url = value;
            });
        }, { placeholder: '/Admin/Contents/ContentItems/{orderId}/Edit', maxlength: '2000', 'aria-label': app.t('Link address') });
        var parts = [
            h('div', { className: 'small fw-semibold text-muted text-uppercase mt-3 mb-1 border-top pt-2', id: 'rd-link-' + column.id }, app.t('Link')),
            labelled(app.t('Cells link to'), ui.select([
                { value: '', text: app.t('Nothing') },
                { value: 'Url', text: app.t('The web address in the cell') },
                { value: 'Email', text: app.t('An email to the address in the cell') },
                { value: 'Phone', text: app.t('A call to the number in the cell') },
                { value: 'Custom', text: app.t('An address I write') }
            ], preset, {
                onchange: function (event) {
                    var name = event.target.value;

                    update(function (target) {
                        target.url = name === 'Custom' ? ((link && preset === 'Custom' && link.url) || '/{value}') : (designer.LINK_PRESETS[name] || null);
                    });
                }
            }), app.t('Turns each value into a link, like a URL action in Tableau.'))
        ];

        if (preset) {
            parts.push(
                labelled(app.t('Address'), urlInput, app.t('Use {value} for this cell, or {id} for another column of the row, even a hidden one. Values are encoded, unless the whole address is one placeholder. Only site paths and http, https, mailto and tel addresses become links.')),
                ids.length ? h('div', { className: 'd-flex flex-wrap gap-1 mb-2' }, ids.map(function (id) {
                    return h('button', {
                        type: 'button',
                        className: 'btn btn-sm btn-outline-secondary py-0',
                        title: app.t('Add this column to the address'),
                        onclick: function () {
                            update(function (target) {
                                target.url = (target.url || '') + '{' + id + '}';
                            });
                        }
                    }, '{' + id + '}');
                })) : null,
                labelled(app.t('Link text'), textInput(link ? link.text : '', function (value) {
                    update(function (target) {
                        target.text = value;
                    });
                }, { placeholder: app.t('The cell value'), maxlength: '2000' }), app.t('Leave empty to show the cell value. Placeholders show values as the report shows them.')),
                check(app.t('Open in a new tab'), link && link.openInNewTab, function (value) {
                    update(function (target) {
                        target.openInNewTab = value;
                    }, false);
                }));
        }

        if (app.focusLinkEditor) {
            app.focusLinkEditor = false;
            root.setTimeout(function () {
                var heading = root.document.getElementById('rd-link-' + column.id);

                if (heading && heading.scrollIntoView) {
                    heading.scrollIntoView({ block: 'start' });
                }
            }, 0);
        }

        return parts;
    }

    app.periodLabel = function (days) {
        switch (days) {
            case '':
                return app.t('All time');
            case '1':
                return app.t('Today');
            case '365':
                return app.t('Last 12 months');
            case 'previous:day':
                return app.t('Yesterday');
            case 'this:week':
                return app.t('This week');
            case 'todate:week':
                return app.t('Week to date');
            case 'previous:week':
                return app.t('Last week');
            case 'last:4:week':
                return app.t('Last 4 weeks');
            case 'last:6:week':
                return app.t('Last 6 weeks');
            case 'this:month':
                return app.t('This month');
            case 'todate:month':
                return app.t('Month to date');
            case 'previous:month':
                return app.t('Last month');
            case 'last:3:month':
                return app.t('Last 3 months');
            case 'last:6:month':
                return app.t('Last 6 months');
            case 'this:quarter':
                return app.t('This quarter');
            case 'todate:quarter':
                return app.t('Quarter to date');
            case 'previous:quarter':
                return app.t('Last quarter');
            case 'this:year':
                return app.t('This year');
            case 'todate:year':
                return app.t('Year to date');
            case 'previous:year':
                return app.t('Last year');
            default:
                return /^[0-9]+$/.test(days) ? app.t('Last') + ' ' + days + ' ' + app.t('days') : otherPeriodLabel(days);
        }
    };

    // The name of a period token the list doesn't offer, such as one a recipe set: "Last 2 quarters", "Next month".
    function otherPeriodLabel(value) {
        var period = designer.parsePeriod(value);

        if (!period) {
            return value;
        }

        if (period.counted) {
            var units = { day: 'days', week: 'weeks', month: 'months', quarter: 'quarters', year: 'years' };

            return app.t(period.kind === 'next' ? 'Next' : 'Last') + ' ' + period.count + ' ' + app.t(units[period.unit]);
        }

        if (period.kind === 'next') {
            return app.t({ day: 'Tomorrow', week: 'Next week', month: 'Next month', quarter: 'Next quarter', year: 'Next year' }[period.unit]);
        }

        return period.kind === 'this' && period.unit === 'day' ? app.t('Today') : value;
    }

    function valueEditor(filter, dataType) {
        var arity = designer.valueArity(filter.operator);
        var inputType = designer.isTemporal(dataType) ? (dataType === 'DateTime' ? 'datetime-local' : 'date') : (designer.isNumeric(dataType) ? 'number' : 'text');

        if (filter.operator === 'InLastDays' || filter.operator === 'InNextDays') {
            inputType = 'number';
        }

        if (arity === 0) {
            return null;
        }

        // A recent period: its value is the default the report opens with, which viewers can change.
        if (filter.control === 'RelativeDate') {
            var current = (filter.values || [])[0] || '';
            var periods = designer.RELATIVE_PERIODS.indexOf(current) >= 0 ? designer.RELATIVE_PERIODS : designer.RELATIVE_PERIODS.concat([current]);

            return labelled(app.t('Default period'), ui.select(periods.map(function (days) {
                return { value: days, text: app.periodLabel(days) };
            }), current, {
                onchange: function (event) {
                    filter.values = event.target.value ? [event.target.value] : [];
                    app.changed();
                }
            }), app.t('The people who run the report can pick another period.'));
        }

        if (dataType === 'Boolean') {
            return labelled(app.t('Value'), ui.select([
                { value: '', text: app.t('Any') },
                { value: 'true', text: app.t('Yes') },
                { value: 'false', text: app.t('No') }
            ], filter.values[0] || '', {
                onchange: function (event) {
                    filter.values = event.target.value ? [event.target.value] : [];
                    app.changed({ render: false });
                }
            }));
        }

        if (arity === 'many') {
            return labelled(app.t('Values'), h('textarea', {
                className: 'form-control form-control-sm',
                rows: '3',
                onchange: function (event) {
                    filter.values = event.target.value.split('\n').map(function (value) {
                        return value.trim();
                    }).filter(Boolean);
                    app.changed({ render: false });
                }
            }, filter.values.join('\n')), app.t('One value per line.'));
        }

        var input = function (index, placeholder) {
            return h('input', {
                type: inputType,
                className: 'form-control form-control-sm',
                value: filter.values[index] || '',
                placeholder: placeholder,
                'aria-label': placeholder,
                onchange: function (event) {
                    var values = filter.values.slice();

                    while (values.length <= index) {
                        values.push('');
                    }

                    values[index] = event.target.value;
                    filter.values = values;
                    app.changed({ render: false });
                }
            });
        };

        if (arity === 2) {
            return labelled(app.t('Between'), h('div', { className: 'd-flex gap-1' }, input(0, app.t('From')), input(1, app.t('To'))), app.t('Leave a side empty to leave it open.'));
        }

        return labelled(filter.operator === 'InLastDays' || filter.operator === 'InNextDays' ? app.t('Days') : app.t('Value'), input(0));
    }

    function filterProperties(filter) {
        var fields = app.fields();
        var columns = app.columns();
        var dataType = filter.stage === 'Result'
            ? ((columns.filter(function (column) {
                return column.id === filter.field;
            })[0] || {}).dataType || 'Text')
            : ((fields[filter.field] || {}).dataType || 'Text');
        var operators = app.config.operatorLabels;

        return [
            labelled(app.t('Applies to'), ui.select([
                { value: 'Rows', text: app.t('Rows, before grouping') },
                { value: 'Result', text: app.t('Result, after grouping') }
            ], filter.stage || 'Rows', {
                onchange: function (event) {
                    designer.setFilterStage(filter, event.target.value, columns);
                    app.changed();
                }
            })),
            labelled(filter.stage === 'Result' ? app.t('Column') : app.t('Field'), filter.stage === 'Result'
                ? ui.select((columns.some(function (column) {
                    return column.id === filter.field;
                }) ? [] : [{ value: '', text: app.t('Pick a column…') }]).concat(columns.map(function (column) {
                    return { value: column.id, text: column.label };
                })), filter.field || '', {
                    onchange: function (event) {
                        filter.field = event.target.value || null;
                        app.changed();
                    }
                })
                : h('code', { className: 'd-block small' }, filter.field)),
            labelled(app.t('Condition'), ui.select(designer.operatorsFor(dataType).map(function (value) {
                return { value: value, text: operators[value] || value };
            }), filter.operator, {
                onchange: function (event) {
                    filter.operator = event.target.value;
                    filter.control = 'Auto';
                    app.changed();
                }
            })),
            valueEditor(filter, dataType),
            check(app.t('Let viewers change this filter'), filter.exposed, function (value) {
                filter.exposed = value;
                app.changed();
            }, app.t('Shows the filter above the report. The values above become its defaults.')),
            filter.exposed ? labelled(app.t('Filter label'), textInput(filter.label, function (value) {
                filter.label = value;
                app.changed();
            }, { maxlength: '200' })) : null,
            filter.exposed ? labelled(app.t('Control'), ui.select(designer.controlsFor(dataType).map(function (value) {
                return { value: value, text: app.config.controlLabels[value] || value };
            }), filter.control || 'Auto', {
                onchange: function (event) {
                    filter.control = event.target.value;
                    filter.operator = designer.operatorForControl(filter.control, filter.operator) || filter.operator;
                    app.changed();
                }
            })) : null,
            filter.exposed && filter.stage !== 'Result' && designer.usesOptions(filter, dataType) ? choiceProperties(filter) : null,
            filter.exposed && designer.isMultiSelect(filter, dataType) ? check(app.t('Let viewers exclude the picked values'), filter.allowExclude, function (value) {
                filter.allowExclude = value;
                app.changed({ render: false });
            }, app.t('Adds a switch under the list that keeps every row except those with the values picked, like Exclude Values in Tableau.')) : null
        ];
    }

    // Where a drop-down or multi-select filter takes its choices from: the values in the report's data, the rows of
    // another data set (a value field and a text field, such as user ids shown by user name), or a list typed here.
    function choiceProperties(filter) {
        var source = filter.optionSource || { kind: 'Data' };
        var kind = source.kind || 'Data';
        var update = function (apply, render) {
            filter.optionSource = filter.optionSource || { kind: 'Data' };
            apply(filter.optionSource);

            if ((filter.optionSource.kind || 'Data') === 'Data') {
                filter.optionSource = null;
            }

            app.changed({ render: render !== false });
        };
        var parts = [labelled(app.t('Choices'), ui.select([
            { value: 'Data', text: app.t('The values in the data') },
            { value: 'DataSet', text: app.t('The rows of another data set') },
            { value: 'List', text: app.t('A list I type') }
        ], kind, {
            onchange: function (event) {
                var next = event.target.value;

                update(function (target) {
                    target.kind = next;
                });
            }
        }), app.t('Another data set can list every user or content item, showing a name while the filter compares an id.'))];

        if (kind === 'List') {
            parts.push(labelled(app.t('Choices typed'), h('textarea', {
                className: 'form-control form-control-sm font-monospace',
                rows: '5',
                placeholder: 'NV = Nevada\nCA = California',
                onchange: function (event) {
                    var items = designer.parseChoiceItems(event.target.value);

                    update(function (target) {
                        target.items = items;
                    }, false);
                }
            }, designer.formatChoiceItems(source.items)), app.t('One choice per line: the value the filter compares, then optionally = and the text people see.')));
        }

        if (kind === 'DataSet') {
            // One list of every data set, grouped by its data source, like the Add data set dialog: a choice stores both.
            var current = source.source && source.dataSet ? source.source + SEPARATOR + source.dataSet : '';
            var dataSetSelect = ui.select([{ value: current, text: source.dataSet || app.t('Pick a data set…') }], current, {
                onchange: function (event) {
                    var parts = (event.target.value || '').split(SEPARATOR);

                    update(function (target) {
                        target.source = parts.length === 2 ? parts[0] : null;
                        target.dataSet = parts.length === 2 ? parts[1] : null;
                        target.valueField = null;
                        target.textField = null;
                    });
                }
            });
            var valueSelect = ui.select([{ value: source.valueField || '', text: source.valueField || app.t('Pick a field…') }], source.valueField || '', {
                disabled: !source.dataSet,
                onchange: function (event) {
                    var value = event.target.value || null;

                    update(function (target) {
                        target.valueField = value;
                    }, false);
                }
            });
            var textSelect = ui.select([{ value: source.textField || '', text: source.textField || app.t('Same as the value') }], source.textField || '', {
                disabled: !source.dataSet,
                onchange: function (event) {
                    var value = event.target.value || null;

                    update(function (target) {
                        target.textField = value;
                    }, false);
                }
            });
            var fill = function (select, options, selected) {
                ui.clear(select);
                options.forEach(function (option) {
                    select.appendChild(h('option', { value: option.value, selected: option.value === (selected || '') }, option.text));
                });
            };

            choiceDataSets().then(function (groups) {
                ui.clear(dataSetSelect);
                dataSetSelect.appendChild(h('option', { value: '', selected: !current }, app.t('Pick a data set…')));

                groups.forEach(function (group) {
                    dataSetSelect.appendChild(h('optgroup', { label: group.label }, group.dataSets.map(function (dataSet) {
                        var value = group.name + SEPARATOR + dataSet.name;

                        return h('option', { value: value, selected: value === current }, dataSet.displayName || dataSet.name);
                    })));
                });

                // A data set no longer listed, such as one the designer may not read, stays picked and named.
                if (current && dataSetSelect.value !== current) {
                    dataSetSelect.appendChild(h('option', { value: current, selected: true }, source.source + ' / ' + source.dataSet));
                }
            });

            if (source.source && source.dataSet) {
                app.fetchSchema({ source: source.source, dataSet: source.dataSet }).then(function (schema) {
                    var fields = (schema && schema.fields) || [];
                    var options = fields.map(function (field) {
                        return { value: field.name, text: field.label || field.displayName || field.name };
                    });

                    fill(valueSelect, [{ value: '', text: app.t('Pick a field…') }].concat(options), source.valueField);
                    fill(textSelect, [{ value: '', text: app.t('Same as the value') }].concat(options), source.textField);
                });
            }

            parts.push(
                labelled(app.t('Data set'), dataSetSelect, app.t('Grouped by the data source that provides it.')),
                labelled(app.t('Value field'), valueSelect, app.t('The field holding the value this filter compares, such as a user id.')),
                labelled(app.t('Text field'), textSelect, app.t('The field people see in the list, such as a user name.')));
        }

        return parts;
    }

    var SEPARATOR = '\u001f';
    var choiceCatalog = null;

    // The data sets of every data source the designer can read, grouped by source, loaded once per page.
    function choiceDataSets() {
        choiceCatalog = choiceCatalog || Promise.all((app.sources || []).map(function (source) {
            return ui.request(app.url('dataSets') + '?source=' + encodeURIComponent(source.name)).then(function (dataSets) {
                return { name: source.name, label: source.displayName || source.name, dataSets: dataSets || [] };
            }).catch(function () {
                return { name: source.name, label: source.displayName || source.name, dataSets: [] };
            });
        })).then(function (groups) {
            return groups.filter(function (group) {
                return group.dataSets.length > 0;
            });
        });

        return choiceCatalog;
    }

    app.renderProperties = function () {
        var target = app.elements.properties;
        var selection = app.selection;
        var query = app.design.query;
        var body = null;
        var title = app.t('Properties');

        ui.clear(target);

        if (selection && selection.kind === 'join') {
            title = app.t('Join');
            body = app.joinEditor(selection.id);
        } else if (selection && selection.kind === 'column') {
            var column = query.columns.filter(function (candidate) {
                return candidate.id === selection.id;
            })[0];

            if (column) {
                title = app.t('Column');
                body = columnProperties(column);
            }
        } else if (selection && selection.kind === 'filter') {
            var filter = query.filters.filter(function (candidate) {
                return candidate.id === selection.id;
            })[0];

            if (filter) {
                title = app.t('Filter');
                body = filterProperties(filter);
            }
        }

        target.appendChild(h('div', { className: 'card mb-3' },
            h('div', { className: 'card-header py-1 fw-semibold' }, title),
            h('div', { className: 'card-body p-2' }, body || h('p', { className: 'text-muted small mb-0' }, app.t('Select a join, column, or filter to change it.')))));
    };

    function checkboxList(options, selected, onChange) {
        return h('div', { className: 'report-designer-checklist' }, options.map(function (option) {
            return check(option.text, selected.indexOf(option.value) >= 0, function (value) {
                var next = selected.filter(function (id) {
                    return id !== option.value;
                });

                if (value) {
                    next.push(option.value);
                }

                onChange(next);
            });
        }));
    }

    // A well a field can be dropped on to put it in a visual, like a chart's categories or values.
    function well(label, role, control, onField) {
        var zone = h('div', {
            className: 'rd-well',
            ondragover: function (event) {
                if (Array.prototype.indexOf.call(event.dataTransfer.types || [], designer.FIELD_MIME) >= 0) {
                    event.preventDefault();
                    zone.classList.add('is-over');
                }
            },
            ondragleave: function () {
                zone.classList.remove('is-over');
            },
            ondrop: function (event) {
                event.preventDefault();
                zone.classList.remove('is-over');

                var field = app.fields()[event.dataTransfer.getData(designer.FIELD_MIME)];

                if (field) {
                    onField(designer.ensureColumn(app.design.query, field, role));
                    app.changed();
                }
            }
        }, control, h('div', { className: 'rd-well-hint' }, ui.icon('fa-arrow-down'), ' ', app.t('Drop a field here')));

        return labelled(label, zone);
    }

    function widthChoices() {
        return [
            { value: '3', text: app.t('Quarter') },
            { value: '4', text: app.t('Third') },
            { value: '6', text: app.t('Half') },
            { value: '8', text: app.t('Two thirds') },
            { value: '12', text: app.t('Full') }
        ];
    }

    function containerLabel(container, index) {
        return container.title || (app.t('Container') + ' ' + (index + 1));
    }

    function containerProperties(container) {
        return [
            labelled(app.t('Title'), textInput(container.title, function (value) {
                container.title = value;
                app.changed();
            }, { maxlength: '200' }), app.t('Shown in the band across the top of the container.')),
            labelled(app.t('Width'), ui.select(widthChoices(), String(container.width || 12), {
                onchange: function (event) {
                    container.width = parseInt(event.target.value, 10);
                    app.changed({ render: false });
                }
            }), app.t('The widths of its visuals divide the width of the container.')),
            labelled(app.t('Height'), ui.select(designer.CONTAINER_HEIGHTS.map(function (height) {
                return { value: String(height), text: height ? height + ' px' : app.t('Grow with its visuals') };
            }), String(container.height || 0), {
                onchange: function (event) {
                    container.height = parseInt(event.target.value, 10) || 0;
                    app.changed({ render: false });
                }
            }), app.t('Visuals taller than the container scroll inside it.'))
        ];
    }

    // The fields a visual a click filters can be filtered on: those of its query's data sets and calculated fields.
    function queryFields(query) {
        var options = [];

        (query.dataSets || []).forEach(function (dataSet) {
            var schema = app.schemaCache[dataSet.source + '|' + dataSet.dataSet] || {};

            (schema.fields || []).forEach(function (field) {
                options.push({ value: dataSet.alias + '.' + field.name, text: (dataSet.displayName || dataSet.alias) + ' › ' + (field.displayName || field.name) });
            });
        });

        (query.calculatedFields || []).forEach(function (field) {
            options.push({ value: field.name, text: field.label || field.name });
        });

        return options;
    }

    function readsField(query, field) {
        var alias = designer.aliasOf(field);

        return alias
            ? (query.dataSets || []).some(function (dataSet) {
                return dataSet.alias === alias;
            })
            : (query.calculatedFields || []).some(function (calculated) {
                return calculated.name === field;
            });
    }

    // The When clicked part of a table or chart: the column whose value a click picks, and the visuals it filters.
    function actionProperties(visual, columns) {
        var clickable = designer.clickableColumns(visual, columns, app.design.query.columns);
        var action = visual.action || null;
        var parts = [
            h('div', { className: 'small fw-semibold text-muted text-uppercase mt-3 mb-1 border-top pt-2' }, app.t('When clicked')),
            labelled(app.t('Pick the value of'), ui.select([{ value: '', text: app.t('Nothing, clicks do nothing') }].concat(clickable.map(function (column) {
                return { value: column.id, text: column.label };
            })), action ? action.columnId || '' : '', {
                onchange: function (event) {
                    designer.setActionColumn(visual, event.target.value);
                    app.changed();
                }
            }), visual.type === 'Chart'
                ? app.t('Clicking a bar, point or slice picks its category or series.')
                : app.t('Clicking a row picks its value in this column.'))
        ];

        if (!action || !action.columnId) {
            return parts;
        }

        var column = (app.design.query.columns || []).filter(function (candidate) {
            return candidate.id === action.columnId;
        })[0];
        var sourceField = column ? column.field : null;
        var others = app.design.visuals.filter(function (other) {
            return other.id !== visual.id;
        });

        if (!others.length) {
            parts.push(h('p', { className: 'small text-muted' }, app.t('Add another visual for this one to filter.')));

            return parts;
        }

        var list = h('div', { className: 'report-designer-checklist' });

        others.forEach(function (other) {
            var target = (action.targets || []).filter(function (candidate) {
                return candidate.visualId === other.id;
            })[0];
            var entry = app.queries().filter(function (candidate) {
                return candidate.id === (other.queryId || '');
            })[0];
            var query = entry ? entry.query : app.mainQuery;

            app.ensureSchemas(query);
            var label = (other.title || app.config.visualLabels[other.type] || other.type) +
                ((app.design.queries || []).length ? ' (' + app.queryName(other.queryId) + ')' : '');

            list.appendChild(check(label, !!target, function (on) {
                designer.toggleActionTarget(visual, other.id, on);
                app.changed();
            }));

            if (!target) {
                return;
            }

            var field = target.field || sourceField;
            var readable = !!field && readsField(query, field);
            var choices = queryFields(query);

            if (!readable || target.field || (other.queryId || '') !== (visual.queryId || '')) {
                list.appendChild(h('div', { className: 'ms-4 mb-2' },
                    ui.select([{ value: '', text: app.t('The same field') + (sourceField ? ' (' + sourceField + ')' : '') }].concat(choices), target.field || '', {
                        className: 'form-select form-select-sm',
                        'aria-label': app.t('Field filtered in') + ' ' + label,
                        onchange: function (event) {
                            target.field = event.target.value || null;
                            app.changed();
                        }
                    }),
                    readable ? null : h('div', { className: 'form-text text-danger' }, app.t('Its query doesn\'t read this field. Pick the field to filter.'))));
            }
        });

        parts.push(labelled(app.t('Filter these visuals'), list, app.t('They show only the rows with the picked values. Hold Ctrl to pick several; click again to clear.')));

        return parts;
    }

    // The reference lines of a chart: the average or median of a value column, or a constant such as a target, each
    // with a label.
    function referenceLineProperties(visual, numbers) {
        var lines = visual.referenceLines || [];
        var plotted = numbers.filter(function (option) {
            return (visual.valueColumnIds || []).indexOf(option.value) >= 0;
        });
        var list = h('div', { className: 'rd-reference-lines' });

        lines.forEach(function (line, index) {
            var constant = line.kind === 'Constant';

            // Each box of a line is named in front of it, as the boxes of a line read as a sentence: Average of Revenue,
            // labeled Average.
            var named = function (text, control) {
                return h('div', { className: 'input-group input-group-sm mb-1' }, h('span', { className: 'input-group-text rd-reference-name' }, text), control);
            };

            list.appendChild(h('div', { className: 'rd-reference-line border rounded p-1 mb-1' },
                h('div', { className: 'd-flex gap-1 mb-1' },
                    named(app.t('Line at'), ui.select(designer.REFERENCE_LINE_KINDS.map(function (value) {
                        return { value: value, text: value === 'Average' ? app.t('Average') : (value === 'Median' ? app.t('Median') : app.t('Constant')) };
                    }), line.kind || 'Average', {
                        'aria-label': app.t('Line at'),
                        onchange: function (event) {
                            line.kind = event.target.value;

                            if (line.kind !== 'Constant' && !line.columnId) {
                                line.columnId = (visual.valueColumnIds || [])[0] || null;
                            }

                            app.changed();
                        }
                    })),
                    h('button', { type: 'button', className: 'btn btn-sm btn-link text-reset p-0 px-1 mb-1', 'aria-label': app.t('Remove'), title: app.t('Remove'), onclick: function () {
                        lines.splice(index, 1);
                        app.changed();
                    } }, ui.icon('fa-xmark'))),
                constant ? named(app.t('Value'), h('input', {
                    type: 'number',
                    step: 'any',
                    className: 'form-control form-control-sm',
                    value: line.value == null ? '' : String(line.value),
                    placeholder: app.t('Such as a target'),
                    'aria-label': app.t('Value'),
                    onchange: function (event) {
                        var value = parseFloat(event.target.value);

                        line.value = isFinite(value) ? value : null;
                        app.changed();
                    }
                })) : null,
                named(constant ? app.t('Format like') : app.t('Of'), ui.select((constant ? [{ value: '', text: app.t('None') }] : []).concat(plotted), line.columnId || '', {
                    'aria-label': constant ? app.t('Format like') : app.t('Of'),
                    title: constant ? app.t('The value is shown in the format of this column.') : null,
                    onchange: function (event) {
                        line.columnId = event.target.value || null;
                        app.changed();
                    }
                })),
                named(app.t('Label'), textInput(line.label, function (value) {
                    line.label = value;
                    app.changed();
                }, { placeholder: constant ? app.t('Such as Target') : (line.kind === 'Median' ? app.t('Median') : app.t('Average')), maxlength: '200', 'aria-label': app.t('Label') }))));
        });

        return labelled(app.t('Reference lines'), h('div', null,
            lines.length ? list : h('div', { className: 'form-text mt-0 mb-1' }, app.t('Draw a line across the chart at the average or median of a value, or at a target.')),
            h('button', { type: 'button', className: 'btn btn-sm btn-outline-primary', disabled: !plotted.length, onclick: function () {
                designer.addReferenceLine(visual);
                app.changed();
            } }, ui.icon('fa-plus'), ' ', app.t('Add reference line'))));
    }

    function visualProperties(visual) {
        var columns = app.columns();
        var dimensions = columns.filter(function (column) {
            return !column.isMeasure;
        }).map(function (column) {
            return { value: column.id, text: column.label };
        });
        var numbers = columns.filter(function (column) {
            return designer.isNumeric(column.dataType);
        }).map(function (column) {
            return { value: column.id, text: column.label };
        });
        var all = columns.map(function (column) {
            return { value: column.id, text: column.label };
        });
        var none = [{ value: '', text: app.t('None') }];
        var set = function (name, render) {
            return function (value) {
                visual[name] = value;
                app.changed({ render: render !== false });
            };
        };
        var parts = [
            labelled(app.t('Title'), textInput(visual.title, set('title', false), { maxlength: '200' })),
            labelled(app.t('Width'), ui.select(widthChoices(), String(visual.width || 12), {
                onchange: function (event) {
                    visual.width = parseInt(event.target.value, 10);
                    app.changed({ render: false });
                }
            })),
            (app.design.queries || []).length ? labelled(app.t('Query'), ui.select(app.queries().map(function (entry) {
                return { value: entry.id, text: app.queryName(entry.id) };
            }), visual.queryId || '', {
                onchange: function (event) {
                    visual.queryId = event.target.value || null;
                    visual.categoryColumnId = null;
                    visual.seriesColumnId = null;
                    visual.valueColumnIds = [];
                    visual.columnIds = [];
                    visual.action = null;
                    app.useQuery(visual.queryId || '');
                    app.changed({ render: false });
                }
            }), app.t('The visual shows the columns of this query.')) : null,
            app.design.containers.length ? labelled(app.t('Container'), ui.select([{ value: '', text: app.t('None') }].concat(app.design.containers.map(function (container, index) {
                return { value: container.id, text: containerLabel(container, index) };
            })), visual.containerId || '', {
                onchange: function (event) {
                    visual.containerId = event.target.value || null;
                    app.changed();
                }
            }), app.t('Frames the visual with the others in the container.')) : null
        ];

        switch (visual.type) {
            case 'Chart':
                parts.push(
                    labelled(app.t('Chart type'), ui.select(['Bar', 'HorizontalBar', 'Line', 'Area', 'Pie', 'Doughnut'].map(function (value) {
                        return { value: value, text: app.config.chartLabels[value] || value };
                    }), visual.chartType || 'Bar', {
                        onchange: function (event) {
                            visual.chartType = event.target.value;
                            app.changed({ render: false });
                        }
                    })),
                    well(app.t('Categories'), 'dimension', ui.select(none.concat(dimensions), visual.categoryColumnId || '', {
                        onchange: function (event) {
                            visual.categoryColumnId = event.target.value || null;
                            app.changed({ render: false });
                        }
                    }), function (column) {
                        visual.categoryColumnId = column.id;
                    }),
                    well(app.t('Values'), 'measure', checkboxList(numbers, visual.valueColumnIds || [], function (value) {
                        visual.valueColumnIds = value;
                        designer.pruneReferenceLines(visual);
                        app.changed();
                    }), function (column) {
                        visual.valueColumnIds = (visual.valueColumnIds || []).filter(function (id) {
                            return id !== column.id;
                        }).concat([column.id]);
                    }),
                    well(app.t('Split into series by'), 'dimension', ui.select(none.concat(dimensions), visual.seriesColumnId || '', {
                        onchange: function (event) {
                            visual.seriesColumnId = event.target.value || null;
                            app.changed({ render: false });
                        }
                    }), function (column) {
                        visual.seriesColumnId = column.id;
                    }),
                    h('div', { className: 'form-text mb-2' }, app.t('Draws one series per value of this column, using the first value column.')),
                    check(app.t('Stack series'), visual.stacked, set('stacked', false)),
                    check(app.t('Show legend'), visual.showLegend !== false, set('showLegend', false)),
                    visual.chartType === 'Pie' || visual.chartType === 'Doughnut' ? null : referenceLineProperties(visual, numbers));
                parts.push.apply(parts, actionProperties(visual, columns));
                break;

            case 'Metrics':
                parts.push(well(app.t('Values'), 'measure', checkboxList(numbers, visual.valueColumnIds || [], set('valueColumnIds')), function (column) {
                    visual.valueColumnIds = (visual.valueColumnIds || []).filter(function (id) {
                        return id !== column.id;
                    }).concat([column.id]);
                }));
                break;

            case 'Pivot':
                parts.push(
                    well(app.t('Rows'), 'dimension', checkboxList(dimensions, visual.columnIds || [], set('columnIds')), function (column) {
                        visual.columnIds = (visual.columnIds || []).filter(function (id) {
                            return id !== column.id;
                        }).concat([column.id]);
                    }),
                    well(app.t('Columns across'), 'dimension', ui.select(none.concat(dimensions), visual.seriesColumnId || '', {
                        onchange: function (event) {
                            visual.seriesColumnId = event.target.value || null;
                            app.changed({ render: false });
                        }
                    }), function (column) {
                        visual.seriesColumnId = column.id;
                    }),
                    well(app.t('Values'), 'measure', checkboxList(numbers, visual.valueColumnIds || [], set('valueColumnIds')), function (column) {
                        visual.valueColumnIds = (visual.valueColumnIds || []).filter(function (id) {
                            return id !== column.id;
                        }).concat([column.id]);
                    }),
                    check(app.t('Show totals'), visual.showTotals, set('showTotals', false)));
                break;

            default:
                parts.push(
                    labelled(app.t('Columns shown'), checkboxList(all, visual.columnIds || [], set('columnIds')), app.t('Leave all unchecked to show every visible column.')),
                    check(app.t('Show totals'), visual.showTotals, set('showTotals', false)),
                    check(app.t('Show subtotals'), visual.showSubtotals, set('showSubtotals', false), app.t('Adds a subtotal after each group of the leading dimensions, such as per user within each role, then per role.')),
                    check(app.t('Let viewers sort by clicking a column header'), visual.allowSorting, set('allowSorting', false), app.t('Each header sorts the table by its column: ascending, then descending, then back to the report order. Cross-tabs keep their order.')));
                parts.push.apply(parts, actionProperties(visual, columns));
                break;
        }

        return parts;
    }

    // Selects a visual, editing its query when it shows another one, so its properties list that query's columns.
    app.selectVisual = function (visual) {
        if ((visual.queryId || '') !== app.activeQueryId) {
            app.selection = { kind: 'visual', id: visual.id };
            app.useQuery(visual.queryId || '');

            return;
        }

        app.select('visual', visual.id);
    };

    app.renderVisuals = function () {
        var target = app.elements.visuals;

        if (!target || app.isView()) {
            return;
        }

        var visuals = app.design.visuals;
        var selection = app.selection || {};
        var columns = app.columns();
        var add = function (type) {
            var measures = columns.filter(function (column) {
                return column.isMeasure;
            });
            var dimensions = columns.filter(function (column) {
                return !column.isMeasure;
            });

            if (!measures.length) {
                measures = columns.filter(function (column) {
                    return designer.isNumeric(column.dataType);
                });
            }

            var visual = {
                id: designer.newId('v', visuals.map(function (item) {
                    return item.id;
                })),
                queryId: app.activeQueryId || null,
                type: type,
                title: null,
                width: type === 'Table' || type === 'Metrics' ? 12 : 6,
                chartType: 'Bar',
                categoryColumnId: type === 'Chart' && dimensions[0] ? dimensions[0].id : null,
                seriesColumnId: type === 'Pivot' && dimensions[1] ? dimensions[1].id : null,
                valueColumnIds: measures.slice(0, type === 'Pivot' ? 1 : 3).map(function (column) {
                    return column.id;
                }),
                columnIds: type === 'Pivot' && dimensions[0] ? [dimensions[0].id] : [],
                showTotals: type !== 'Chart',
                stacked: false,
                showLegend: true
            };

            visuals.push(visual);
            app.selection = { kind: 'visual', id: visual.id };
            app.changed();
        };
        var icons = { Table: 'fa-table', Chart: 'fa-chart-column', Metrics: 'fa-gauge', Pivot: 'fa-table-cells' };
        var list = h('div', { className: 'list-group list-group-flush' });

        visuals.forEach(function (visual, index) {
            var selected = selection.kind === 'visual' && selection.id === visual.id;

            list.appendChild(h('div', { className: 'list-group-item d-flex align-items-center gap-2 py-1' + (selected ? ' active' : '') },
                ui.icon(icons[visual.type] || 'fa-table'),
                h('button', { type: 'button', className: 'btn btn-link btn-sm p-0 flex-grow-1 text-start text-reset text-decoration-none', onclick: function () {
                    app.selectVisual(visual);
                } }, visual.title || app.config.visualLabels[visual.type] || visual.type,
                (app.design.queries || []).length ? h('span', { className: 'd-block small text-muted' }, app.queryName(visual.queryId)) : null),
                h('button', { type: 'button', className: 'btn btn-link btn-sm p-0 text-reset', 'aria-label': app.t('Move up'), disabled: index === 0, onclick: function () {
                    designer.move(visuals, index, index - 1);
                    app.changed();
                } }, ui.icon('fa-arrow-up')),
                h('button', { type: 'button', className: 'btn btn-link btn-sm p-0 text-reset', 'aria-label': app.t('Remove'), onclick: function () {
                    var removed = {};

                    removed[visual.id] = true;
                    visuals.splice(index, 1);
                    designer.forgetVisuals(app.design, removed);
                    app.selection = null;
                    app.changed();
                } }, ui.icon('fa-xmark'))));
        });

        var selectedVisual = selection.kind === 'visual'
            ? visuals.filter(function (visual) {
                return visual.id === selection.id;
            })[0]
            : null;
        var containers = app.design.containers;
        var selectedContainer = selection.kind === 'container'
            ? containers.filter(function (container) {
                return container.id === selection.id;
            })[0]
            : null;
        var containerList = h('div', { className: 'list-group list-group-flush' });

        containers.forEach(function (container, index) {
            var count = visuals.filter(function (visual) {
                return visual.containerId === container.id;
            }).length;

            containerList.appendChild(h('div', { className: 'list-group-item d-flex align-items-center gap-2 py-1' + (selectedContainer === container ? ' active' : '') },
                ui.icon('fa-window-maximize'),
                h('button', { type: 'button', className: 'btn btn-link btn-sm p-0 flex-grow-1 text-start text-reset text-decoration-none', onclick: function () {
                    app.select('container', container.id);
                } }, containerLabel(container, index)),
                h('span', { className: 'badge text-bg-light', title: app.t('Visuals in the container') }, String(count)),
                h('button', { type: 'button', className: 'btn btn-link btn-sm p-0 text-reset', 'aria-label': app.t('Remove'), onclick: function () {
                    designer.removeContainer(app.design, container.id);
                    app.selection = null;
                    app.changed();
                } }, ui.icon('fa-xmark'))));
        });

        ui.clear(target);
        target.appendChild(h('div', { className: 'card' },
            h('div', { className: 'card-header py-1 fw-semibold' }, app.t('Visuals')),
            visuals.length ? list : h('div', { className: 'card-body p-2 small text-muted' }, app.t('Without visuals the report shows one table of the result.')),
            h('div', { className: 'card-body p-2 d-flex flex-wrap gap-1' }, ['Table', 'Chart', 'Metrics', 'Pivot'].map(function (type) {
                return h('button', { type: 'button', className: 'btn btn-sm btn-outline-primary', onclick: function () {
                    add(type);
                } }, ui.icon(icons[type]), ' ', app.config.visualLabels[type] || type);
            })),
            selectedVisual ? h('div', { className: 'card-body p-2 border-top' }, visualProperties(selectedVisual)) : null));
        target.appendChild(h('div', { className: 'card mt-3' },
            h('div', { className: 'card-header py-1 fw-semibold' }, app.t('Containers')),
            containers.length ? containerList : h('div', { className: 'card-body p-2 small text-muted' }, app.t('Containers frame visuals under a title and scroll them within a height, so one page can show everything.')),
            h('div', { className: 'card-body p-2' }, h('button', { type: 'button', className: 'btn btn-sm btn-outline-primary', onclick: function () {
                app.selection = { kind: 'container', id: designer.addContainer(app.design).id };
                app.changed();
            } }, ui.icon('fa-plus'), ' ', app.t('Add container'))),
            selectedContainer ? h('div', { className: 'card-body p-2 border-top' }, containerProperties(selectedContainer)) : null));
    };
})(typeof window !== 'undefined' ? window : globalThis);
