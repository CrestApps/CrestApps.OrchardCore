// @ts-check
/*
 * The designer's page tools: what an AI assistant on the page needs to build a survey by hand. The site's own page tools
 * read and fill the fields of a page, but they can't open an item of the outline, add one, or press a button that is not a
 * form's. The tools are registered with the standard document.modelContext, when the page has one, so the module needs no
 * other feature. They work as the signed-in user, on the draft only, and publish nothing.
 */

/**
 * @typedef {{ kind: 'question' | 'page', id: string }} Item
 * @typedef {{ id: string, title: string, questions: { id: string, title: string }[] }} OutlinePage
 * @typedef {{ type: string, preset?: string, name: string }} QuestionType
 * @typedef {object} DesignerActions
 * @property {() => OutlinePage[]} outline Lists the pages and questions.
 * @property {() => Item | null} open Gets the item open in the editor.
 * @property {() => QuestionType[]} types Lists the question types.
 * @property {() => boolean} isDirty Whether the open item has unsaved changes.
 * @property {(item: Item) => Promise<boolean>} edit Opens an item.
 * @property {(command: Record<string, any>) => Promise<string | null>} send Changes the outline and gets the new item's id.
 * @property {() => Promise<string[]>} save Saves the open item and gets the problems that stopped it.
 * @property {() => string[]} buttons Lists the buttons of the open item.
 * @property {(button: string) => boolean} press Presses a button of the open item.
 */

const nextStep = 'Read its fields with page_list_form_fields and fill them in with page_set_form_field. Press a button of buttons with surveys_press_button, such as the one that adds a branch, a condition or a choice, then read the fields again. Save it with surveys_save_item.';

/**
 * Makes the tools.
 * @param {DesignerActions} designer What the designer can do.
 * @returns {any[]} The tools, as document.modelContext.registerTool takes them.
 */
