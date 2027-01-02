import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';

// The list editors of the service desk and assets (a template's child tickets, an escalation chain's steps, approval
// steps, the change risk questions and points, an asset type's attributes and meters) add and remove rows with the
// shared crestapps-repeater. Each renders its saved rows and the template of a new row from one partial, and the code
// that builds it no longer pads the list with blank rows for the user to fill.
const modules = join(__dirname, '..', '..', '..', 'src', 'Modules');

const editors = [
    [join('CrestApps.OrchardCore.Tickets', 'Views', 'TicketTemplateChildren.Edit.cshtml'), ['_TicketTemplateChildRow']],
    [join('CrestApps.OrchardCore.Tickets', 'Views', 'TicketEscalationChainSteps.Edit.cshtml'), ['_TicketEscalationStepRow']],
    [join('CrestApps.OrchardCore.Tickets', 'Views', 'Shared', '_TicketApprovalStepsEditor.cshtml'), ['_TicketApprovalStepRow']],
    [join('CrestApps.OrchardCore.Tickets.Changes', 'Views', 'ChangeRiskSettings.Edit.cshtml'), ['_ChangeRiskQuestionRow', '_ChangeRiskWeightRow']],
    [join('CrestApps.OrchardCore.Assets', 'Views', 'AssetTypeAttributes.Edit.cshtml'), ['_AssetTypeAttributeRow']],
    [join('CrestApps.OrchardCore.Assets', 'Views', 'AssetTypeMeters.Edit.cshtml'), ['_AssetTypeMeterRow']],
];

const builders = [
    [join('CrestApps.OrchardCore.Tickets', 'Templates', 'TicketTemplateDisplayDriver.cs'), /Children\.Add\(new /],
    [join('CrestApps.OrchardCore.Tickets', 'Escalations', 'TicketEscalationChainDisplayDriver.cs'), /Steps\.Add\(new /],
    [join('CrestApps.OrchardCore.Tickets', 'Approvals', 'TicketApprovalSettingsDisplayDriver.cs'), /Steps\.Add\(new /],
    [join('CrestApps.OrchardCore.Tickets', 'Drivers', 'TicketCategoryCatalogDisplayDriver.cs'), /ApprovalSteps\.Add\(new /],
    [join('CrestApps.OrchardCore.Tickets.Changes', 'Drivers', 'ChangeRiskSettingsDisplayDriver.cs'), /(Questions|Weights)\.Add\(new /],
    [join('CrestApps.OrchardCore.Assets', 'Controllers', 'AssetTypesController.cs'), /(Attributes|Meters)\.Add\(new /],
];

describe('Service desk list editors', () => {
    it.each(editors)('%s renders its rows and their template from the same partial', (file, partials) => {
        const text = readFileSync(join(modules, file), 'utf8');
        const templates = [...text.matchAll(/<template data-repeater-template>([\s\S]*?)<\/template>/g)].map(match => match[1].trim());

        expect(text).toContain('data-repeater-add');
        expect(templates).toHaveLength(partials.length);

        partials.forEach((partial, index) => {
            expect(templates[index].startsWith(`<partial name="${partial}"`)).toBe(true);
            expect(text.split(`<partial name="${partial}"`).length - 1).toBe(2);
        });
    });

    it.each(builders)('%s adds no blank rows', (file, blankRow) => {
        const text = readFileSync(join(modules, file), 'utf8');

        expect(text).not.toMatch(blankRow);
    });
});
