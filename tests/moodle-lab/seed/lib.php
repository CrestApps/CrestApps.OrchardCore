<?php
// What the scripts of the lab share.

/** The moment the made-up history starts: every date of the lab is counted from it, so two runs give the same dates. */
const LAB_START = 1735732800; // 2025-01-01 12:00 UTC

/** Returns the time a number of days (and minutes) after the start of the history. */
function lab_day(int $days, int $minutes = 0): int {
    return LAB_START + $days * DAYSECS + $minutes * MINSECS;
}

/** Runs an operation as one person, as Moodle's own pages would. */
function lab_as(int $userid, callable $operation) {
    global $USER;
    $before = $USER;
    \core\session\manager::set_user(\core_user::get_user($userid, '*', MUST_EXIST));

    try {
        return $operation();
    } finally {
        \core\session\manager::set_user($before);
    }
}

/** The version of this Moodle, such as 4.5. */
function lab_version(): string {
    global $CFG;
    return preg_match('/^(\d+\.\d+)/', $CFG->release, $found) ? $found[1] : $CFG->release;
}

/** Answers a quiz attempt and hands it in. Moodle's generator does the same, but only inside its unit tests. */
function lab_answer(int $attemptid, array $responses, bool $finish): void {
    $class = class_exists('\\mod_quiz\\quiz_attempt') ? '\\mod_quiz\\quiz_attempt' : '\\quiz_attempt';
    $attempt = $class::create($attemptid);
    $usage = question_engine::load_questions_usage_by_activity($attempt->get_uniqueid());
    $matched = array_keys($responses, 'correct', true);
    $post = (new testing_data_generator())->get_plugin_generator('core_question')->get_simulated_post_data_for_questions_in_usage($usage, array_diff($responses, ['correct']), false);

    // Moodle's generator can't write the answer of a matching question, so it is the right one or none.
    foreach ($matched as $slot) {
        $question = $usage->get_question_attempt($slot);
        $post[$question->get_control_field_name('sequencecheck')] = (string) $question->get_sequence_check_count();

        foreach ($question->get_question()->get_correct_response() as $field => $value) {
            $post[$question->get_qt_field_name($field)] = (string) $value;
        }
    }
    $attempt->process_submitted_actions(time(), false, $post);

    if (!$finish) {
        return;
    }

    if (method_exists($attempt, 'process_submit')) {
        $attempt->process_submit(time(), false);
        $attempt->process_grade_submission(time());
    } else {
        $attempt->process_finish(time(), false);
    }
}
