import { describe, expect, it, vi } from 'vitest';
import { createPageTools, registerPageTools } from '../../../src/Modules/CrestApps.OrchardCore.Surveys/Assets/js/designer/page-tools.js';

/**
 * A designer with one page and one question, whose actions a test can replace.
 * @param {Record<string, any>} [actions] The actions.
 */
function designer(actions = {}) {
    let open = null;

    return {
        outline: () => [{ id: 'p1', title: 'Screening', questions: [{ id: 'q1', title: '1. Do you drink coffee?' }] }],
        open: () => open,
        types: () => [{ type: 'SingleChoice', name: 'Single choice' }, { type: 'SingleChoice', preset: 'dropdown', name: 'Drop-down' }],
        isDirty: () => false,
        edit: vi.fn(async item => {
            open = item;

            return true;
        }),
        send: vi.fn(async () => 'new1'),
        save: vi.fn(async () => []),
        buttons: () => ['Add branch', 'Branch 1: Add condition'],
        press: vi.fn(name => name === 'Add branch'),
        ...actions,
    };
}

const tool = (actions, name) => createPageTools(actions).find(item => item.name === name);

describe('the designer page tools', () => {
    it('open a page or a question by its id', async () => {
        const actions = designer();

        const page = await tool(actions, 'surveys_open_item').execute({ id: 'p1' });
        await tool(actions, 'surveys_open_item').execute({ id: 'q1' });

        expect(actions.edit.mock.calls.map(call => call[0])).toEqual([{ kind: 'page', id: 'p1' }, { kind: 'question', id: 'q1' }]);
        expect(page.buttons).toContain('Add branch');
        await expect(tool(actions, 'surveys_open_item').execute({ id: 'other' })).rejects.toThrow('no page or question');
    });

    it('never drop unsaved changes', async () => {
        const actions = designer({ isDirty: () => true });

        await expect(tool(actions, 'surveys_open_item').execute({ id: 'q1' })).rejects.toThrow('unsaved changes');
        await expect(tool(actions, 'surveys_add_page').execute({})).rejects.toThrow('unsaved changes');
        expect(actions.edit).not.toHaveBeenCalled();
        expect(actions.send).not.toHaveBeenCalled();
    });

    it('add a question of a type by its name, and open it', async () => {
        const actions = designer();

        const result = await tool(actions, 'surveys_add_question').execute({ pageId: 'p1', questionType: 'drop-down' });

        expect(actions.send).toHaveBeenCalledWith({ command: 'addQuestion', pageId: 'p1', controlType: 'SingleChoice', preset: 'dropdown' });
        expect(result.open).toEqual({ kind: 'question', id: 'new1' });
        await expect(tool(actions, 'surveys_add_question').execute({ pageId: 'p1', questionType: 'Telepathy' })).rejects.toThrow('Single choice, Drop-down');
        await expect(tool(actions, 'surveys_add_question').execute({ pageId: 'p9', questionType: 'Single choice' })).rejects.toThrow('no page');
    });

    it('press only a button the open item has', async () => {
        const actions = designer();

        await expect(tool(actions, 'surveys_press_button').execute({ button: 'Add branch' })).rejects.toThrow('No page or question is open');
        await tool(actions, 'surveys_open_item').execute({ id: 'p1' });
        await tool(actions, 'surveys_press_button').execute({ button: 'Add branch' });

        await expect(tool(actions, 'surveys_press_button').execute({ button: 'Publish' })).rejects.toThrow('Branch 1: Add condition');
    });

    it('answer the problems of a save that was refused', async () => {
        const actions = designer({ save: async () => ['Code: Fill out this field.'] });
        await tool(actions, 'surveys_open_item').execute({ id: 'p1' });

        expect(await tool(actions, 'surveys_save_item').execute({})).toMatchObject({ saved: false, problems: ['Code: Fill out this field.'] });
    });

    it('ask the user before anything is saved, and only then', () => {
        const consequential = createPageTools(designer()).filter(item => item.annotations.consequentialHint).map(item => item.name);

        expect(consequential).toEqual(['surveys_add_page', 'surveys_add_question', 'surveys_save_item']);
    });

    it('register with the page when it takes tools, and do nothing otherwise', () => {
        const registerTool = vi.fn(async () => {});

        registerPageTools({ registerTool }, createPageTools(designer()));
        registerPageTools(undefined, createPageTools(designer()));

        expect(registerTool).toHaveBeenCalledTimes(6);
    });
});
