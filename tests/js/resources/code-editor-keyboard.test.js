import { describe, expect, it, vi } from 'vitest';
import { watchEditor, watchEditors } from '../../../src/Modules/CrestApps.OrchardCore.Resources/Assets/js/code-editor-keyboard.js';

const KeyCode = { Tab: 2, Shift: 4, Escape: 9, KeyA: 31 };

function createEditor() {
    const listeners = {};

    return {
        onKeyDown: listener => { listeners.keydown = listener; },
        onDidBlurEditorWidget: listener => { listeners.blur = listener; },
        // Whether the editor gets the key, and not only the browser.
        gets: keyCode => {
            const stopPropagation = vi.fn();
            listeners.keydown({ keyCode, stopPropagation });

            return stopPropagation.mock.calls.length === 0;
        },
        blur: () => listeners.blur(),
    };
}

describe('code-editor-keyboard', () => {
    it('lets Tab and Shift+Tab leave the editor after Esc', () => {
        const editor = createEditor();
        watchEditor(editor, { KeyCode });

        expect(editor.gets(KeyCode.Tab)).toBe(true);
        expect(editor.gets(KeyCode.Escape)).toBe(true);
        expect(editor.gets(KeyCode.Shift)).toBe(true);
        expect(editor.gets(KeyCode.Tab)).toBe(false);
    });

    it.each([['typing', editor => editor.gets(KeyCode.KeyA)], ['leaving', editor => editor.blur()]])('indents with Tab again after %s', (_, act) => {
        const editor = createEditor();
        watchEditor(editor, { KeyCode });

        editor.gets(KeyCode.Escape);
        act(editor);

        expect(editor.gets(KeyCode.Tab)).toBe(true);
    });

    it('watches the editors of the page and the ones it adds, and shows the hint', () => {
        const hint = { hidden: true };
        const first = createEditor();
        const second = createEditor();
        let created;

        watchEditors({ KeyCode, editor: { getEditors: () => [first], onDidCreateEditor: listener => { created = listener; } } }, { querySelectorAll: () => [hint] });
        created(second);
        created(second);
        first.gets(KeyCode.Escape);
        second.gets(KeyCode.Escape);

        expect(first.gets(KeyCode.Tab)).toBe(false);
        expect(second.gets(KeyCode.Tab)).toBe(false);
        expect(hint.hidden).toBe(false);
    });
});
