import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';

// The lists edited inside the project, project template, task, staff and capacity profile editors add and remove their
// rows with the shared crestapps-repeater, and draw the saved rows and the add button's template from one partial, so
// a new row never misses a field. Their drivers no longer pad the lists with blank rows for the user to fill.
const modules = join('src', 'Modules');
const editors = [
    ['CrestApps.OrchardCore.Projects', 'ProjectPhases.Edit.cshtml', '_ProjectPhaseRow'],
    ['CrestApps.OrchardCore.Projects', 'ProjectBudgetLines.Edit.cshtml', '_ProjectBudgetRow'],
    ['CrestApps.OrchardCore.Projects', 'ProjectTemplateTasks.Edit.cshtml', '_ProjectTemplateTaskRow'],
    ['CrestApps.OrchardCore.Projects', 'ProjectTaskFields.Edit.cshtml', '_ProjectDependencyRow'],
    ['CrestApps.OrchardCore.Teams', 'StaffTeams.Edit.cshtml', '_StaffTeamRow'],
    ['CrestApps.OrchardCore.ResourcePlanning', 'CapacityProfileWorkingTime.Edit.cshtml', '_CapacityShiftRow'],
];
const drivers = [
    ['CrestApps.OrchardCore.Projects', 'Drivers', 'ProjectDisplayDriver.cs'],
    ['CrestApps.OrchardCore.Projects', 'Drivers', 'ProjectTemplateDisplayDriver.cs'],
    ['CrestApps.OrchardCore.Projects', 'Drivers', 'ProjectTaskDisplayDriver.cs'],
    ['CrestApps.OrchardCore.Teams', 'Staff', 'StaffTeamsDisplayDriver.cs'],
    ['CrestApps.OrchardCore.ResourcePlanning', 'Drivers', 'CapacityProfileDisplayDriver.cs'],
];

describe('Professional services list editors', () => {
    it.each(editors)('%s %s adds and removes rows with the repeater', (module, view, partial) => {
        const text = readFileSync(join(modules, module, 'Views', view), 'utf8');
        const row = readFileSync(join(modules, module, 'Views', 'Shared', `${partial}.cshtml`), 'utf8');

        expect(text).toContain('data-repeater');
        expect(text).toContain('data-repeater-add');
        expect(text).toContain('<script asp-name="crestapps-repeater"');
        expect(text.match(new RegExp(`<partial name="${partial}"`, 'g'))?.length).toBe(2);
        expect(row).toContain('data-repeater-row');
        expect(row).toContain('data-repeater-remove');
        expect(row).toMatch(/name="@\(Model\.Prefix\)\.Index"/);
    });

    it.each(drivers)('%s %s pads no list with blank rows', (...parts) => {
        const text = readFileSync(join(modules, ...parts), 'utf8');

        expect(text).not.toMatch(/Empty\w*Rows/);
    });
});
