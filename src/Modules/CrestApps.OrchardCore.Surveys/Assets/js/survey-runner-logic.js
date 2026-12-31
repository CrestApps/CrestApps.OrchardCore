// @ts-check

// The pure parts of the survey runner: reading a form's answers by question, evaluating the plain rules the server sent
// with the shared Conditions evaluator, and formatting the time left. survey-runner.js wires them to the page.

import { getHidden, withheld } from '../../../CrestApps.OrchardCore.Resources/Assets/js/conditions.js';

/**
 * @typedef {import('../../../CrestApps.OrchardCore.Resources/Assets/js/conditions.js').Rule} Rule
 */

const prefix = 'q.';

/**
 * Groups the values of a form by question id and row: `q.{id}` gives the question, `q.{id}.{row}` a row of it.
 * Questions in `unset` are left out, as the server doesn't count them as answered (a slider the respondent hasn't
 * set still posts its middle value).
 * @param {Iterable<[string, FormDataEntryValue]>} entries the form entries
 * @param {Set<string>} [unset] the ids of questions whose posted values don't count yet
 * @returns {Map<string, string[]>} the values by source key (`{id}` or `{id}.{row}`)
 */
export function readAnswers(entries, unset) {
    /** @type {Map<string, string[]>} */
    const answers = new Map();

    for (const [name, value] of entries) {
        if (!name.startsWith(prefix) || typeof value !== 'string') {
            continue;
        }

        const key = name.substring(prefix.length);

        if (key.endsWith('.other') || unset?.has(key.split('.')[0])) {
            continue;
        }

        const trimmed = value.trim();
        const values = answers.get(key) ?? [];

        if (trimmed !== '') {
            values.push(trimmed);
        }

        answers.set(key, values);
    }

    return answers;
}

/**
 * Works out which items the plain rules hide, with the answers of the page.
 * @param {Record<string, Rule>} rules the rules by key (`q:{id}`, `c:{questionId}:{choiceId}`)
 * @param {Map<string, string[]>} answers the answers by source key
 * @param {Set<string>} questionIds the ids of the questions on the page
 * @param {Set<string>} [withheldNow] the questions a rule of the server hides: their answers are withheld. One hidden for
 * another reason, such as having no choice carried forward to it, is only unanswered, as it is on the server
 * @returns {{ questions: Set<string>, choices: Map<string, Set<string>> }} the hidden questions and choices
 */
export function evaluateRules(rules, answers, questionIds, withheldNow) {
    // The rule of a question is keyed by the question id, the source conditions use, so the shared evaluator withholds
    // the answer of a hidden question and a chain of rules closes.
    /** @type {Record<string, Rule>} */
    const keyed = {};

    for (const [key, rule] of Object.entries(rules ?? {})) {
        keyed[key.startsWith('q:') ? key.substring(2) : key] = rule;
    }

    const hiddenKeys = getHidden(keyed, (source) => {
        const questionId = source.split('.')[0];

        if (!questionIds.has(questionId)) {
            return null;
        }

        return withheldNow?.has(questionId) && !Object.hasOwn(keyed, questionId) ? withheld : { values: answers.get(source) ?? [] };
    });

    /** @type {Set<string>} */
    const questions = new Set();
    /** @type {Map<string, Set<string>>} */
    const choices = new Map();

    for (const key of hiddenKeys) {
        if (key.startsWith('c:')) {
            const [, questionId, choiceId] = key.split(':');
            const set = choices.get(questionId) ?? new Set();

            set.add(choiceId);
            choices.set(questionId, set);
        } else {
            questions.add(key);
        }
    }

    return { questions, choices };
}

/**
 * Lists the questions and choices the plain rules decide. The page can't judge any other item: its rule reads an earlier
 * page, a formula or a score, so it keeps the visibility the server gave it.
 * @param {Record<string, Rule>} rules the rules by key (`q:{id}`, `c:{questionId}:{choiceId}`)
 * @returns {{ questions: Set<string>, choices: Map<string, Set<string>> }} the questions and choices with a plain rule
 */
export function ruledItems(rules) {
    /** @type {Set<string>} */
    const questions = new Set();
    /** @type {Map<string, Set<string>>} */
    const choices = new Map();

    for (const key of Object.keys(rules ?? {})) {
        if (key.startsWith('c:')) {
            const [, questionId, choiceId] = key.split(':');

            choices.set(questionId, (choices.get(questionId) ?? new Set()).add(choiceId));
        } else {
            questions.add(key.substring(2));
        }
    }

    return { questions, choices };
}

/**
 * Works out whether a question shows after the rules ran. A checked (locked) answer keeps the visibility the server gave
 * it: the server refuses a change that would skip or hide it, so the page must not look as if the change had hidden it.
 * So does a question the rules that ran don't decide.
 * @param {string} questionId the question
 * @param {boolean} locked whether its answer is checked and locked
 * @param {boolean} hiddenNow whether it is hidden now
 * @param {Set<string>} hiddenQuestions the questions the rules hide
 * @param {Set<string>} [ruledQuestions] the questions the rules decide, or undefined when they decide every question
 * @returns {boolean} whether it is hidden
 */
export function isQuestionHidden(questionId, locked, hiddenNow, hiddenQuestions, ruledQuestions) {
    return locked || (ruledQuestions && !ruledQuestions.has(questionId)) ? hiddenNow : hiddenQuestions.has(questionId);
}

