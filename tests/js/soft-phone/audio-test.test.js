import { beforeEach, describe, expect, it, vi } from 'vitest';

import {
    AUDIO_TEST_MEASURE_MS,
    createAudioTest,
} from '../../../src/Modules/CrestApps.OrchardCore.Telephony/Assets/js/soft-phone/audio-test.js';

describe('createAudioTest', () => {
    let reports;
    let hangup;
    let bytes;
    let timers;
    let test;

    beforeEach(() => {
        reports = [];
        hangup = vi.fn(() => Promise.resolve());
        bytes = 4096;
        timers = [];
        test = createAudioTest({
            readInboundBytes: () => Promise.resolve(bytes),
            hangup,
            report: text => reports.push(text),
            setTimer: (run, delay) => timers.push({ run, delay }),
            clearTimer: () => { timers = []; },
        });
    });

    const placed = (state = 'Connecting') => Promise.resolve({ succeeded: true, call: { callId: 'call-1', state } });

    async function measure() {
        expect(timers[0].delay).toBe(AUDIO_TEST_MEASURE_MS);
        timers[0].run();
        await Promise.resolve();
        await Promise.resolve();
    }

    it('passes once audio came back, and hangs up', async () => {
        await test.start(placed());
        test.callChanged('call-1', 'Connected');
        await measure();

        expect(reports.at(-1)).toBe('Audio test passed');
        expect(hangup).toHaveBeenCalledWith('call-1');
        expect(test.isRunning()).toBe(false);
    });

    it('fails when the call is up but nothing came back, and still hangs up', async () => {
        bytes = 0;
        await test.start(placed());
        test.callChanged('call-1', 'Connected');
        await measure();

        expect(reports.at(-1)).toBe('Audio test failed: no audio came back');
        expect(hangup).toHaveBeenCalledTimes(1);
    });

    it('says why the server placed no call', async () => {
        await test.start(Promise.resolve({ succeeded: false, error: 'This number can\'t be contacted from here.' }));

        expect(reports.at(-1)).toBe('Audio test failed: This number can\'t be contacted from here.');
        expect(hangup).not.toHaveBeenCalled();
        expect(test.isRunning()).toBe(false);
    });

    it('fails when the call ends before audio was measured', async () => {
        await test.start(placed());
        test.callChanged('call-1', 'Connected');
        test.callChanged('call-1', 'Disconnected');

        expect(reports.at(-1)).toBe('Audio test failed: the call ended before audio was confirmed');
        expect(timers).toHaveLength(0);
        expect(hangup).not.toHaveBeenCalled();
    });

    // The server can report the call before it has answered the request that placed it.
    it('follows a call that connected before the server said which one it is', async () => {
        const starting = test.start(placed());
        test.callChanged('call-1', 'Connected');
        await starting;
        await measure();

        expect(reports.at(-1)).toBe('Audio test passed');
    });

    it('measures once, however often the call is reported connected', async () => {
        await test.start(placed('Connected'));
        test.callChanged('call-1', 'Connected');

        expect(timers).toHaveLength(1);
    });

    it('takes no notice of other calls', async () => {
        await test.start(placed());
        test.callChanged('call-2', 'Disconnected');

        expect(test.isRunning()).toBe(true);
    });

    it('passes a call it cannot measure, and says so', async () => {
        bytes = null;
        await test.start(placed('Connected'));
        await measure();

        expect(reports.at(-1)).toBe('Audio test passed: connected (stats unavailable)');
    });
});
