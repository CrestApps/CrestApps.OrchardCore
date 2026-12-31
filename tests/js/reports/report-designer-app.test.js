// @vitest-environment jsdom
import { beforeEach, describe, expect, it, vi } from 'vitest';

import '../../../src/Modules/CrestApps.OrchardCore.Reports/Assets/js/report-designer/designer-ui.js';
import '../../../src/Modules/CrestApps.OrchardCore.Reports/Assets/js/report-designer/designer-state.js';
import '../../../src/Modules/CrestApps.OrchardCore.Reports/Assets/js/report-designer/designer-app.js';

const designer = globalThis.CrestAppsReportDesigner;
const app = designer.app;

/**
 * Answers each request when the test says so, in any order.
 */
function requests() {
    const waiting = [];

    vi.stubGlobal('fetch', vi.fn(() => new Promise((resolve, reject) => {
        waiting.push({
            answer: (plan) => resolve({ ok: true, status: 200, headers: new Headers({ 'Content-Type': 'application/json' }), json: async () => plan, text: async () => JSON.stringify(plan) }),
            fail: () => reject(new Error('The network failed.')),
        });
    })));

    return waiting;
}

const plan = (...fields) => ({ fields: fields.map((key) => ({ key })), columns: [], errors: [] });

describe('the check of a design', () => {
    beforeEach(() => {
        app.config = { urls: { plan: '/plan', schema: '/schema' }, text: {} };
        app.design = { query: { dataSets: [], columns: [], calculatedFields: [{ name: 'margin' }] } };
        app.plan = plan();
        app.plannedFields = [];

        for (const name of ['render', 'renderIssues', 'renderDataPane', 'renderProperties', 'renderVisuals', 'renderShelves']) {
            app[name] = vi.fn();
        }
    });

    it('keeps the answer about the latest design when an older one comes in later', async () => {
        // The first check is of a broken formula, the second of the corrected one.
        const sent = requests();
        const first = app.refreshPlan();
        const second = app.refreshPlan();

        sent[1].answer(plan('margin'));
        await second;
        sent[0].answer(plan());
        await first;

        expect(app.plan.fields.map((field) => field.key)).toEqual(['margin']);
        expect(app.renderDataPane).toHaveBeenCalledTimes(1);
    });

    it('does not report an older check that fails after a newer one came in', async () => {
        const sent = requests();
        const first = app.refreshPlan();
        const second = app.refreshPlan();

        sent[1].answer(plan('margin'));
        await second;
        sent[0].fail();
        await first;

        expect(app.plan.errors).toEqual([]);
    });

    it('reports the latest check when it fails', async () => {
        const sent = requests();
        const only = app.refreshPlan();

        sent[0].fail();
        await only;

        expect(app.plan.errors).toHaveLength(1);
    });

    it('drops the answer about a query the builder no longer shows', async () => {
        const sent = requests();
        const other = { id: 'other', query: { dataSets: [{ alias: 'u', source: 'Users', dataSet: 'Users' }], columns: [], calculatedFields: [] } };

        app.queries = () => [other];

        const first = app.refreshPlan();
        const switched = app.useQuery('other');

        // The other query is checked once the fields of its data set are here.
        sent[0].answer(plan('margin'));
        await first;

        expect(app.plan.fields).toEqual([]);

        sent[1].answer({ fields: [] });
        await vi.waitFor(() => expect(sent).toHaveLength(3));
        sent[2].answer(plan('rows'));
        await switched;

        expect(app.plan.fields.map((field) => field.key)).toEqual(['rows']);
    });
});
