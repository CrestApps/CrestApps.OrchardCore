import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';

// The lists of projects, allocations, changes and time approvals draw their toolbar filters with the shared
// CommerceAdminListFilters shape. Its selects name the form they submit and its script submits it, so the form's id must
// be the one the controller passes to CreateAdminListFiltersAsync (or to AdminListShapes.FiltersAsync, which calls it),
// and the page must load the script.
const modules = join('src', 'Modules');
const lists = [
    ['CrestApps.OrchardCore.Projects', 'Projects', 'Projects', 'projects-filter'],
    ['CrestApps.OrchardCore.ResourcePlanning', 'Allocations', 'Allocations', 'allocations-filter'],
    ['CrestApps.OrchardCore.Tickets.Changes', 'Changes', 'Changes', 'changes-filter'],
    ['CrestApps.OrchardCore.TimeTracker.Approvals', 'TimeApprovals', 'TimeApprovals', 'time-approvals-filter'],
];

describe('Professional services list filters', () => {
    it.each(lists)('%s %s submit the form of the list', (module, controller, list, formId) => {
        const code = readFileSync(join(modules, module, 'Controllers', `${controller}Controller.cs`), 'utf8');
        const view = readFileSync(join(modules, module, 'Views', controller, 'Index.cshtml'), 'utf8');

        expect(code).toMatch(new RegExp(`(?:CreateAdminListFiltersAsync|\\.FiltersAsync)\\(\\s*"${list}",\\s*"${formId}"`));
        expect(view).toMatch(new RegExp(`<form [^>]*method="get" id="${formId}"`));
        expect(view).toContain('<script asp-name="crestapps-admin-list-filters"');
        expect(view).toContain('<style asp-name="bootstrap-select">');
        expect(view).not.toContain('this.form.submit()');
    });
});
