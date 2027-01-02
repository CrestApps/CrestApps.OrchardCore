// @ts-check
/*
 * The audio test: a call the server places to the number of the settings, which plays back what it hears. Once the call
 * is connected the phone waits a few seconds and checks that audio came back, so an agent can check their audio without a
 * second person, and then hangs up.
 *
 * It is a call like any other: the server asks the outbound rules for it and reports its state.
 *
 * Part of the soft phone: an ES module that soft-phone.js, or another of its helpers, imports, and that the unit tests
 * import directly.
 */

export var AUDIO_TEST_MEASURE_MS = 6000;

// options:
//   readInboundBytes - resolves with the bytes of audio received so far, or null when the browser cannot say
//   hangup           - ends the test's call, by its id
//   report           - shows the agent where the test is
//   strings          - the localized texts of the phone
//   setTimer, clearTimer - window.setTimeout and window.clearTimeout, for the tests
export function createAudioTest(options) {
    var strings = options.strings || {};
    var setTimer = options.setTimer || function (run, delay) { return window.setTimeout(run, delay); };
    var clearTimer = options.clearTimer || function (timer) { window.clearTimeout(timer); };
    var running = false;
    var callId = null;
    var timer = null;
    // What the server reports about calls while it has not said yet which one is the test's.
    var early = {};

    function finish(text, hangUp) {
        var ended = callId;

        if (timer) {
            clearTimer(timer);
        }

        running = false;
        callId = null;
        timer = null;
        early = {};
        options.report(text);

        if (hangUp && ended) {
            Promise.resolve(options.hangup(ended)).catch(function () { });
        }
    }

    function pass(detail) {
        finish((strings.echoTestPass || 'Audio test passed') + (detail ? ': ' + detail : ''), true);
    }

    function fail(detail, hangUp) {
        finish((strings.echoTestFail || 'Audio test failed') + (detail ? ': ' + detail : ''), hangUp);
    }

    function measure(measuredCallId) {
        Promise.resolve(options.readInboundBytes()).then(function (bytes) {
            if (callId !== measuredCallId) {
                return;
            }

            if (bytes === null) {
                // The call did connect; the browser only cannot say what it carried.
                pass(strings.echoTestConnectedNoStats || 'connected (stats unavailable)');
            } else if (bytes > 0) {
                pass('');
            } else {
                fail(strings.echoTestNoAudio || 'no audio came back', true);
            }
        }).catch(function () {
            if (callId === measuredCallId) {
                fail(strings.echoTestNoStats || 'could not read audio stats', true);
            }
        });
    }

    function follow(state) {
        if (state === 'Connected' && !timer) {
            options.report(strings.echoTestMeasuring || 'Connected. Measuring round-trip audio...');
            var measuredCallId = callId;
            timer = setTimer(function () { measure(measuredCallId); }, AUDIO_TEST_MEASURE_MS);
        } else if (state === 'Disconnected' || state === 'Failed') {
            fail(strings.echoTestEndedEarly || 'the call ended before audio was confirmed', false);
        }
    }

    return {
        isRunning: function () {
            return running;
        },

        // dialing - resolves with the server's answer to the request for the test call
        start: function (dialing) {
            running = true;
            options.report(strings.echoTestRunning || 'Running audio test...');

            return Promise.resolve(dialing).then(function (result) {
                if (!result || result.succeeded === false || !result.call) {
                    fail((result && result.error) || strings.echoTestNoPlace || 'could not place the test call', false);

                    return;
                }

                callId = result.call.callId;
                follow(early[callId] || result.call.state);
            }).catch(function (error) {
                fail(error && error.message ? error.message : String(error), false);
            });
        },

        // A call changed on the phone. Only the test's own call matters to it.
        callChanged: function (changedCallId, state) {
            if (!running) {
                return;
            }

            if (!callId) {
                early[changedCallId] = state;
            } else if (changedCallId === callId) {
                follow(state);
            }
        }
    };
}
