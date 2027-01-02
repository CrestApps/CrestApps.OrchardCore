// @vitest-environment jsdom
import { afterEach, describe, expect, it, vi } from 'vitest';

import {
    askForOverride,
    readOverridableRefusal,
    sendOverride,
} from '../../../src/Modules/CrestApps.OrchardCore.Telephony/Assets/js/soft-phone/refusal-override.js';

const refused = { succeeded: false, decisionId: 'decision-1', overridableReasons: ["It's outside the hours."] };

describe('readOverridableRefusal', () => {
    it('offers a refusal the server says can be set aside, to someone who may', () => {
        expect(readOverridableRefusal(refused, '/override')).toEqual({ decisionId: 'decision-1', reasons: ["It's outside the hours."] });
    });

    it('never offers a final refusal, a call that was placed, or anything to someone who may not', () => {
        expect(readOverridableRefusal({ ...refused, overridableReasons: [] }, '/override')).toBeNull();
        expect(readOverridableRefusal({ ...refused, succeeded: true }, '/override')).toBeNull();
        expect(readOverridableRefusal({ ...refused, decisionId: null }, '/override')).toBeNull();
        expect(readOverridableRefusal(refused, '')).toBeNull();
        expect(readOverridableRefusal(null, '/override')).toBeNull();
    });
});

describe('sendOverride', () => {
    const options = { url: '/override', antiForgeryToken: 'token', decisionId: 'decision-1', reason: 'They asked & said so', failedText: 'Failed.' };

    it('sends the reason with the page token', async () => {
        const fetch = vi.fn().mockResolvedValue({ status: 204 });

        expect(await sendOverride({ ...options, fetch })).toBeNull();

        const [url, request] = fetch.mock.calls[0];

        expect(url).toBe('/override');
        expect(request.headers.RequestVerificationToken).toBe('token');
        expect(Object.fromEntries(new URLSearchParams(request.body))).toEqual({ decisionId: 'decision-1', reason: 'They asked & said so' });
    });

    it('returns what went wrong', async () => {
        const answer = (response) => sendOverride({ ...options, fetch: vi.fn().mockResolvedValue(response) });

        expect(await answer({ status: 403, json: () => Promise.resolve({ detail: 'You may not.' }) })).toBe('You may not.');
        expect(await answer({ status: 0, type: 'opaqueredirect', json: () => Promise.reject(new Error('empty')) })).toBe('Failed.');
        expect(await sendOverride({ ...options, fetch: vi.fn().mockRejectedValue(new Error('offline')) })).toBe('Failed.');
    });
});

describe('askForOverride', () => {
    afterEach(() => {
        document.body.replaceChildren();
    });

    function open(send) {
        const host = document.createElement('div');

        document.body.appendChild(host);

        const answer = askForOverride(host, {
            title: 'Place this call anyway?', hint: 'Kept.', reasonLabel: 'Reason', reasonRequired: 'Say why.',
            confirmLabel: 'Call anyway', cancelLabel: 'Cancel', reasons: ['Outside the hours.', 'Agreement missing.'], send,
        });

        return {
            answer,
            host,
            field: host.querySelector('textarea'),
            submit: () => host.querySelector('form').dispatchEvent(new Event('submit', { cancelable: true })),
        };
    }

    it('shows every refusal and starts on the reason', () => {
        const { host, field } = open(vi.fn());

        expect([...host.querySelectorAll('li')].map((item) => item.textContent)).toEqual(['Outside the hours.', 'Agreement missing.']);
        expect(document.activeElement).toBe(field);
        expect(host.querySelector('label').htmlFor).toBe(field.id);
    });

    it('needs a reason', () => {
        const send = vi.fn();
        const { host, field, submit } = open(send);

        field.value = '   ';
        submit();

        expect(send).not.toHaveBeenCalled();
        expect(host.querySelector('.invalid-feedback').textContent).toBe('Say why.');
        expect(field.classList.contains('is-invalid')).toBe(true);
    });

    it('stays open with what went wrong, and ends once the refusal is set aside', async () => {
        const send = vi.fn().mockResolvedValueOnce('Try again.').mockResolvedValueOnce(null);
        const { answer, host, field, submit } = open(send);

        field.value = ' They asked. ';
        submit();
        await vi.waitFor(() => expect(host.querySelector('.invalid-feedback').textContent).toBe('Try again.'));
        submit();

        expect(await answer).toBe(true);
        expect(send).toHaveBeenLastCalledWith('They asked.');
        expect(host.querySelector('form')).toBeNull();
    });

    it('places nothing when the person cancels or presses Escape', async () => {
        const first = open(vi.fn());

        first.host.querySelector('[data-telephony-override-cancel]').click();
        expect(await first.answer).toBe(false);

        const second = open(vi.fn());

        second.field.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
        expect(await second.answer).toBe(false);
    });
});