export function createPageTools(designer) {
    const requireSaved = () => {
        if (designer.isDirty()) {
            throw new Error('The open item has unsaved changes. Save it with surveys_save_item first, or ask the user what to do with them.');
        }
    };

    const requireOpen = () => {
        const item = designer.open();

        if (!item) {
            throw new Error('No page or question is open. Open one with surveys_open_item.');
        }

        return item;
    };

    /**
     * @param {Item} item The item.
     */
    const open = async item => {
        if (!await designer.edit(item)) {
            throw new Error('The item could not be opened. Read the outline again with surveys_read_outline.');
        }

        return { open: item, buttons: designer.buttons(), next: nextStep };
    };

    /**
     * @param {Record<string, any>} command The command.
     * @param {'question' | 'page'} kind What it adds.
     */
    const add = async (command, kind) => {
        requireSaved();

        const id = await designer.send(command);

        if (!id) {
            throw new Error('Nothing was added: the designer refused the change. Read the page to see why.');
        }

        return await open({ kind, id });
    };

    return [
        {
            name: 'surveys_read_outline',
            title: 'Read survey outline',
            description: 'Lists the pages and questions of the survey draft in the designer, with their ids and titles, the question types it can add, and the page or question open in the editor.',
            inputSchema: { type: 'object', properties: {} },
            annotations: { readOnlyHint: true, untrustedContentHint: true },
            execute: async () => ({ pages: designer.outline(), open: designer.open(), questionTypes: designer.types() }),
        },
        {
            name: 'surveys_open_item',
            title: 'Open page or question',
            description: 'Opens a page or a question of the survey in the designer\'s editor, so its fields can be read and changed. A page holds its branches and when it shows; a question holds its choices, its rules and when it shows.',
            inputSchema: {
                type: 'object',
                properties: { id: { type: 'string', description: 'The id of the page or question, as surveys_read_outline lists it.' } },
                required: ['id'],
            },
            annotations: { untrustedContentHint: true },
            execute: async (/** @type {any} */ input) => {
                const id = String(input?.id ?? '');
                const pages = designer.outline();
                const isPage = pages.some(page => page.id === id);

                if (!isPage && !pages.some(page => page.questions.some(question => question.id === id))) {
                    throw new Error('The survey has no page or question with that id. Read the outline with surveys_read_outline.');
                }

                requireSaved();

                return await open({ kind: isPage ? 'page' : 'question', id });
            },
        },
        {
            name: 'surveys_add_page',
            title: 'Add survey page',
            description: 'Adds an empty page at the end of the survey draft and opens it in the editor. Respondents see nothing until the user publishes the survey.',
            inputSchema: { type: 'object', properties: {} },
            annotations: { consequentialHint: true, untrustedContentHint: true },
            execute: async () => await add({ command: 'addPage' }, 'page'),
        },
        {
            name: 'surveys_add_question',
            title: 'Add survey question',
            description: 'Adds a question at the end of a page of the survey draft and opens it in the editor. Respondents see nothing until the user publishes the survey.',
            inputSchema: {
                type: 'object',
                properties: {
                    pageId: { type: 'string', description: 'The id of the page, as surveys_read_outline lists it.' },
                    questionType: { type: 'string', description: 'The name of a question type, as surveys_read_outline lists it in questionTypes.' },
                },
                required: ['pageId', 'questionType'],
            },
            annotations: { consequentialHint: true, untrustedContentHint: true },
            execute: async (/** @type {any} */ input) => {
                const wanted = String(input?.questionType ?? '').trim().toLowerCase();
                const types = designer.types();
                const type = types.find(item => item.name.toLowerCase() === wanted) ?? types.find(item => !item.preset && item.type.toLowerCase() === wanted);

                if (!type) {
                    throw new Error(`There is no question type "${input?.questionType ?? ''}". Use one of: ${types.map(item => item.name).join(', ')}.`);
                }

                if (!designer.outline().some(page => page.id === input?.pageId)) {
                    throw new Error('The survey has no page with that id. Read the outline with surveys_read_outline.');
                }

                return await add({ command: 'addQuestion', pageId: input.pageId, controlType: type.type, preset: type.preset || undefined }, 'question');
            },
        },
        {
            name: 'surveys_press_button',
            title: 'Press editor button',
            description: 'Presses a button of the page or question open in the designer, such as "Add branch", "Branch 1: Add condition" or "Choice 3: Remove". It changes only the open editor: nothing is saved until surveys_save_item.',
            inputSchema: {
                type: 'object',
                properties: { button: { type: 'string', description: 'The name of the button, as buttons lists it in the answer of the other tools.' } },
                required: ['button'],
            },
            annotations: { untrustedContentHint: true },
            execute: async (/** @type {any} */ input) => {
                const item = requireOpen();

                if (!designer.press(String(input?.button ?? ''))) {
                    throw new Error(`The open item has no button "${input?.button ?? ''}". Its buttons are: ${designer.buttons().join(', ')}.`);
                }

                return { open: item, buttons: designer.buttons(), next: nextStep };
            },
        },
        {
            name: 'surveys_save_item',
            title: 'Save page or question',
            description: 'Saves the page or question open in the designer to the survey draft. When a value is refused nothing is saved, and the answer lists the problems. Respondents see nothing until the user publishes the survey.',
            inputSchema: { type: 'object', properties: {} },
            annotations: { consequentialHint: true, untrustedContentHint: true },
            execute: async () => {
                const item = requireOpen();
                const problems = await designer.save();

                return problems.length > 0 ? { saved: false, open: item, problems } : { saved: true, open: item };
            },
        },
    ];
}

/**
 * Registers the tools with the page's ModelContext, when it has one.
 * @param {any} modelContext The page's document.modelContext, or undefined.
 * @param {any[]} tools The tools.
 */
export function registerPageTools(modelContext, tools) {
    if (typeof modelContext?.registerTool !== 'function') {
        return;
    }

    for (const tool of tools) {
        Promise.resolve(modelContext.registerTool(tool)).catch(error => console.warn(`The page tool "${tool.name}" could not be registered.`, error));
    }
}
