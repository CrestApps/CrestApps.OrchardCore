<?php
// A week of activity on a seeded site, between its first package and the next: what is new, changed and deleted has to
// come over with the next package, and nothing else.

define('CLI_SCRIPT', true);
require('/var/www/html/config.php');
require_once(__DIR__ . '/phpunit-stub.php');
require_once(__DIR__ . '/lib.php');

foreach (['clilib.php', 'enrollib.php', 'gradelib.php', 'completionlib.php', 'questionlib.php', 'testing/generator/lib.php'] as $file) {
    require_once($CFG->libdir . '/' . $file);
}

foreach (['cohort/lib.php', 'course/lib.php', 'mod/quiz/locallib.php', 'mod/assign/locallib.php', 'mod/forum/lib.php'] as $file) {
    require_once($CFG->dirroot . '/' . $file);
}

if ($DB->record_exists('user', ['username' => 'nils'])) {
    cli_error('The week of this Moodle has passed already.');
}

core_php_time_limit::raise();
\core\session\manager::set_user(get_admin());

$gen = new testing_data_generator();
$course = $DB->get_record('course', ['shortname' => 'FORK-1'], '*', MUST_EXIST);
$user = fn (string $username): stdClass => $DB->get_record('user', ['username' => $username], '*', MUST_EXIST);
$activity = function (string $type, string $name) use ($DB, $course): stdClass {
    $instance = $DB->get_record($type, ['course' => $course->id, 'name' => $name], '*', MUST_EXIST);

    return get_coursemodule_from_instance($type, $instance->id, $course->id, false, MUST_EXIST);
};

// People: one is new, one has another name, and two left a cohort or a course.
$nils = $gen->create_user(['username' => 'nils', 'firstname' => 'Nils', 'lastname' => 'Newman', 'email' => 'nils@lab.test', 'password' => 'Pass-word-nils-1', 'city' => 'Labtown', 'country' => 'US']);
$gen->enrol_user($nils->id, $course->id, 'student', 'manual', lab_day(61));
$DB->update_record('user', (object) ['id' => $user('kai')->id, 'lastname' => 'Assist-Jones', 'timemodified' => lab_day(61)]);
cohort_remove_member($DB->get_field('cohort', 'id', ['idnumber' => 'WH'], MUST_EXIST), $user('gus')->id);
$manual = $DB->get_record('enrol', ['courseid' => $course->id, 'enrol' => 'manual'], '*', MUST_EXIST);
enrol_get_plugin('manual')->unenrol_user($manual, $user('farah')->id);

// The course: one page has another text, one is new, one link is gone, and a question of the quiz was corrected.
$page = $activity('page', 'Before you drive');
$DB->update_record('page', (object) ['id' => $page->instance, 'content' => '<p>Look around the truck, check the tires, then get in.</p>', 'timemodified' => lab_day(62), 'revision' => 2]);
$gen->create_module('page', ['course' => $course->id, 'name' => 'New this week', 'section' => 2, 'intro' => '', 'content' => '<p>The gate to the yard is closed after six.</p>']);
course_delete_module($activity('url', "Maker's manual")->id);

$question = $DB->get_record('question', ['name' => 'A number'], '*', MUST_EXIST);
$category = $DB->get_field_sql('SELECT e.questioncategoryid FROM {question_bank_entries} e JOIN {question_versions} v ON v.questionbankentryid = e.id WHERE v.questionid = ?', [$question->id]);
$gen->get_plugin_generator('core_question')->update_question($question, null, ['category' => $category, 'questiontext' => ['text' => 'What is pi to two digits?', 'format' => FORMAT_HTML]]);

// Records: the new person took the quiz, somebody handed work in and was graded, and somebody asked a question.
$quiz = $DB->get_record('quiz', ['id' => $activity('quiz', 'Forklift quiz')->instance], '*', MUST_EXIST);

lab_as($nils->id, function () use ($gen, $quiz, $nils) {
    $attempt = $gen->get_plugin_generator('mod_quiz')->create_attempt($quiz->id, $nils->id);
    lab_answer($attempt->id, [1 => 'True', 2 => 'One', 3 => 'frog', 4 => '3.14', 6 => 'Look twice.'], true);
});

$module = $activity('assign', 'Inspection report');
$assign = new assign(context_module::instance($module->id), $module, $course);

lab_as($user('hana')->id, function () use ($DB, $assign, $user) {
    $submission = $assign->get_user_submission($user('hana')->id, true);
    $submission->status = ASSIGN_SUBMISSION_STATUS_SUBMITTED;
    $DB->update_record('assign_submission', $submission);
    $DB->insert_record('assignsubmission_onlinetext', (object) ['assignment' => $submission->assignment, 'submission' => $submission->id, 'onlinetext' => '<p>The report of hana.</p>', 'onlineformat' => FORMAT_HTML]);
});

lab_as($user('jo')->id, function () use ($assign, $user) {
    $grade = $assign->get_user_grade($user('hana')->id, true);
    $grade->grade = 74;
    $grade->grader = $user('jo')->id;
    $assign->update_grade($grade);
});

$forum = $activity('forum', 'Questions and answers');
$gen->get_plugin_generator('mod_forum')->create_discussion(['course' => $course->id, 'forum' => $forum->instance, 'userid' => $nils->id, 'name' => 'Where are the keys?', 'message' => 'I can not find them.']);

rebuild_course_cache(0, true);
echo "A week passed.\n";
