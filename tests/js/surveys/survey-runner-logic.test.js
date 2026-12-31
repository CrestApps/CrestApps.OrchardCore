import { describe, expect, it } from 'vitest';
import {
    evaluateRules,
    formatTimeLeft,
    isChoiceHidden,
    isLockedMarker,
    isQuestionHidden,
    isRetryable,
    kioskActivityEvents,
    lockAttribute,
    needsConfirm,
    readAnswers,
    retryDelay,
    ruledItems,
    submitsAtTimeUp,
} from '../../../src/Modules/CrestApps.OrchardCore.Surveys/Assets/js/survey-runner-logic.js';

const showWhen = (source, value) => ({ Match: 'All', Conditions: [{ Source: source, Operator: 'Is', Values: [value] }] });

describe('readAnswers', () => {
    it('groups values by question and row and ignores other fields', () => {
        const answers = readAnswers([
            ['q.a', 'yes'],
            ['q.b', 'x'],
            ['q.b', 'y'],
            ['q.m.row1', '3'],
            ['q.a.other', 'free text'],
            ['pageId', 'p1'],
            ['q.c', '  '],
        ]);

        expect(answers.get('a')).toEqual(['yes']);
        expect(answers.get('b')).toEqual(['x', 'y']);
        expect(answers.get('m.row1')).toEqual(['3']);
        expect(answers.get('c')).toEqual([]);
        expect(answers.has('pageId')).toBe(false);
        expect(answers.has('a.other')).toBe(false);
    });

    it('leaves out the questions the server does not count as answered yet', () => {
        // An untouched slider posts its middle value, which the server ignores until the respondent sets it.
        const answers = readAnswers([['q.s', '5'], ['q.t', 'x']], new Set(['s']));

        expect(answers.has('s')).toBe(false);
        expect(answers.get('t')).toEqual(['x']);
    });
});

describe('evaluateRules', () => {
    it('hides a question whose rule is not met, and closes a chain', () => {
        const rules = {
            'q:b': showWhen('a', 'yes'),
            'q:c': showWhen('b', 'yes'),
        };

        const hidden = evaluateRules(rules, new Map([['a', ['no']], ['b', ['yes']]]), new Set(['a', 'b', 'c']));

        expect([...hidden.questions].sort()).toEqual(['b', 'c']);
    });

    it('shows a question whose rule is met', () => {
        const hidden = evaluateRules({ 'q:b': showWhen('a', 'yes') }, new Map([['a', ['yes']]]), new Set(['a', 'b']));

        expect(hidden.questions.size).toBe(0);
    });

    it('hides choices by question', () => {
        const hidden = evaluateRules({ 'c:b:x': showWhen('a', 'yes') }, new Map([['a', ['no']]]), new Set(['a', 'b']));

        expect(hidden.choices.get('b')).toEqual(new Set(['x']));
    });

    it('ignores sources that are not on the page', () => {
        const hidden = evaluateRules({ 'q:b': showWhen('earlier', 'yes') }, new Map(), new Set(['b']));

        expect(hidden.questions.size).toBe(0);
    });
});

describe('items the server decides', () => {
    it('keeps a question whose rule the page cannot judge as the server showed it', () => {
        // q:b reads this page; q:c reads an earlier page, so only the server knows it is hidden.
        const rules = { 'q:b': showWhen('a', 'yes') };
        const hidden = evaluateRules(rules, new Map([['a', ['yes']]]), new Set(['a', 'b', 'c']), new Set(['c']));
        const ruled = ruledItems(rules);

        expect(isQuestionHidden('b', false, true, hidden.questions, ruled.questions)).toBe(false);
        expect(isQuestionHidden('c', false, true, hidden.questions, ruled.questions)).toBe(true);
        expect(isQuestionHidden('a', false, false, hidden.questions, ruled.questions)).toBe(false);
    });

    it('keeps a choice whose rule the page cannot judge as the server showed it', () => {
        const rules = { 'c:b:x': showWhen('a', 'yes') };
        const hidden = evaluateRules(rules, new Map([['a', ['no']]]), new Set(['a', 'b']));
        const ruled = ruledItems(rules);

        expect(isChoiceHidden('x', false, hidden.choices.get('b'), ruled.choices.get('b'))).toBe(true);
        expect(isChoiceHidden('y', true, hidden.choices.get('b'), ruled.choices.get('b'))).toBe(true);
        expect(isChoiceHidden('z', false, hidden.choices.get('b'), ruled.choices.get('b'))).toBe(false);
    });

    it('follows the server for every item when it answers', () => {
        expect(isQuestionHidden('c', false, true, new Set())).toBe(false);
        expect(isChoiceHidden('y', true, undefined)).toBe(false);
    });

    it('withholds the answer of a question a rule of the server hides, and only of such a one', () => {
        const rule = { Match: 'All', Conditions: [{ Source: 'c', Operator: 'IsNot', Values: ['yes'] }] };
        const evaluate = (withheldNow) => evaluateRules({ 'q:b': rule }, new Map([['c', []]]), new Set(['b', 'c']), withheldNow).questions.has('b');

        expect(evaluate(new Set())).toBe(false);
        expect(evaluate(new Set(['c']))).toBe(true);
    });
});

