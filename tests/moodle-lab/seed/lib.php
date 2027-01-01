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
