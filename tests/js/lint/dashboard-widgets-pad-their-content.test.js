import { readdirSync, readFileSync, statSync } from 'node:fs';
import { join, relative } from 'node:path';
import { describe, expect, it } from 'vitest';

// Orchard Core's dashboard card gives a widget's body no padding (`card-body p-0`), so every dashboard widget's part
// view wraps its content in one `p-3` element. Without it the content touches the card's edges and a Bootstrap row's
// negative gutters make the card scroll sideways.
const src = join(__dirname, '..', '..', '..', 'src');
const modules = join(src, 'Modules');

// The part view each dashboard widget type shows, by the file that defines the type.
const widgetViews = {
    'Abstractions/CrestApps.OrchardCore.Reports.Abstractions/Widgets/ReportWidgetDefinitionExtensions.cs': 'CrestApps.OrchardCore.Reports/Views/ReportWidgetPart.cshtml',
    'Modules/CrestApps.OrchardCore.Reports/Widgets/Migrations/ReportDesignWidgetMigrations.cs': 'CrestApps.OrchardCore.Reports/Views/ReportDesignWidgetPart.cshtml',
    'Modules/CrestApps.OrchardCore.Calendars/Migrations/CalendarWidgetMigrations.cs': 'CrestApps.OrchardCore.Calendars/Views/CalendarWidgetPart.cshtml',
    'Modules/CrestApps.OrchardCore.Orders/Dashboard/Migrations/SalesSummaryWidgetMigrations.cs': 'CrestApps.OrchardCore.Orders/Views/SalesSummaryPart.cshtml',
    'Modules/CrestApps.OrchardCore.ProfessionalServices.Analytics/Migrations/ProfessionalServicesInsightsWidgetMigrations.cs': 'CrestApps.OrchardCore.ProfessionalServices.Analytics/Views/ProfessionalServicesInsightsWidgetPart.cshtml',
    'Modules/CrestApps.OrchardCore.Subscriptions/Migrations/SubscriptionSummaryWidgetMigrations.cs': 'CrestApps.OrchardCore.Subscriptions/Views/SubscriptionSummaryPart.cshtml',
};

function files(dir, extension, found = []) {
    for (const name of readdirSync(dir)) {
        if (name === 'node_modules' || name === 'bin' || name === 'obj' || name === 'wwwroot') {
            continue;
        }

        const path = join(dir, name);

        if (statSync(path).isDirectory()) {
            files(path, extension, found);
        } else if (name.endsWith(extension)) {
            found.push(path);
        }
    }

    return found;
}

describe('Dashboard widgets', () => {
    // Reads every C# file under src, which takes longer than the default 5 seconds on a cold disk.
    it('are all listed here with their part view', { timeout: 30000 }, () => {
        const definers = [];

        for (const folder of ['Abstractions', 'Core', 'Modules']) {
            for (const file of files(join(src, folder), '.cs')) {
                if (/\.Stereotype\(\s*("DashboardWidget"|[\w.]*DashboardWidgetStereotype)\s*\)/.test(readFileSync(file, 'utf8'))) {
                    definers.push(relative(src, file).replaceAll('\\', '/'));
                }
            }
        }

        expect(definers.sort()).toEqual(Object.keys(widgetViews).sort());
    });

    it('pad their content inside the dashboard card', () => {
        const offenders = [];

        for (const view of Object.values(widgetViews)) {
            const text = readFileSync(join(modules, view), 'utf8').replace(/@\*[\s\S]*?\*@/g, '');
            const firstTag = text.match(/<[a-z][^>]*>/i)?.[0];

            if (firstTag !== '<div class="p-3">') {
                offenders.push(`${view}: ${firstTag}`);
            }
        }

        expect(offenders).toEqual([]);
    });
});