describe('isQuestionHidden', () => {
    it('follows the rules for an answer that is not locked', () => {
        expect(isQuestionHidden('q2', false, false, new Set(['q2']))).toBe(true);
        expect(isQuestionHidden('q2', false, true, new Set())).toBe(false);
    });

    it('keeps a locked answer as the server showed it, whatever the rules say', () => {
        // The server refuses a change that would hide a checked answer, so the page must not hide it either.
        expect(isQuestionHidden('q2', true, false, new Set(['q2']))).toBe(false);
        expect(isQuestionHidden('q2', true, true, new Set())).toBe(true);
    });
});

describe('lockAttribute', () => {
    it('disables choice controls, where readonly does nothing', () => {
        expect(lockAttribute('INPUT', 'radio')).toBe('disabled');
        expect(lockAttribute('INPUT', 'checkbox')).toBe('disabled');
        expect(lockAttribute('SELECT', '')).toBe('disabled');
    });

    it('makes text-like controls read-only and leaves hidden inputs alone', () => {
        expect(lockAttribute('INPUT', 'text')).toBe('readonly');
        expect(lockAttribute('TEXTAREA', '')).toBe('readonly');
        expect(lockAttribute('INPUT', 'hidden')).toBeNull();
    });
});

describe('formatTimeLeft', () => {
    it('formats minutes and hours', () => {
        expect(formatTimeLeft(65_000)).toBe('1:05');
        expect(formatTimeLeft(3_725_000)).toBe('1:02:05');
        expect(formatTimeLeft(-5)).toBe('0:00');
    });
});

describe('retryDelay', () => {
    it('waits the Retry-After seconds of the server, within one and thirty seconds', () => {
        expect(retryDelay('4', 1)).toBe(4000);
        expect(retryDelay('0', 1)).toBe(1000);
        expect(retryDelay('120', 1)).toBe(30000);
    });

    it('doubles the wait with each attempt when the server sends no Retry-After', () => {
        expect(retryDelay(null, 1)).toBe(2000);
        expect(retryDelay(null, 2)).toBe(4000);
        expect(retryDelay('soon', 3)).toBe(8000);
        expect(retryDelay(null, 10)).toBe(30000);
    });
});

describe('isRetryable', () => {
    it('retries only a request the server did not handle', () => {
        expect(isRetryable(429)).toBe(true);
        expect(isRetryable(503)).toBe(true);
        expect(isRetryable(200)).toBe(false);
        expect(isRetryable(400)).toBe(false);
        expect(isRetryable(500)).toBe(false);
    });
});

describe('kioskActivityEvents', () => {
    it('counts reading a page (moving the mouse or the focus, scrolling) as being there, not only typing', () => {
        expect(kioskActivityEvents).toEqual(expect.arrayContaining(['mousemove', 'focusin', 'scroll', 'keydown', 'pointerdown']));
    });
});

describe('needsConfirm', () => {
    it('asks before the respondent finishes, but not when the time is up', () => {
        expect(needsConfirm('finish', 'Submit your answers?', false)).toBe(true);
        expect(needsConfirm('finish', 'Submit your answers?', true)).toBe(false);
    });

    it('never asks for another button or without a message', () => {
        expect(needsConfirm('next', 'Submit your answers?', false)).toBe(false);
        expect(needsConfirm('finish', '', false)).toBe(false);
        expect(needsConfirm(undefined, 'Submit your answers?', false)).toBe(false);
    });
});

describe('submitsAtTimeUp', () => {
    it('sends the answers when the time runs out unless the survey ends unfinished responses instead', () => {
        expect(submitsAtTimeUp('true')).toBe(true);
        expect(submitsAtTimeUp(undefined)).toBe(true);
        expect(submitsAtTimeUp('false')).toBe(false);
    });
});

describe('isLockedMarker', () => {
    it('reads a question as locked only when its marker says true', () => {
        // The page renders the marker with an empty value on every question that is not locked.
        expect(isLockedMarker('true')).toBe(true);
        expect(isLockedMarker('')).toBe(false);
        expect(isLockedMarker(null)).toBe(false);
    });
});
