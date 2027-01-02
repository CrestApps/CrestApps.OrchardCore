/*
 * The report builder page: holds the design being edited, keeps the field catalog and the server's check of the query
 * current, refreshes the preview, and saves. The panels are built by designer-data.js, designer-canvas.js, and
 * designer-sharing.js, which add their render functions to the same app object.
 */
(function (root) {
    'use strict';

    var designer = root.CrestAppsReportDesigner = root.CrestAppsReportDesigner || {};
    var ui = designer.ui;
    var h = ui.h;

    var app = designer.app = {
        config: null,
        design: null,
        schemas: {},
        schemaCache: {},
        activeQueryId: '',
        mainQuery: null,
        plan: { fields: [], columns: [], errors: [] },
        functions: [],
        sources: [],
        selection: null,
        dirty: false,
        filterValues: null,
        previewSelections: {},
        elements: {}
    };

    app.t = function (key) {
        var text = app.config && app.config.text;

        return (text && text[key]) || key;
    };

    // The address of a builder endpoint or page, from the server's root-relative URLs.
    app.url = function (name, replacements) {
        // The template is kept on this site first; the values are then encoded into its placeholders.
        var url = ui.localUrl(app.config.urls[name] || '');

        Object.keys(replacements || {}).forEach(function (key) {
            url = url.replace('__' + key + '__', encodeURIComponent(replacements[key]));
        });

        return url;
    };

    app.isView = function () {
        return app.config.mode === 'view';
    };

    // Every field the design can use, by key: data set fields from the schemas, then calculated fields and the row
    // count as the server last described them.
    app.fields = function () {
        var fields = {};

        (app.design.query.dataSets || []).forEach(function (dataSet) {
            var schema = app.schemas[dataSet.alias];

            (schema && schema.fields || []).forEach(function (field) {
                var key = dataSet.alias + '.' + field.name;

                fields[key] = {
                    key: key,
                    name: field.name,
                    label: field.displayName || field.name,
                    dataType: field.dataType,
                    group: field.group,
                    alias: dataSet.alias,
                    isIdentifier: !!field.isIdentifier,
                    isAggregate: false,
                    kind: 'DataSetField'
                };
            });
        });

        (app.plan.fields || []).forEach(function (field) {
            if (field.kind !== 'DataSetField') {
                fields[field.key] = {
                    key: field.key,
                    label: field.label,
                    dataType: field.dataType,
                    isAggregate: field.isAggregate,
                    kind: field.kind
                };
            }
        });

        if (!fields[designer.ROW_COUNT_FIELD]) {
            fields[designer.ROW_COUNT_FIELD] = {
                key: designer.ROW_COUNT_FIELD,
                label: app.t('Number of rows'),
                dataType: 'Integer',
                isAggregate: true,
                kind: 'AggregateCalculation'
            };
        }

        return fields;
    };

    // The result columns as the server last described them, falling back to the design while a check is pending.
    app.columns = function () {
        var described = {};
        var fields = app.fields();

        (app.plan.columns || []).forEach(function (column) {
            described[column.id] = column;
        });

        return (app.design.query.columns || []).map(function (column) {
            var field = fields[column.field];
            var known = described[column.id];

            return {
                id: column.id,
                hidden: !!column.hidden,
                shelf: designer.shelfOf(column),
                label: known ? known.label : designer.columnLabel(column, field, app.config.aggregateLabels),
                dataType: known ? known.dataType : (field ? field.dataType : 'Text'),
                isMeasure: known ? known.isMeasure : designer.isMeasure(column, field)
            };
        });
    };

    app.changed = function (options) {
        app.dirty = true;
        app.renderStatus();

        if (!options || options.render !== false) {
            app.render();
        }

        app.schedulePlan();
        app.schedulePreview();
        app.queueAutosave();
    };

    // Records an edit that needs no re-render, such as typing in a text box, and saves it a moment later.
    app.touched = function () {
        app.dirty = true;
        app.renderStatus();
        app.queueAutosave();
    };

    // Saves the change into the report's draft a moment later, when the report exists (see designer-history.js).
    app.queueAutosave = function () {
        if (app.scheduleAutosave && app.canAutosave && app.canAutosave()) {
            app.scheduleAutosave();
        }
    };

    function schemaKey(dataSet) {
        return dataSet.source + '|' + dataSet.dataSet;
    }

    // Loads the fields of a data set into the cache every query of the report shares.
    app.fetchSchema = function (dataSet) {
        var url = app.url('schema') + '?source=' + encodeURIComponent(dataSet.source) + '&dataSet=' + encodeURIComponent(dataSet.dataSet);
        var keep = function (schema) {
            app.schemaCache[schemaKey(dataSet)] = schema;

            return schema;
        };

        return ui.request(url).then(function (schema) {
            return keep(schema && schema.errors ? { fields: [], errors: schema.errors } : (schema || { fields: [] }));
        }).catch(function () {
            return keep({ fields: [], errors: [app.t('This data set is not available to you.')] });
        });
    };

    // Loads the fields of a data set of the query being edited.
    app.loadSchema = function (dataSet) {
        return app.fetchSchema(dataSet).then(function (schema) {
            app.schemas[dataSet.alias] = schema;
        });
    };

    // Loads the fields of the data sets of another query once, then redraws the visuals that list them.
    app.ensureSchemas = function (query) {
        var missing = (query.dataSets || []).filter(function (dataSet) {
            var key = schemaKey(dataSet);

            if (app.schemaCache[key] || app.schemaCache[key] === null) {
                return false;
            }

            app.schemaCache[key] = null;

            return true;
        });

        if (missing.length) {
            Promise.all(missing.map(app.fetchSchema)).then(app.renderVisuals);
        }
    };

    // The queries of the report: the main query first, then the ones added to it.
    app.queries = function () {
        return [{ id: '', name: app.t('Main query'), query: app.mainQuery }].concat(app.design.queries || []);
    };

    app.queryName = function (queryId) {
        var index = -1;
        var entry = app.queries().filter(function (candidate, position) {
            if (candidate.id === (queryId || '')) {
                index = position;

                return true;
            }

            return false;
        })[0];

        return entry ? (entry.name || (app.t('Query') + ' ' + (index + 1))) : app.t('Main query');
    };

    function prepareQuery(query) {
        ['dataSets', 'joins', 'calculatedFields', 'filters', 'columns', 'sorts'].forEach(function (name) {
            query[name] = query[name] || [];
        });

        // A design saved with two joins for one data set cannot run; merge them.
        designer.mergeJoins(query);

        return query;
    }

    // Edits another query of the report: the Design and Data model tabs then show its data sets, columns and filters.
    app.useQuery = function (queryId) {
        var entry = app.queries().filter(function (candidate) {
            return candidate.id === (queryId || '');
        })[0];

        if (!entry) {
            return null;
        }

        entry.query = prepareQuery(entry.query || {});
        app.activeQueryId = entry.id;
        app.design.activeQueryId = entry.id;
        app.design.query = entry.query;
        app.plan = { fields: [], columns: [], errors: [] };
        app.plannedFields = [];
        planCheck++;
        app.schemas = {};

        var pending = [];

        entry.query.dataSets.forEach(function (dataSet) {
            var cached = app.schemaCache[schemaKey(dataSet)];

            // A schema still loading for another query is loaded again for this one.

            if (cached) {
                app.schemas[dataSet.alias] = cached;
            } else {
                pending.push(app.loadSchema(dataSet));
            }
        });

        app.render();

        return Promise.all(pending).then(function () {
            app.render();

            return app.refreshPlan();
        });
    };

    // The names and kinds of the columns the pills show, to tell when they change.
    function pillLabels() {
        return app.columns().map(function (column) {
            return column.label + (column.isMeasure ? '#' : '');
        }).join('\u001F');
    }

    // The number of the latest check of the design. The answer to an earlier one is about a design that has changed since.
    var planCheck = 0;

    app.refreshPlan = function () {
        var check = ++planCheck;

        // The calculated fields this answer is about: one added while it is on its way is not broken, only not described yet.
        var planned = (app.design.query.calculatedFields || []).map(function (field) {
            return field.name;
        });

        return ui.request(app.url('plan'), { body: app.design.query }).then(function (plan) {
            if (check !== planCheck) {
                return;
            }

            var pills = pillLabels();

            app.plan = plan || { fields: [], columns: [], errors: [] };
            app.plannedFields = planned;

            // The plan names the columns, such as Rank of Number of rows; the pills are drawn again only when a name or
            // a kind changed, so a box being typed in keeps its focus.
            if (pillLabels() !== pills && app.renderShelves) {
                app.renderShelves();
            }

            app.renderIssues();
            app.renderDataPane();
            app.renderProperties();
            app.renderVisuals();
        }).catch(function () {
            if (check !== planCheck) {
                return;
            }

            app.plan.errors = [app.t('The design could not be checked. Try again.')];
            app.renderIssues();
        });
    };

    app.refreshPreview = function () {
        var target = app.elements.preview;

        if (!target) {
            return;
        }

        if (!(app.design.query.dataSets || []).length || !(app.design.query.columns || []).length) {
            ui.clear(target);
            target.appendChild(h('div', { className: 'report-designer-empty text-muted' }, app.t('Add a data set, then drag fields to Columns to see a preview.')));

            return;
        }

        // Only the latest preview counts: the one still running is cancelled, so its answer can't replace a newer one and
        // the server stops running a design that changed. A report over a lot of data can take a while; the preview
        // waits for it and says how long it has been running.
        if (previewRun) {
            previewRun.stop();
        }

        var run = startPreviewRun(target);
        var payload = app.payload();

        payload.filterValues = app.filterValues;
        payload.selections = app.previewSelections;

        previewRun = run;

        ui.request(app.url('preview') + (app.isView() ? '?view=true' : ''), { body: payload, html: true, signal: run.signal }).then(function (html) {
            if (previewRun !== run) {
                return;
            }

            run.stop();
            previewRun = null;
            target.innerHTML = html;
            ui.initPickers(target);
            app.bindPreview(target);

            if (root.CrestAppsReportCharts) {
                root.CrestAppsReportCharts.render(target);
            }
        }).catch(function (error) {
            if (previewRun !== run) {
                return;
            }

            run.stop();
            previewRun = null;
            ui.clear(target);
            target.appendChild(previewError(error));
        });
    };

    var previewRun = null;

    // Marks the preview busy, with the seconds it has been running, until stopped; stopping it cancels its request.
    function startPreviewRun(target) {
        var controller = typeof root.AbortController === 'function' ? new root.AbortController() : null;
        var started = Date.now();
        var status = h('div', { className: 'rd-preview-progress', role: 'status', 'aria-live': 'polite' },
            h('span', { className: 'spinner-border spinner-border-sm', 'aria-hidden': 'true' }),
            h('span', { className: 'rd-preview-progress-text' }, app.t('Running the report…')));
        var text = status.lastChild;
        var timer = root.setInterval(function () {
            text.textContent = app.t('Running the report…') + ' ' + Math.round((Date.now() - started) / 1000) + ' s';
        }, 1000);

        target.classList.add('is-loading');
        target.appendChild(status);

        return {
            signal: controller ? controller.signal : undefined,
            stop: function () {
                root.clearInterval(timer);
                status.remove();
                target.classList.remove('is-loading');

                if (controller) {
                    controller.abort();
                }
            }
        };
    }

    // Says why the preview failed, with a button that runs it again.
    function previewError(error) {
        var status = error && error.status;
        var timedOut = status === 502 || status === 503 || status === 504 || status === 524;
        var message = timedOut
            ? app.t('The server stopped waiting for the report to run. Run it again, or narrow its filters.')
            : app.t('The preview could not be loaded.');

        return h('div', { className: 'alert alert-danger d-flex align-items-center gap-2 flex-wrap' },
            h('span', null, message, status ? ' (' + status + ')' : ''),
            h('button', {
                type: 'button',
                className: 'btn btn-sm btn-outline-danger',
                onclick: function () {
                    app.refreshPreview();
                }
            }, ui.icon('fa-rotate'), ' ', app.t('Try again')));
    }

    // The preview renders the exposed filters as a form; submitting it re-runs the preview with those values. Clicking a
    // row or a chart of a visual that filters others re-runs it with the values picked.
    app.bindPreview = function (target) {
        if (!target.dataset.selectionBound) {
            target.dataset.selectionBound = 'true';
            target.addEventListener('report-selection-change', function (event) {
                if (event.detail.keys.length) {
                    app.previewSelections[event.detail.visualId] = event.detail.keys;
                } else {
                    delete app.previewSelections[event.detail.visualId];
                }

                app.refreshPreview();
            });
        }

        var form = target.querySelector('form[data-preview-filters]');

        if (!form) {
            return;
        }

        form.addEventListener('submit', function (event) {
            event.preventDefault();
            app.filterValues = designer.filterValuesFromEntries(Array.from(new root.FormData(form).entries()));
            app.refreshPreview();
        });
    };

    app.payload = function () {
        var design = app.design;

        return {
            id: design.id,
            displayText: design.displayText,
            description: design.description,
            groupId: design.groupId || null,
            query: app.mainQuery,
            queries: (design.queries || []).map(function (entry) {
                return { id: entry.id, name: entry.name, query: entry.query };
            }),
            visuals: design.visuals,
            containers: design.containers,
            showInAdminMenu: design.showInAdminMenu,
            allowExport: design.allowExport,
            runOnRequest: !!design.runOnRequest,
            sharedUserNames: design.sharedUserNames,
            sharedRoles: design.sharedRoles,
            refreshIntervalMinutes: app.isView() ? (parseInt(design.refreshIntervalMinutes, 10) || 0) : undefined
        };
    };

    // Publishes a report (see designer-history.js), or saves a view.
    app.save = function () {
        if (!app.isView() && app.publish) {
            return app.publish();
        }

        var button = app.elements.saveButton;

        button.disabled = true;

        return ui.request(app.url(app.isView() ? 'saveView' : 'save'), { body: app.payload() }).then(function (result) {
            button.disabled = false;

            if (!result.saved) {
                app.showMessage('danger', app.t('The design was not saved.'), result.errors);

                return;
            }

            var isNew = !app.design.id;

            app.design.id = result.id;
            app.dirty = false;
            app.renderStatus();

            // Saving a view changes its schedule, and a changed query drops its stored result.
            if (app.isView()) {
                app.savedRefreshIntervalMinutes = parseInt(app.design.refreshIntervalMinutes, 10) || 0;
                app.config.snapshot = result.snapshot || null;
                app.renderSettings();
            }

            if (result.warnings && result.warnings.length) {
                app.showMessage('warning', app.t('Saved. Fix these problems before people run it:'), result.warnings);
            } else {
                app.showMessage('success', app.t('Saved.'));
            }

            if (isNew && result.editUrl) {
                root.history.replaceState(null, '', result.editUrl);
                app.config.runUrl = result.runUrl;
                app.render();
            }
        }).catch(function () {
            button.disabled = false;
            app.showMessage('danger', app.t('The design was not saved.'));
        });
    };

    app.showMessage = function (kind, title, items) {
        var target = app.elements.messages;

        ui.clear(target);
        target.appendChild(h('div', { className: 'alert alert-' + kind + ' alert-dismissible fade show', role: 'alert' },
            h('div', { className: 'fw-semibold' }, title),
            items && items.length ? h('ul', { className: 'mb-0 mt-1' }, items.map(function (item) {
                return h('li', null, item);
            })) : null,
            h('button', { type: 'button', className: 'btn-close', 'data-bs-dismiss': 'alert', 'aria-label': app.t('Close') })));

        if (kind === 'success') {
            root.setTimeout(function () {
                ui.clear(target);
            }, 3000);
        }
    };

    app.renderStatus = function () {
        var status = app.elements.status;

        if (status) {
            status.textContent = app.historyStatus ? app.historyStatus() : (app.dirty ? app.t('Unsaved changes') : '');
        }

        if (app.elements.runLink) {
            // A report that was never published has nothing to run yet.
            app.elements.runLink.classList.toggle('d-none', !app.design.id || app.isView() || !!(app.history && app.history.unpublished));
            app.elements.runLink.href = app.design.id ? app.url('run', { id: app.design.id }) : '#';
        }
    };

    app.renderIssues = function () {
        var target = app.elements.issues;
        var errors = (app.plan.errors || []).slice();

        Object.keys(app.schemas).forEach(function (alias) {
            (app.schemas[alias].errors || []).forEach(function (error) {
                errors.push(error);
            });
        });

        ui.clear(target);

        if (errors.length && (app.design.query.dataSets || []).length) {
            target.appendChild(h('div', { className: 'alert alert-warning py-2 mb-2 small' },
                h('div', { className: 'fw-semibold' }, app.t('This design has problems:')),
                h('ul', { className: 'mb-0' }, errors.map(function (error) {
                    return h('li', null, error);
                }))));
        }
    };

    // Opens a join in the Properties pane, expanding the pane when it is collapsed.
    app.editJoin = function (alias) {
        app.selection = { kind: 'join', id: alias };

        if (app.layout.side) {
            app.toggle('side', false);
        }

        app.render();
    };

    app.select = function (kind, id) {
        app.selection = kind ? { kind: kind, id: id } : null;
        app.render();
    };

    // The bar above the Design and Data model tabs that picks the query being edited, adds one, renames and removes it.
    app.renderQueryBar = function () {
        var target = app.elements.queryBar;

        if (!target) {
            return;
        }

        var active = app.activeQueryId;
        var entry = (app.design.queries || []).filter(function (candidate) {
            return candidate.id === active;
        })[0];
        var visualCount = designer.visualsOfQuery(app.design, active).length;

        ui.clear(target);
        ui.append(target, [
            h('label', { className: 'small fw-semibold text-muted text-uppercase text-nowrap', for: 'rd-query-pick' }, app.t('Query')),
            ui.select(app.queries().map(function (candidate) {
                return { value: candidate.id, text: app.queryName(candidate.id) };
            }), active, {
                id: 'rd-query-pick',
                className: 'form-select form-select-sm w-auto',
                onchange: function (event) {
                    app.selection = null;
                    app.useQuery(event.target.value);
                }
            }),
            entry ? h('input', {
                type: 'text',
                className: 'form-control form-control-sm w-auto',
                value: entry.name || '',
                placeholder: app.queryName(entry.id),
                maxlength: '200',
                'aria-label': app.t('Query name'),
                onchange: function (event) {
                    entry.name = event.target.value.trim() || null;
                    app.renderQueryBar();
                    app.renderVisuals();
                    app.touched();
                }
            }) : null,
            h('button', {
                type: 'button',
                className: 'btn btn-sm btn-outline-primary text-nowrap',
                title: app.t('A new query starts as a copy of this one. The viewer filters it copies stay linked: one control filters both.'),
                onclick: function () {
                    var added = designer.addQuery(app.design, app.design.query);

                    app.selection = null;
                    app.useQuery(added.id);
                    app.changed({ render: false });
                }
            }, ui.icon('fa-plus'), ' ', app.t('Add query')),
            entry ? h('button', {
                type: 'button',
                className: 'btn btn-sm btn-outline-danger text-nowrap',
                onclick: function () {
                    if (visualCount && !root.confirm(app.t('Remove this query and the visuals that show it?'))) {
                        return;
                    }

                    designer.removeQuery(app.design, entry.id);
                    app.selection = null;
                    app.useQuery('');
                    app.changed({ render: false });
                }
            }, ui.icon('fa-trash'), ' ', app.t('Remove query')) : null,
            h('span', { className: 'small text-muted' }, (app.design.queries || []).length
                ? app.t('Each query groups its own data; pick the query a visual shows in its properties.')
                : app.t('Add a query to show data grouped another way, such as by day next to a table by agent.'))
        ]);
    };

    app.render = function () {
        app.renderQueryBar();
        app.renderModel();
        app.renderDataPane();
        app.renderShelves();
        app.renderProperties();
        app.renderVisuals();
        app.renderSettings();
        app.renderSharing();
        app.renderStatus();
    };

    var STORAGE_KEY = 'crestapps-report-designer-layout';

    function readLayout() {
        try {
            return JSON.parse(root.localStorage.getItem(STORAGE_KEY)) || {};
        } catch (e) {
            return {};
        }
    }

    function writeLayout(layout) {
        try {
            root.localStorage.setItem(STORAGE_KEY, JSON.stringify(layout));
        } catch (e) {
            // Remembering the layout is a convenience; private windows may refuse it.
        }
    }

    app.layout = { data: false, side: false, shelves: false };

    // Collapses or expands a part of the workspace and remembers the choice for the next visit.
    app.toggle = function (part, collapsed) {
        app.layout[part] = typeof collapsed === 'boolean' ? collapsed : !app.layout[part];
        writeLayout(app.layout);
        app.applyLayout();
    };

    app.applyLayout = function () {
        var e = app.elements;

        e.workspace.classList.toggle('is-data-collapsed', !!app.layout.data);
        e.workspace.classList.toggle('is-side-collapsed', !!app.layout.side);
        e.workspace.classList.toggle('is-shelves-collapsed', !!app.layout.shelves);
        e.dataToggle.setAttribute('aria-expanded', app.layout.data ? 'false' : 'true');
        e.sideToggle.setAttribute('aria-expanded', app.layout.side ? 'false' : 'true');
        e.shelvesToggle.setAttribute('aria-expanded', app.layout.shelves ? 'false' : 'true');
        e.shelvesToggle.firstChild.className = 'fa-solid ' + (app.layout.shelves ? 'fa-chevron-down' : 'fa-chevron-up');
    };

    // Sizes the designer to the window so the page itself never scrolls; each pane scrolls on its own instead. On a
    // narrow screen the panes stack and the page scrolls normally.
    app.fit = function () {
        var container = app.elements.root;

        if (!container) {
            return;
        }

        if (root.innerWidth < 992) {
            container.style.height = '';

            return;
        }

        var top = container.getBoundingClientRect().top + root.scrollY;
        var height = Math.max(420, root.innerHeight - top);

        container.style.height = height + 'px';

        var overflow = root.document.documentElement.scrollHeight - root.innerHeight;

        if (overflow > 0) {
            container.style.height = Math.max(420, height - overflow) + 'px';
        }
    };

    function paneHeader(title, toggle, extra) {
        return h('div', { className: 'rd-pane-header d-flex align-items-center gap-2' },
            h('span', { className: 'rd-pane-title flex-grow-1 text-truncate' }, title),
            extra || null,
            toggle || null);
    }

    function collapseButton(part, label, icon) {
        return h('button', {
            type: 'button',
            className: 'btn btn-sm btn-link text-reset p-0 rd-collapse',
            title: label,
            'aria-label': label,
            onclick: function () {
                app.toggle(part);
            }
        }, h('i', { className: 'fa-solid ' + icon, 'aria-hidden': 'true' }));
    }

    function rail(part, label, icon) {
        return h('button', {
            type: 'button',
            className: 'rd-rail btn btn-link text-reset',
            title: label,
            'aria-label': label,
            onclick: function () {
                app.toggle(part, false);
            }
        }, h('i', { className: 'fa-solid ' + icon, 'aria-hidden': 'true' }), h('span', { className: 'rd-rail-label' }, label));
    }

    app.buildLayout = function (container) {
        var e = app.elements;

        e.root = container;
        e.status = h('span', { className: 'text-muted small text-nowrap' });
        e.saveButton = app.isView()
            ? h('button', { type: 'button', className: 'btn btn-sm btn-primary text-nowrap', onclick: app.save }, ui.icon('fa-floppy-disk'), ' ', app.t('Save'))
            : h('button', { type: 'button', className: 'btn btn-sm btn-primary text-nowrap', onclick: app.save, title: app.t('Publish (Ctrl+S)') }, ui.icon('fa-cloud-arrow-up'), ' ', app.t('Publish'));
        e.versionsButton = app.isView() ? null : h('button', {
            type: 'button',
            className: 'btn btn-sm btn-outline-secondary text-nowrap d-none',
            onclick: function () {
                app.openVersions();
            }
        }, ui.icon('fa-clock-rotate-left'), ' ', app.t('Versions'));
        e.presence = h('span', { className: 'rd-presence d-none' });
        e.historyBar = h('div', { className: 'rd-history', 'aria-live': 'polite' });
        e.runLink = h('a', { className: 'btn btn-sm btn-outline-secondary text-nowrap d-none', href: '#' }, ui.icon('fa-play'), ' ', app.t('Run report'));
        e.messages = h('div', { className: 'report-designer-messages' });
        e.issues = h('div');
        e.queryBar = app.isView() ? null : h('div', { className: 'rd-query-bar' });
        e.dataPane = h('div', { className: 'report-designer-data' });
        e.shelves = h('div', { className: 'report-designer-shelves' });
        e.properties = h('div', { className: 'report-designer-properties' });
        e.visuals = h('div', { className: 'report-designer-visuals' });
        e.preview = h('div', { className: 'report-designer-preview' });
        e.settings = h('div', { className: 'report-designer-settings' });
        e.sharing = h('div', { className: 'report-designer-sharing' });
        e.model = h('div', { className: 'rd-model' });
        e.dataToggle = collapseButton('data', app.t('Collapse the data pane'), 'fa-angles-left');
        e.sideToggle = collapseButton('side', app.t('Collapse the properties pane'), 'fa-angles-right');
        e.shelvesToggle = collapseButton('shelves', app.t('Collapse the columns and filters'), 'fa-chevron-up');

        var addDataSet = h('button', { type: 'button', className: 'btn btn-sm btn-primary text-nowrap', onclick: app.openAddDataSet }, ui.icon('fa-plus'), ' ', app.t('Add data set'));
        var refresh = h('button', {
            type: 'button',
            className: 'btn btn-sm btn-outline-secondary text-nowrap',
            onclick: function () {
                app.refreshPreview();
            }
        }, ui.icon('fa-rotate'), ' ', app.t('Refresh'));
        var sideTitle = app.isView() ? app.t('Properties') : app.t('Properties and visuals');

        e.workspace = h('div', { className: 'rd-workspace' },
            h('aside', { className: 'rd-pane rd-pane-data', 'aria-label': app.t('Data') },
                rail('data', app.t('Data'), 'fa-database'),
                h('div', { className: 'rd-pane-content' },
                    paneHeader(app.t('Data'), e.dataToggle, addDataSet),
                    h('div', { className: 'rd-pane-scroll' }, e.dataPane))),
            h('section', { className: 'rd-center', 'aria-label': app.t('Design') },
                h('div', { className: 'rd-shelves-panel' },
                    paneHeader(app.t('Columns and filters'), e.shelvesToggle),
                    h('div', { className: 'rd-shelves-body' }, e.issues, e.shelves)),
                h('div', { className: 'rd-preview-panel' },
                    paneHeader(app.t('Preview'), null, refresh),
                    h('div', { className: 'rd-pane-scroll rd-preview-scroll' }, e.preview))),
            h('aside', { className: 'rd-pane rd-pane-side', 'aria-label': sideTitle },
                rail('side', sideTitle, 'fa-sliders'),
                h('div', { className: 'rd-pane-content' },
                    paneHeader(sideTitle, e.sideToggle),
                    h('div', { className: 'rd-pane-scroll' }, e.properties, app.isView() ? null : e.visuals))));

        // Settings (the title and description) come first; the builder opens on Design, where the work happens.
        var tabs = [
            { id: 'settings', label: app.t('Settings'), icon: 'fa-gear', body: h('div', { className: 'rd-tab-scroll' }, e.settings) },
            { id: 'design', label: app.t('Design'), icon: 'fa-pen-ruler', body: e.workspace, className: 'rd-tab-design', active: true },
            { id: 'model', label: app.t('Data model'), icon: 'fa-diagram-project', body: e.model, className: 'rd-tab-model' }
        ];

        if (!app.isView()) {
            tabs.push({ id: 'sharing', label: app.t('Sharing'), icon: 'fa-share-nodes', body: h('div', { className: 'rd-tab-scroll' }, e.sharing) });
        }

        var nav = h('ul', { className: 'nav nav-tabs card-header-tabs flex-nowrap', role: 'tablist' });
        var panes = h('div', { className: 'tab-content rd-tabs-content' });

        tabs.forEach(function (tab) {
            var paneId = 'report-designer-' + tab.id;

            nav.appendChild(h('li', { className: 'nav-item', role: 'presentation' },
                h('button', {
                    type: 'button',
                    className: 'nav-link text-nowrap' + (tab.active ? ' active' : ''),
                    'data-bs-toggle': 'tab',
                    'data-bs-target': '#' + paneId,
                    role: 'tab',
                    'aria-controls': paneId,
                    'aria-selected': tab.active ? 'true' : 'false'
                }, ui.icon(tab.icon), ' ', tab.label)));
            panes.appendChild(h('div', {
                className: 'tab-pane fade ' + (tab.className || '') + (tab.active ? ' show active' : ''),
                id: paneId,
                role: 'tabpanel'
            }, tab.body));
        });

        container.classList.add('card');
        ui.append(container, [
            h('div', { className: 'card-header rd-header' },
                nav,
                h('div', { className: 'rd-header-tools' }, e.status, e.presence, e.runLink, e.versionsButton, e.saveButton)),
            h('div', { className: 'card-body p-0 rd-body' }, e.historyBar, e.messages, e.queryBar, panes)
        ]);

        var saved = readLayout();

        app.layout.data = !!saved.data;
        app.layout.side = !!saved.side;
        app.layout.shelves = !!saved.shelves;
        app.applyLayout();
        app.fit();
        root.addEventListener('resize', ui.debounce(function () {
            app.fit();
            app.drawModelLines();
        }, 100));
        nav.addEventListener('shown.bs.tab', function () {
            app.drawModelLines();
        });
    };

    app.start = function (container) {
        var configElement = root.document.getElementById(container.dataset.config);

        app.config = JSON.parse(configElement.textContent);
        app.design = app.config.payload;
        app.design.query = prepareQuery(app.design.query || {});
        app.mainQuery = app.design.query;
        app.design.queries = (app.design.queries || []).filter(function (entry) {
            return entry && entry.id;
        });
        app.design.queries.forEach(function (entry) {
            entry.query = prepareQuery(entry.query || {});
        });

        app.design.visuals = app.design.visuals || [];
        app.design.containers = app.design.containers || [];
        app.design.sharedUserNames = app.design.sharedUserNames || [];
        app.design.sharedRoles = app.design.sharedRoles || [];
        app.schedulePlan = ui.debounce(app.refreshPlan, 350);
        app.schedulePreview = ui.debounce(app.refreshPreview, 900);

        app.mainQuery = app.design.query;
        app.design.activeQueryId = '';
        app.buildLayout(container);
        app.render();

        if (app.startHistory) {
            app.startHistory();
        }

        Promise.all([
            ui.request(app.url('sources')).then(function (sources) {
                app.sources = sources || [];
            }),
            ui.request(app.url('functions')).then(function (functions) {
                app.functions = functions || [];
            })
        ].concat(app.design.query.dataSets.map(app.loadSchema))).catch(function () {
            return null;
        }).then(function () {
            app.render();

            return app.refreshPlan();
        }).then(app.refreshPreview);

        // Unsaved changes of a report are sent on their way as the page unloads; only what cannot be (a view) asks first.
        root.addEventListener('beforeunload', function (event) {
            var saved = app.flushOnUnload ? app.flushOnUnload() : !app.dirty;

            if (!saved) {
                event.preventDefault();
                event.returnValue = '';
            }
        });

        root.document.addEventListener('keydown', function (event) {
            if ((event.ctrlKey || event.metaKey) && event.key === 's') {
                event.preventDefault();
                app.save();
            }
        });
    };

    var boot = function () {
        var container = root.document.querySelector('[data-report-designer]');

        if (container && !container.dataset.started) {
            container.dataset.started = 'true';
            app.start(container);
        }
    };

    if (root.document && root.document.readyState === 'loading') {
        root.document.addEventListener('DOMContentLoaded', boot);
    } else if (root.document) {
        root.setTimeout(boot, 0);
    }
})(typeof window !== 'undefined' ? window : globalThis);
