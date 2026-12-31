import { describe, expect, it } from 'vitest';
import { conditionLabel, offeredOperators } from '../../../src/Modules/CrestApps.OrchardCore.Surveys/Assets/js/designer/rule-builder.js';

const operators = ['Is', 'IsNot', 'IsOneOf', 'IsNoneOf', 'IsEmpty', 'IsNotEmpty', 'Contains', 'NotContains', 'StartsWith', 'EndsWith', 'GreaterThan', 'GreaterThanOrEqual', 'LessThan', 'LessThanOrEqual', 'Between', 'CountAtLeast', 'CountAtMost'].map(value => ({ value, text: value }));

// The answer of a choice question is the picked choice, so "contains Daily Grind" never holds: a rule can't be built that way.
describe('offeredOperators', () => {
    it('leaves text and number comparisons out for a question with choices', () => {
        expect(offeredOperators(operators, true, 'Is').map(item => item.value)).toEqual(['Is', 'IsNot', 'IsOneOf', 'IsNoneOf', 'IsEmpty', 'IsNotEmpty', 'CountAtLeast', 'CountAtMost']);
    });

    it('keeps the one an older rule has, so the rule still shows what it does', () => {
        expect(offeredOperators(operators, true, 'Contains').map(item => item.value)).toContain('Contains');
        expect(offeredOperators(operators, true, 'Contains').map(item => item.value)).not.toContain('StartsWith');
    });

    it('offers every one for a text or number question', () => {
        expect(offeredOperators(operators, false, 'Is')).toHaveLength(operators.length);
    });
});

describe('conditionLabel', () => {
    it('tells the conditions of a rule apart', () => {
        expect(conditionLabel('', 'Condition {0}', 0, 'Question')).toBe('Condition 1: Question');
        expect(conditionLabel('', 'Condition {0}', 1, 'Question')).toBe('Condition 2: Question');
        expect(conditionLabel('Group 1', 'Condition {0}', 0, 'Value')).toBe('Group 1: Condition 1: Value');
    });
});