/**
 * Works out whether a choice shows after the rules ran: a choice the rules that ran don't decide stays as it is.
 * @param {string} choiceId the choice
 * @param {boolean} hiddenNow whether it is hidden now
 * @param {Set<string> | undefined} hiddenChoices the choices of its question the rules hide
 * @param {Set<string>} [ruledChoices] the choices of its question the rules decide, or undefined when they decide all
 * @returns {boolean} whether it is hidden
 */
export function isChoiceHidden(choiceId, hiddenNow, hiddenChoices, ruledChoices) {
    return ruledChoices && !ruledChoices.has(choiceId) ? hiddenNow : hiddenChoices?.has(choiceId) === true;
}

/**
 * Reads the locked marker of a question (`data-survey-locked`): only "true" means its answer is checked and locked.
 * The page writes the attribute on every question, with an empty value when it is not locked, so its presence alone
 * says nothing.
 * @param {string | null} value the attribute's value, or null when it is missing
 * @returns {boolean} whether the answer is locked
 */
export function isLockedMarker(value) {
    return value === 'true';
}

/**
 * Works out how the runner locks a form control once its answer is checked. `readonly` does nothing on a radio, a
 * checkbox or a drop-down, so those are disabled, as the server renders a locked answer (the server never reads a locked
 * answer from a post anyway); text-like controls become read-only, and hidden inputs stay as they are.
 * @param {string} tagName the element's tag name
 * @param {string} type the input's type, or an empty string
 * @returns {'disabled' | 'readonly' | null} the attribute to set, or null
 */
export function lockAttribute(tagName, type) {
    const tag = tagName.toUpperCase();
    const kind = (type ?? '').toLowerCase();

    if (tag === 'SELECT' || (tag === 'INPUT' && (kind === 'radio' || kind === 'checkbox'))) {
        return 'disabled';
    }

    return tag === 'INPUT' && kind === 'hidden' ? null : 'readonly';
}

/**
 * Works out whether the runner asks the respondent to confirm before the page is posted: only for Finish, when the
 * survey asks for a confirmation, and never when the time is up, since the survey is submitted then anyway.
 * @param {string | undefined} submitterValue the value of the button that posts the page
 * @param {string | undefined} message the confirmation message, when the survey asks for one
 * @param {boolean} timeUp whether the time limit ran out
 * @returns {boolean} whether to ask
 */
export function needsConfirm(submitterValue, message, timeUp) {
    return submitterValue === 'finish' && !!message && !timeUp;
}

/**
 * Whether the page sends the answers when the time runs out. A survey that doesn't submit unfinished responses ends
 * them unfinished on the server instead, so the page only says the time is up.
 * @param {string | undefined} autoSubmit the form's data-auto-submit value
 * @returns {boolean} whether to submit
 */
export function submitsAtTimeUp(autoSubmit) {
    return autoSubmit !== 'false';
}

/**
 * Formats the time left as m:ss, or h:mm:ss past an hour.
 * @param {number} milliseconds the time left
 * @returns {string} the text
 */
export function formatTimeLeft(milliseconds) {
    const total = Math.max(0, Math.floor(milliseconds / 1000));
    const hours = Math.floor(total / 3600);
    const minutes = Math.floor((total % 3600) / 60);
    const seconds = total % 60;
    const pad = (/** @type {number} */ value) => String(value).padStart(2, '0');

    return hours > 0 ? `${hours}:${pad(minutes)}:${pad(seconds)}` : `${minutes}:${pad(seconds)}`;
}

/**
 * Works out how long the runner waits before it sends a request again after the server refused it as too many
 * (status 429) or unavailable (503): the server's Retry-After seconds when it sends them, else a delay that doubles
 * with each attempt, never under one second nor over thirty.
 * @param {string | null} retryAfter the Retry-After header, or null
 * @param {number} attempt the attempt that was refused, from 1
 * @returns {number} the delay in milliseconds
 */
export function retryDelay(retryAfter, attempt) {
    const seconds = Number.parseInt(retryAfter ?? '', 10);
    const delay = Number.isFinite(seconds) && seconds >= 0 ? seconds : 2 ** Math.max(attempt, 1);

    return Math.min(Math.max(delay, 1), 30) * 1000;
}

/**
 * Gets whether a response status means the request was not handled and may be sent again as it is: too many requests
 * (429) or the server is unavailable (503).
 * @param {number} status the status
 * @returns {boolean} whether to retry
 */
export function isRetryable(status) {
    return status === 429 || status === 503;
}

/**
 * Returns a debounced function that runs the last call after a quiet time.
 * @template {(...args: any[]) => void} T
 * @param {T} work the function
 * @param {number} delay the quiet time in milliseconds
 * @returns {(...args: Parameters<T>) => void} the debounced function
 */
export function debounce(work, delay) {
    /** @type {ReturnType<typeof setTimeout> | undefined} */
    let timer;

    return (...args) => {
        clearTimeout(timer);
        timer = setTimeout(() => work(...args), delay);
    };
}

/**
 * The events that show someone is at a kiosk: each starts its idle time again. Reading a long page moves the mouse or
 * the focus and scrolls, so it never counts as leaving the page.
 * @type {readonly string[]}
 */
export const kioskActivityEvents = Object.freeze(['input', 'change', 'keydown', 'pointerdown', 'pointermove', 'mousemove', 'focusin', 'wheel', 'scroll', 'touchstart']);
