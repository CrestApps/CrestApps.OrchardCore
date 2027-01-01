<?php
// Fills an empty Moodle with made-up people, courses and records through Moodle's own API and its own test generator.
// The same script runs on every version, so the sites hold the same records as far as the versions allow it.
// Names, addresses and answers are invented. Nothing here comes from a site that people use.

define('CLI_SCRIPT', true);
require('/var/www/html/config.php');
require_once(__DIR__ . '/phpunit-stub.php');
require_once(__DIR__ . '/lib.php');

foreach (['clilib.php', 'adminlib.php', 'enrollib.php', 'grouplib.php', 'gradelib.php', 'completionlib.php', 'questionlib.php', 'badgeslib.php', 'testing/generator/lib.php'] as $file) {
    require_once($CFG->libdir . '/' . $file);
}

foreach (['cohort/lib.php', 'course/lib.php', 'group/lib.php', 'user/profile/lib.php', 'grade/querylib.php', 'mod/quiz/locallib.php', 'mod/assign/locallib.php', 'mod/scorm/locallib.php', 'mod/choice/lib.php', 'mod/feedback/lib.php', 'mod/forum/lib.php'] as $file) {
    require_once($CFG->dirroot . '/' . $file);
}

if ($DB->record_exists('user', ['username' => 'ada'])) {
    cli_error('This Moodle is seeded already.');
}

mt_srand(1736);
core_php_time_limit::raise();

foreach (['enablecompletion' => 1, 'enablebadges' => 1, 'allowaccountssameemail' => 1, 'enrol_plugins_enabled' => 'manual,self,cohort', 'timezone' => 'America/New_York', 'forcetimezone' => '99', 'enableoutcomes' => 1, 'defaultpreference_autosubscribe' => 0] as $name => $value) {
    set_config($name, $value);
}

$gen = new testing_data_generator();
\core\session\manager::set_user(get_admin());

try {
    (new lab_seeder($gen))->run();
} catch (Throwable $error) {
    cli_error($error->getMessage() . "\n" . ($error->debuginfo ?? '') . "\n" . $error->getTraceAsString());
}

echo "Seeded Moodle {$CFG->release}.\n";

/** Makes the people, the courses and the records. */
final class lab_seeder {
    private testing_data_generator $gen;
    private array $users = [];
    private array $courses = [];
    private array $cohorts = [];
    private array $cms = [];

    public function __construct(testing_data_generator $gen) {
        $this->gen = $gen;
    }

    public function run(): void {
        $this->people();
        $this->cohorts_and_categories();
        $this->forklift_course();
        $this->fire_course();
        $this->plain_courses();
        $this->every_activity();
        $this->roles();
        $this->competencies();
        $this->badges();
        $this->certificates();
        $this->finish();
    }

    private function people(): void {
        global $DB, $CFG;

        $category = $this->gen->create_custom_profile_field_category(['name' => 'Work']);
        $this->gen->create_custom_profile_field(['datatype' => 'text', 'shortname' => 'staffid', 'name' => 'Staff id', 'categoryid' => $category->id, 'param1' => 30, 'param2' => 100]);
        $this->gen->create_custom_profile_field(['datatype' => 'menu', 'shortname' => 'department', 'name' => 'Department', 'categoryid' => $category->id, 'param1' => "Warehouse\nOffice\nTransport"]);
        $this->gen->create_custom_profile_field(['datatype' => 'datetime', 'shortname' => 'hired', 'name' => 'Hired on', 'categoryid' => $category->id, 'param1' => 2000, 'param2' => 2030]);

        // username => [first name, last name, department, staff id, other columns]
        $people = [
            'ada' => ['Ada', 'Lindqvist', 'Warehouse', 'W-001', ['timezone' => 'Europe/Stockholm', 'lang' => 'en']],
            'bruno' => ['Bruno', 'Costa', 'Warehouse', 'W-002', []],
            'chen' => ['晨', '陳', 'Office', 'O-001', ['timezone' => 'Asia/Taipei']],
            'dora' => ['Dóra', "O'Hara-Nagy", 'Transport', 'T-001', []],
            'emil' => ['Emil', 'Stone', 'Transport', 'T-002', ['suspended' => 1]],
            'farah' => ['Farah', 'Aziz', 'Office', '', ['auth' => 'ldap']],
            'gus' => ['Gus', 'Miller', 'Warehouse', 'W-003', ['email' => 'shared@lab.test']],
            'hana' => ['Hana', 'Miller', 'Warehouse', 'W-004', ['email' => 'Shared@lab.test']],
            'ivan' => ['Ivan', 'Gone', 'Office', 'O-002', []],
            'jo' => ['Jo', 'Teach', '', '', []],
            'kai' => ['Kai', 'Assist', '', '', []],
            'lena' => ['Lena', 'Manage', '', '', []],
        ];

        foreach ($people as $username => [$first, $last, $department, $staffid, $other]) {
            $record = $other + [
                'username' => $username,
                'firstname' => $first,
                'lastname' => $last,
                'email' => "$username@lab.test",
                'password' => "Pass-word-$username-1",
                'city' => 'Labtown',
                'country' => 'US',
                'timecreated' => lab_day(0),
                'timemodified' => lab_day(0),
                'profile_field_staffid' => $staffid,
                'profile_field_department' => $department,
                'profile_field_hired' => $staffid === '' ? 0 : lab_day(-400),
            ];
            $this->users[$username] = $this->gen->create_user($record);
        }

        $DB->set_field('user', 'lastaccess', lab_day(60), ['username' => 'ada']);
    }

    private function cohorts_and_categories(): void {
        $this->cohorts['warehouse'] = $this->gen->create_cohort(['name' => 'Warehouse team', 'idnumber' => 'WH', 'description' => 'People of the warehouse']);
        $this->cohorts['new'] = $this->gen->create_cohort(['name' => 'New starters', 'idnumber' => '']);

        foreach (['ada', 'bruno', 'gus', 'hana'] as $username) {
            cohort_add_member($this->cohorts['warehouse']->id, $this->users[$username]->id);
        }

        cohort_add_member($this->cohorts['new']->id, $this->users['chen']->id);

        // Two categories with one name, under different parents.
        $this->courses['safety'] = $this->gen->create_category(['name' => 'Safety', 'idnumber' => 'SAFE']);
        $this->courses['safety-vehicles'] = $this->gen->create_category(['name' => 'Vehicles', 'parent' => $this->courses['safety']->id]);
        $this->courses['office'] = $this->gen->create_category(['name' => 'Office']);
        $this->courses['office-vehicles'] = $this->gen->create_category(['name' => 'Vehicles', 'parent' => $this->courses['office']->id]);
    }

    private function course(string $key, array $record): stdClass {
        $this->courses[$key] = $this->gen->create_course($record + ['enablecompletion' => 1, 'startdate' => lab_day(1), 'format' => 'topics', 'timecreated' => lab_day(0)], ['createsections' => true]);

        return $this->courses[$key];
    }

    private function activity(string $key, string $type, stdClass $course, array $record): stdClass {
        $module = $this->gen->create_module($type, $record + ['course' => $course->id, 'intro' => "<p>$record[name]</p>", 'introformat' => FORMAT_HTML]);
        $this->cms[$key] = get_coursemodule_from_id($type, $module->cmid, 0, false, MUST_EXIST);

        return $module;
    }

    private function forklift_course(): void {
        global $DB;

        $course = $this->course('forklift', [
            'fullname' => 'Forklift basics', 'shortname' => 'FORK-1', 'idnumber' => 'FL1', 'category' => $this->courses['safety-vehicles']->id,
            'summary' => '<p>How to drive a <strong>forklift</strong> safely.</p>', 'numsections' => 3,
        ]);

        $manual = COMPLETION_TRACKING_MANUAL;
        $automatic = COMPLETION_TRACKING_AUTOMATIC;

        $page = $this->activity('page', 'page', $course, ['name' => 'Before you drive', 'section' => 1, 'content' => '<p>Look around the truck &ndash; then get in.</p>', 'completion' => $automatic, 'completionview' => 1]);
        $quiz = $this->activity('quiz', 'quiz', $course, ['name' => 'Forklift quiz', 'section' => 1, 'sumgrades' => 0, 'grade' => 10, 'attempts' => 3, 'grademethod' => QUIZ_GRADEHIGHEST, 'preferredbehaviour' => 'deferredfeedback', 'completion' => $automatic, 'completionusegrade' => 1, 'completiongradeitemnumber' => 0]);
        $assign = $this->activity('assign', 'assign', $course, ['name' => 'Inspection report', 'section' => 2, 'grade' => 100, 'assignsubmission_onlinetext_enabled' => 1, 'assignsubmission_file_enabled' => 1, 'assignsubmission_file_maxfiles' => 2, 'assignsubmission_file_maxsizebytes' => 1048576, 'assignfeedback_comments_enabled' => 1, 'assignfeedback_file_enabled' => 1, 'attemptreopenmethod' => 'manual', 'maxattempts' => 3, 'submissiondrafts' => 0, 'duedate' => lab_day(20), 'completion' => $automatic, 'completionsubmit' => 1]);
        $scorm = $this->activity('scorm', 'scorm', $course, ['name' => 'Load limits package', 'section' => 2, 'packagefile' => $this->package_file(), 'maxattempt' => 0, 'whatgrade' => HIGHESTATTEMPT, 'grademethod' => GRADEHIGHEST, 'maxgrade' => 100, 'completion' => $automatic, 'completionstatusrequired' => 2]);
        $feedback = $this->activity('feedback', 'feedback', $course, ['name' => 'Course feedback', 'section' => 3, 'anonymous' => FEEDBACK_ANONYMOUS_NO, 'completion' => $manual]);
        $anonymous = $this->activity('anonymous', 'feedback', $course, ['name' => 'Anonymous feedback', 'section' => 3, 'anonymous' => FEEDBACK_ANONYMOUS_YES]);
        $choice = $this->activity('choice', 'choice', $course, ['name' => 'Pick a training day', 'section' => 3, 'option' => ['Monday', 'Tuesday', 'Friday'], 'allowupdate' => 1]);
        $this->activity('forum', 'forum', $course, ['name' => 'Questions and answers', 'section' => 3]);
        $this->activity('glossary', 'glossary', $course, ['name' => 'Forklift words', 'section' => 3]);
        $this->activity('url', 'url', $course, ['name' => 'Maker\'s manual', 'section' => 3, 'externalurl' => 'https://example.com/manual']);
        $this->activity('label', 'label', $course, ['name' => 'A label', 'section' => 3]);
        $this->activity('hidden', 'page', $course, ['name' => 'Hidden page', 'section' => 3, 'content' => '<p>Not ready.</p>', 'visible' => 0]);

        $this->criteria($course, ['quiz', 'assign', 'scorm']);

        $questions = $this->questions($course, $quiz);
        $this->enrol_forklift($course);

        // Attempts: two people once, one three times (one of them left open), one with a question changed after the attempts.
        $this->attempt($quiz, 'ada', 10, ['True', 'One', 'frog', '3.14', 'correct', 'Look behind you first.'], true, $questions);
        $this->attempt($quiz, 'bruno', 11, ['False', 'Two', 'toad', '3', '', ''], true, $questions);
        $this->attempt($quiz, 'bruno', 12, ['True', 'One', 'toad', '3.14', '', 'Slowly.'], true, $questions);
        $this->attempt($quiz, 'bruno', 13, ['True', '', '', '', '', ''], false, $questions);
        $this->attempt($quiz, 'dora', 14, ['True', 'Three', 'dog', '3.142', '', 'With care.'], true, $questions);

        $edited = $questions['truefalse'];
        $category = $DB->get_field_sql('SELECT e.questioncategoryid FROM {question_bank_entries} e JOIN {question_versions} v ON v.questionbankentryid = e.id WHERE v.questionid = ?', [$edited->id]);
        $this->gen->get_plugin_generator('core_question')->update_question($DB->get_record('question', ['id' => $edited->id]), null, ['category' => $category, 'name' => 'True or false (edited)', 'questiontext' => ['text' => 'A forklift may carry one person on the forks: true or false?', 'format' => FORMAT_HTML]]);

        $this->grade_essays($quiz);
        $this->submissions($course, $assign);
        $this->packages($scorm);
        $this->surveys($course, $feedback, $anonymous, $choice);
        $this->posts($course);

        $this->viewed($course, 'page', ['ada' => 2, 'bruno' => 3, 'dora' => 4]);
        $completion = new completion_info($course);

        foreach (['assign', 'scorm'] as $key) {
            foreach (['ada', 'bruno'] as $username) {
                $completion->update_state($this->cms[$key], COMPLETION_UNKNOWN, $this->users[$username]->id);
            }
        }
    }

    private function enrol_forklift(stdClass $course): void {
        global $DB;

        foreach (['ada', 'bruno', 'dora', 'hana', 'ivan'] as $username) {
            $this->gen->enrol_user($this->users[$username]->id, $course->id, 'student', 'manual', lab_day(1), $username === 'dora' ? lab_day(400) : 0);
        }

        // Suspended in the course only, and a period that has ended.
        $this->gen->enrol_user($this->users['chen']->id, $course->id, 'student', 'manual', lab_day(1), 0, ENROL_USER_SUSPENDED);
        $this->gen->enrol_user($this->users['farah']->id, $course->id, 'student', 'manual', lab_day(1), lab_day(30));
        $this->gen->enrol_user($this->users['emil']->id, $course->id, 'student', 'manual', lab_day(1));
        $this->gen->enrol_user($this->users['jo']->id, $course->id, 'editingteacher', 'manual', lab_day(0));
        $this->gen->enrol_user($this->users['kai']->id, $course->id, 'teacher', 'manual', lab_day(0));

        // Ada and Hana have two ways in: by hand, and by the cohort.
        $plugin = enrol_get_plugin('cohort');
        $plugin->add_instance($course, ['customint1' => $this->cohorts['warehouse']->id, 'roleid' => $DB->get_field('role', 'id', ['shortname' => 'student']), 'customint2' => 0]);
        require_once($GLOBALS['CFG']->dirroot . '/enrol/cohort/locallib.php');
        enrol_cohort_sync(new null_progress_trace(), $course->id);

        $group = $this->gen->create_group(['courseid' => $course->id, 'name' => 'Morning shift', 'idnumber' => 'AM']);
        $grouping = $this->gen->create_grouping(['courseid' => $course->id, 'name' => 'Shifts']);
        $this->gen->create_grouping_group(['groupingid' => $grouping->id, 'groupid' => $group->id]);
        $this->gen->create_group_member(['groupid' => $group->id, 'userid' => $this->users['ada']->id]);
        $this->gen->create_group_member(['groupid' => $group->id, 'userid' => $this->users['bruno']->id]);
    }

    private function criteria(stdClass $course, array $keys, ?float $grade = null): void {
        global $CFG;

        foreach (['criteria_activity', 'criteria_grade'] as $file) {
            require_once($CFG->dirroot . "/completion/criteria/completion_$file.php");
        }

        $data = (object) ['id' => $course->id, 'criteria_activity' => []];

        foreach ($keys as $key) {
            $data->criteria_activity[$this->cms[$key]->id] = 1;
        }

        if ($keys) {
            (new completion_criteria_activity())->update_config($data);
        }

        if ($grade !== null) {
            $data->criteria_grade = 1;
            $data->criteria_grade_value = $grade;
            (new completion_criteria_grade())->update_config($data);
        }

        $aggregation = new completion_aggregation(['course' => $course->id, 'criteriatype' => null]);
        $aggregation->setMethod(COMPLETION_AGGREGATION_ALL);
        $aggregation->save();
    }

    private function questions(stdClass $course, stdClass $quiz): array {
        global $DB;

        $generator = $this->gen->get_plugin_generator('core_question');
        $category = $generator->create_question_category(['contextid' => $this->bank($course)->id, 'name' => 'Forklift questions']);
        $questions = [
            'truefalse' => $generator->create_question('truefalse', 'true', ['category' => $category->id, 'name' => 'True or false', 'defaultmark' => 1]),
            'multichoice' => $generator->create_question('multichoice', 'one_of_four', ['category' => $category->id, 'name' => 'One of four', 'shuffleanswers' => 1]),
            'shortanswer' => $generator->create_question('shortanswer', 'frogtoad', ['category' => $category->id, 'name' => 'Short answer']),
            'numerical' => $generator->create_question('numerical', 'pi', ['category' => $category->id, 'name' => 'A number']),
            'match' => $generator->create_question('match', 'foursubq', ['category' => $category->id, 'name' => 'Match them']),
            'essay' => $generator->create_question('essay', 'plain', ['category' => $category->id, 'name' => 'In your own words', 'defaultmark' => 2]),
        ];

        foreach ($questions as $type => $question) {
            quiz_add_quiz_question($question->id, $quiz, $type === 'essay' ? 2 : 1, $type === 'essay' ? 2 : 1);
        }

        class_exists('\mod_quiz\quiz_settings')
            ? \mod_quiz\quiz_settings::create($quiz->id)->get_grade_calculator()->recompute_quiz_sumgrades()
            : quiz_update_sumgrades($quiz);

        return $questions;
    }

    private function attempt(stdClass $quiz, string $username, int $day, array $answers, bool $finish, array $questions): void {
        global $DB;

        $generator = $this->gen->get_plugin_generator('mod_quiz');
        $userid = $this->users[$username]->id;

        lab_as($userid, function () use ($generator, $quiz, $userid, $answers, $finish) {
            $attempt = $generator->create_attempt($quiz->id, $userid);
            $responses = [];

            foreach ($answers as $index => $answer) {
                if ($answer !== '') {
                    $responses[$index + 1] = $answer;
                }
            }

            $this->answer($attempt->id, $responses, $finish);
        });

        $attempt = $DB->get_record_sql('SELECT * FROM {quiz_attempts} WHERE quiz = ? AND userid = ? ORDER BY attempt DESC', [$quiz->id, $userid], IGNORE_MULTIPLE);
        $start = lab_day($day, 5 * $attempt->attempt);
        $DB->update_record('quiz_attempts', (object) ['id' => $attempt->id, 'timestart' => $start, 'timefinish' => $finish ? $start + 900 : 0, 'timemodified' => $start + 900]);
        $DB->execute('UPDATE {question_attempt_steps} SET timecreated = ? WHERE questionattemptid IN (SELECT id FROM {question_attempts} WHERE questionusageid = ?)', [$start + 60, $attempt->uniqueid]);
        $DB->execute('UPDATE {question_attempts} SET timemodified = ? WHERE questionusageid = ?', [$start + 60, $attempt->uniqueid]);
    }

    /** Answers a quiz attempt and hands it in. Moodle's generator does the same, but only inside its unit tests. */
    private function answer(int $attemptid, array $responses, bool $finish): void {
        $class = class_exists('\\mod_quiz\\quiz_attempt') ? '\\mod_quiz\\quiz_attempt' : '\\quiz_attempt';
        $attempt = $class::create($attemptid);
        $usage = question_engine::load_questions_usage_by_activity($attempt->get_uniqueid());
        $matched = array_keys($responses, 'correct', true);
        $post = $this->gen->get_plugin_generator('core_question')->get_simulated_post_data_for_questions_in_usage($usage, array_diff($responses, ['correct']), false);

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

    private function grade_essays(stdClass $quiz): void {
        global $DB;

        $marks = ['ada' => [1 => 2], 'bruno' => [2 => 1.5], 'dora' => [1 => 0.5]];

        foreach ($DB->get_records('quiz_attempts', ['quiz' => $quiz->id, 'state' => 'finished'], 'id') as $attempt) {
            $username = $DB->get_field('user', 'username', ['id' => $attempt->userid]);
            $mark = $marks[$username][$attempt->attempt] ?? null;

            if ($mark === null) {
                continue;
            }

            lab_as($this->users['jo']->id, function () use ($attempt, $mark) {
                global $DB;
                $quba = question_engine::load_questions_usage_by_activity($attempt->uniqueid);
                $quba->manual_grade(6, 'Well put.', $mark, FORMAT_HTML);
                question_engine::save_questions_usage_by_activity($quba);
                $DB->set_field('quiz_attempts', 'sumgrades', $quba->get_total_mark(), ['id' => $attempt->id]);
            });
        }

        class_exists('\mod_quiz\quiz_settings')
            ? \mod_quiz\quiz_settings::create($quiz->id)->get_grade_calculator()->recompute_all_final_grades()
            : quiz_update_all_final_grades($quiz);
        quiz_update_grades($quiz);
    }

    private function submissions(stdClass $course, stdClass $module): void {
        global $DB;

        $context = context_module::instance($this->cms['assign']->id);
        $assign = new assign($context, $this->cms['assign'], $course);

        foreach (['ada' => 15, 'bruno' => 25] as $username => $day) {
            $userid = $this->users[$username]->id;

            lab_as($userid, function () use ($assign, $username, $userid, $day) {
                global $DB;
                $submission = $assign->get_user_submission($userid, true);
                $submission->status = ASSIGN_SUBMISSION_STATUS_SUBMITTED;
                $submission->timecreated = lab_day($day);
                $submission->timemodified = lab_day($day);
                $DB->update_record('assign_submission', $submission);
                $DB->insert_record('assignsubmission_onlinetext', (object) ['assignment' => $submission->assignment, 'submission' => $submission->id, 'onlinetext' => "<p>The report of $username.</p>", 'onlineformat' => FORMAT_HTML]);
                $this->file($assign->get_context()->id, 'assignsubmission_file', 'submission_files', $submission->id, "$username report.txt", "Tires, brakes and lights checked by $username.\n", $userid);
                $DB->insert_record('assignsubmission_file', (object) ['assignment' => $submission->assignment, 'submission' => $submission->id, 'numfiles' => 1]);
            });
        }

        // A draft that was never handed in.
        lab_as($this->users['dora']->id, function () use ($assign) {
            global $DB;
            $submission = $assign->get_user_submission($this->users['dora']->id, true);
            $DB->update_record('assign_submission', (object) ['id' => $submission->id, 'status' => ASSIGN_SUBMISSION_STATUS_DRAFT, 'timecreated' => lab_day(18), 'timemodified' => lab_day(18)]);
        });

        lab_as($this->users['jo']->id, function () use ($assign) {
            global $DB;
            $grade = $assign->get_user_grade($this->users['ada']->id, true);
            $grade->grade = 87.5;
            $grade->grader = $this->users['jo']->id;
            $assign->update_grade($grade);
            $DB->insert_record('assignfeedback_comments', (object) ['assignment' => $grade->assignment, 'grade' => $grade->id, 'commenttext' => '<p>Good. Mind the <em>tires</em>.</p>', 'commentformat' => FORMAT_HTML]);
            $this->file($assign->get_context()->id, 'assignfeedback_file', 'feedback_files', $grade->id, 'marked.txt', "Marked copy.\n", $this->users['jo']->id);
            $DB->insert_record('assignfeedback_file', (object) ['assignment' => $grade->assignment, 'grade' => $grade->id, 'numfiles' => 1]);
            $DB->update_record('assign_grades', (object) ['id' => $grade->id, 'timecreated' => lab_day(16), 'timemodified' => lab_day(16)]);
        });
    }

    private function file(int $contextid, string $component, string $area, int $itemid, string $name, string $content, int $userid): void {
        get_file_storage()->create_file_from_string(['contextid' => $contextid, 'component' => $component, 'filearea' => $area, 'itemid' => $itemid, 'filepath' => '/', 'filename' => $name, 'userid' => $userid, 'timecreated' => lab_day(15), 'timemodified' => lab_day(15)], $content);
    }

    private function packages(stdClass $module): void {
        global $DB;

        $scorm = $DB->get_record('scorm', ['id' => $module->id]);
        $sco = $DB->get_record_select('scorm_scoes', "scorm = ? AND scormtype = 'sco'", [$scorm->id], '*', IGNORE_MULTIPLE);
        $tracks = [
            ['ada', 1, 17, ['cmi.core.lesson_status' => 'failed', 'cmi.core.score.raw' => '40', 'cmi.core.total_time' => '00:10:00']],
            ['ada', 2, 18, ['cmi.core.lesson_status' => 'passed', 'cmi.core.score.raw' => '90', 'cmi.core.total_time' => '00:12:30']],
            ['bruno', 1, 19, ['cmi.core.lesson_status' => 'incomplete', 'cmi.suspend_data' => 'page=3;seen=1,2', 'cmi.core.lesson_location' => '3', 'cmi.core.total_time' => '00:04:00']],
        ];

        foreach ($tracks as [$username, $attempt, $day, $elements]) {
            $userid = $this->users[$username]->id;

            lab_as($userid, function () use ($userid, $scorm, $sco, $attempt, $elements, $day) {
                global $DB;
                $elements = ['x.start.time' => (string) lab_day($day)] + $elements;

                foreach ($elements as $element => $value) {
                    $id = scorm_insert_track($userid, $scorm->id, $sco->id, $attempt, $element, $value);
                    $DB->set_field($DB->get_manager()->table_exists('scorm_scoes_value') ? 'scorm_scoes_value' : 'scorm_scoes_track', 'timemodified', lab_day($day, 15), ['id' => $id]);
                }
            });
        }

        scorm_update_grades($scorm);
    }

    private function surveys(stdClass $course, stdClass $feedback, stdClass $anonymous, stdClass $choice): void {
        global $DB;

        $generator = $this->gen->get_plugin_generator('mod_feedback');

        foreach ([$feedback, $anonymous] as $form) {
            $multi = $generator->create_item_multichoice($form, ['name' => 'How was the course?', 'label' => 'how', 'values' => "Good\nFair\nPoor"]);
            $number = $generator->create_item_numeric($form, ['name' => 'How many hours did it take?', 'label' => 'hours', 'rangefrom' => 0, 'rangeto' => 100]);
            $text = $generator->create_item_textarea($form, ['name' => 'What should change?', 'label' => 'change']);

            foreach (['ada' => ['1', '4', 'Nothing.'], 'bruno' => ['3', '9', "More time.\nMore trucks."]] as $username => $answers) {
                $completed = $DB->insert_record('feedback_completed', (object) ['feedback' => $form->id, 'userid' => $form->anonymous == FEEDBACK_ANONYMOUS_YES ? 0 : $this->users[$username]->id, 'timemodified' => lab_day(21), 'random_response' => 0, 'anonymous_response' => $form->anonymous, 'courseid' => 0]);

                foreach ([$multi, $number, $text] as $index => $item) {
                    $DB->insert_record('feedback_value', (object) ['course_id' => 0, 'item' => $item->id, 'completed' => $completed, 'tmp_completed' => 0, 'value' => $answers[$index]]);
                }
            }
        }

        $options = $DB->get_records('choice_options', ['choiceid' => $choice->id], 'id');
        $options = array_values($options);

        foreach (['ada' => 0, 'bruno' => 2, 'dora' => 2] as $username => $index) {
            choice_user_submit_response($options[$index]->id, choice_get_choice($choice->id), $this->users[$username]->id, $course, $this->cms['choice']);
        }

        $DB->set_field('choice_answers', 'timemodified', lab_day(22), ['choiceid' => $choice->id]);
    }

    private function posts(stdClass $course): void {
        $forums = $this->gen->get_plugin_generator('mod_forum');
        $forum = $this->cms['forum']->instance;
        $discussion = $forums->create_discussion(['course' => $course->id, 'forum' => $forum, 'userid' => $this->users['ada']->id, 'name' => 'Which license do I need?', 'message' => '<p>For the big truck.</p>', 'timemodified' => lab_day(5)]);
        $forums->create_post(['discussion' => $discussion->id, 'parent' => $discussion->firstpost, 'userid' => $this->users['jo']->id, 'subject' => 'Re: Which license do I need?', 'message' => '<p>Class B.</p>', 'created' => lab_day(6), 'modified' => lab_day(6)]);

        $glossaries = $this->gen->get_plugin_generator('mod_glossary');
        $glossaries->create_entry(['glossaryid' => $this->cms['glossary']->instance, 'userid' => $this->users['jo']->id, 'concept' => 'Mast', 'definition' => '<p>The upright part that lifts.</p>', 'approved' => 1]);
    }

    private function viewed(stdClass $course, string $key, array $days): void {
        global $DB;

        foreach ($days as $username => $day) {
            $completion = new completion_info($course);
            $completion->set_module_viewed($this->cms[$key], $this->users[$username]->id);
        }
    }

    private function fire_course(): void {
        global $DB;

        $course = $this->course('fire', ['fullname' => 'Fire safety', 'shortname' => 'FIRE', 'category' => $this->courses['safety']->id, 'numsections' => 1, 'summary' => 'What to do in a fire.']);

        foreach (['ada', 'bruno', 'chen', 'dora', 'hana'] as $username) {
            $this->gen->enrol_user($this->users[$username]->id, $course->id, 'student', 'self', lab_day(2));
        }

        $this->gen->enrol_user($this->users['kai']->id, $course->id, 'editingteacher', 'manual', lab_day(0));

        $scale = $this->gen->create_scale(['courseid' => $course->id, 'name' => 'Ready or not', 'scale' => 'Not ready,Nearly,Ready']);
        $scaled = $this->activity('drill', 'assign', $course, ['name' => 'Fire drill', 'section' => 1, 'grade' => -$scale->id, 'assignsubmission_onlinetext_enabled' => 0, 'completion' => COMPLETION_TRACKING_NONE]);
        $this->activity('firepage', 'page', $course, ['name' => 'The alarm', 'section' => 1, 'content' => '<p>Leave. Do not use the lift.</p>', 'completion' => COMPLETION_TRACKING_MANUAL]);

        // A course total by weighted mean, with a category that drops its lowest grade.
        $top = grade_category::fetch_course_category($course->id);
        $top->aggregation = GRADE_AGGREGATE_WEIGHTED_MEAN;
        $top->update();
        $total = grade_item::fetch_course_item($course->id);
        $total->grademax = 100;
        $total->update();
        $tests = $this->gen->create_grade_category(['courseid' => $course->id, 'fullname' => 'Tests', 'aggregation' => GRADE_AGGREGATE_MEAN, 'droplow' => 1]);
        $testscategory = grade_category::fetch(['id' => $tests->id]);
        $testscategory->aggregation = GRADE_AGGREGATE_MEAN;
        $testscategory->droplow = 1;
        $testscategory->update();

        $items = [];

        foreach (['Test 1' => 1, 'Test 2' => 1, 'Test 3' => 1] as $name => $weight) {
            $items[$name] = $this->gen->create_grade_item(['courseid' => $course->id, 'itemname' => $name, 'itemtype' => 'manual', 'categoryid' => $tests->id, 'grademax' => 50, 'grademin' => 0]);
        }

        $items['Practical'] = $this->gen->create_grade_item(['courseid' => $course->id, 'itemname' => 'Practical', 'itemtype' => 'manual', 'grademax' => 100, 'grademin' => 0, 'aggregationcoef' => 3]);
        $DB->set_field('grade_items', 'aggregationcoef', 3, ['id' => $items['Practical']->id]);

        $grades = [
            'ada' => ['Test 1' => 50, 'Test 2' => 45, 'Test 3' => 10, 'Practical' => 92.5],
            'bruno' => ['Test 1' => 20, 'Test 2' => 25, 'Practical' => 41],
            'chen' => ['Test 1' => 33.33, 'Test 2' => 40, 'Test 3' => 40, 'Practical' => 70],
        ];

        foreach ($grades as $username => $values) {
            foreach ($values as $name => $value) {
                $item = grade_item::fetch(['id' => $items[$name]->id]);
                $item->update_final_grade($this->users[$username]->id, $value, 'manual');
            }
        }

        // One grade a teacher changed by hand, one left out of the total.
        $item = grade_item::fetch(['id' => $items['Test 1']->id]);
        $excluded = grade_grade::fetch(['itemid' => $item->id, 'userid' => $this->users['chen']->id]);
        $excluded->set_excluded(true);
        $drill = grade_item::fetch(['itemtype' => 'mod', 'itemmodule' => 'assign', 'iteminstance' => $scaled->id, 'courseid' => $course->id]);
        $drill->update_final_grade($this->users['ada']->id, 3, 'gradebook', 'Seen on the day.', FORMAT_PLAIN);

        $this->criteria($course, [], 60.0);
        $completion = new completion_info($course);

        foreach (['ada' => 30, 'chen' => 31] as $username => $day) {
            $completion->update_state($this->cms['firepage'], COMPLETION_COMPLETE, $this->users[$username]->id);
        }
    }

    private function plain_courses(): void {
        $hidden = $this->course('hidden', ['fullname' => 'Next year\'s course', 'shortname' => 'NEXT', 'category' => $this->courses['office']->id, 'visible' => 0, 'numsections' => 1]);
        $this->activity('nextpage', 'page', $hidden, ['name' => 'To be written', 'section' => 1, 'content' => '<p>...</p>']);

        // Tracks no completion, and has the same full name as another course in another category.
        $office = $this->course('van', ['fullname' => 'Forklift basics', 'shortname' => 'VAN', 'category' => $this->courses['office-vehicles']->id, 'enablecompletion' => 0, 'numsections' => 1]);
        $this->activity('vanpage', 'page', $office, ['name' => 'Keys', 'section' => 1, 'content' => '<p>At the desk.</p>']);
        $this->gen->enrol_user($this->users['chen']->id, $office->id, 'student', 'manual', lab_day(3));
    }

    /** A SCORM 1.2 package of one page, in the place Moodle looks for an uploaded file. */
    private function package_file(): int {
        global $USER;

        $path = make_request_directory() . '/load-limits.zip';
        $zip = new ZipArchive();
        $zip->open($path, ZipArchive::CREATE);
        $zip->addFromString('imsmanifest.xml', '<?xml version="1.0" encoding="UTF-8"?><manifest identifier="LAB-LOAD" version="1.0" xmlns="http://www.imsproject.org/xsd/imscp_rootv1p1p2" xmlns:adlcp="http://www.adlnet.org/xsd/adlcp_rootv1p2"><metadata><schema>ADL SCORM</schema><schemaversion>1.2</schemaversion></metadata><organizations default="ORG"><organization identifier="ORG"><title>Load limits</title><item identifier="ITEM-1" identifierref="RES-1"><title>Load limits</title></item></organization></organizations><resources><resource identifier="RES-1" type="webcontent" adlcp:scormtype="sco" href="index.html"><file href="index.html"/></resource></resources></manifest>');
        $zip->addFromString('index.html', '<!DOCTYPE html><html lang="en"><title>Load limits</title><p>Read the plate on the truck.</p></html>');
        $zip->close();

        $draft = file_get_unused_draft_itemid();
        get_file_storage()->create_file_from_pathname(['component' => 'user', 'filearea' => 'draft', 'contextid' => context_user::instance($USER->id)->id, 'itemid' => $draft, 'filename' => 'load-limits.zip', 'filepath' => '/'], $path);

        return $draft;
    }

    /** One of each activity and question the other courses don't have. Nobody is enrolled. */
    private function every_activity(): void {
        $course = $this->course('all', ['fullname' => 'Every activity', 'shortname' => 'ALL', 'category' => $this->courses['office']->id, 'numsections' => 2]);

        $book = $this->activity('book', 'book', $course, ['name' => 'A book', 'section' => 1]);
        $books = $this->gen->get_plugin_generator('mod_book');
        $books->create_chapter(['bookid' => $book->id, 'title' => 'First chapter', 'content' => '<p>One.</p>', 'pagenum' => 1]);
        $books->create_chapter(['bookid' => $book->id, 'title' => 'A part of it', 'content' => '<p>Two.</p>', 'pagenum' => 2, 'subchapter' => 1]);
        $this->activity('folder', 'folder', $course, ['name' => 'A folder', 'section' => 1, 'files' => $this->draft(['one.txt' => 'One.', 'two.txt' => 'Two.'])]);
        $this->activity('resource', 'resource', $course, ['name' => 'A file', 'section' => 1, 'files' => $this->draft(['checklist.txt' => 'Check the tires.'])]);

        $lesson = $this->activity('lesson', 'lesson', $course, ['name' => 'A lesson', 'section' => 1]);
        $lessons = $this->gen->get_plugin_generator('mod_lesson');
        $lessons->create_content($lesson, ['title' => 'Read this', 'contents_editor' => ['text' => '<p>A page of a lesson.</p>', 'format' => FORMAT_HTML, 'itemid' => 0]]);
        $lessons->create_question_truefalse($lesson, ['title' => 'True or not']);

        $wiki = $this->activity('wiki', 'wiki', $course, ['name' => 'A wiki', 'section' => 2]);
        $this->gen->get_plugin_generator('mod_wiki')->create_first_page($wiki, ['content' => 'The first page.']);
        $data = $this->activity('data', 'data', $course, ['name' => 'A database', 'section' => 2]);
        $this->gen->get_plugin_generator('mod_data')->create_field((object) ['name' => 'Truck', 'type' => 'text'], $data);
        $this->activity('workshop', 'workshop', $course, ['name' => 'A workshop', 'section' => 2]);
        $this->activity('lti', 'lti', $course, ['name' => 'An outside tool', 'section' => 2, 'toolurl' => 'https://example.com/launch']);

        $quiz = $this->activity('allquiz', 'quiz', $course, ['name' => 'Every question', 'section' => 2, 'sumgrades' => 0, 'grade' => 10]);
        $generator = $this->gen->get_plugin_generator('core_question');
        $category = $generator->create_question_category(['contextid' => $this->bank($course)->id, 'name' => 'Every question']);
        $pool = $generator->create_question_category(['contextid' => $this->bank($course)->id, 'name' => 'Random ones', 'parent' => $category->id]);

        foreach ([['description', 'info'], ['multichoice', 'two_of_four'], ['multianswer', 'twosubq'], ['gapselect', 'missingchoiceno'], ['ddwtos', 'fox'], ['calculated', 'sum'], ['ddimageortext', 'xsection']] as [$type, $which]) {
            quiz_add_quiz_question($generator->create_question($type, $which, ['category' => $category->id, 'name' => "A $type question"])->id, $quiz, 1);
        }

        $generator->create_question('truefalse', 'true', ['category' => $pool->id, 'name' => 'Random one']);
        $generator->create_question('truefalse', 'true', ['category' => $pool->id, 'name' => 'Random two']);

        if (method_exists('\\mod_quiz\\structure', 'add_random_questions')) {
            \mod_quiz\quiz_settings::create($quiz->id)->get_structure()->add_random_questions(2, 1, ['filter' => ['category' => ['jointype' => 1, 'values' => [$pool->id], 'filteroptions' => ['includesubcategories' => false]]]]);
        } else {
            quiz_add_random_questions($quiz, 2, $pool->id, 1, false);
        }
    }

    private function draft(array $files): int {
        global $USER;
        $draft = file_get_unused_draft_itemid();

        foreach ($files as $name => $content) {
            get_file_storage()->create_file_from_string(['component' => 'user', 'filearea' => 'draft', 'contextid' => context_user::instance($USER->id)->id, 'itemid' => $draft, 'filename' => $name, 'filepath' => '/'], $content);
        }

        return $draft;
    }

    /** The place of a course's questions: the course up to 4.5, an activity from 5.0. */
    private function bank(stdClass $course): context {
        return class_exists('\core_question\local\bank\question_bank_helper')
            ? context_module::instance(\core_question\local\bank\question_bank_helper::get_default_open_instance_system_type($course, true)->id)
            : context_course::instance($course->id);
    }

    private function roles(): void {
        global $DB;

        $assessor = $this->gen->create_role(['shortname' => 'assessor', 'name' => 'Assessor', 'archetype' => 'teacher']);
        set_role_contextlevels($assessor, [CONTEXT_SYSTEM, CONTEXT_COURSECAT, CONTEXT_COURSE]);
        role_assign($DB->get_field('role', 'id', ['shortname' => 'manager']), $this->users['lena']->id, context_system::instance()->id);
        role_assign($DB->get_field('role', 'id', ['shortname' => 'editingteacher']), $this->users['jo']->id, context_coursecat::instance($this->courses['safety']->id)->id);
        role_assign($assessor, $this->users['kai']->id, context_coursecat::instance($this->courses['office']->id)->id);
    }

    private function competencies(): void {
        global $DB;

        $generator = $this->gen->get_plugin_generator('core_competency');
        $scale = $DB->get_record('scale', ['courseid' => 0], '*', IGNORE_MULTIPLE);
        $count = count(explode(',', $scale->scale));
        $configuration = json_encode([['scaleid' => $scale->id], ['id' => $count, 'scaledefault' => 1, 'proficient' => 1]]);
        $framework = $generator->create_framework(['shortname' => 'Warehouse skills', 'idnumber' => 'WHS', 'scaleid' => $scale->id, 'scaleconfiguration' => $configuration]);
        $parent = $generator->create_competency(['competencyframeworkid' => $framework->get('id'), 'shortname' => 'Driving', 'idnumber' => 'DRV']);
        $forklift = $generator->create_competency(['competencyframeworkid' => $framework->get('id'), 'shortname' => 'Drives a forklift', 'idnumber' => 'DRV-1', 'parentid' => $parent->get('id')]);
        $fire = $generator->create_competency(['competencyframeworkid' => $framework->get('id'), 'shortname' => 'Acts in a fire', 'idnumber' => 'FIRE-1']);
        $generator->create_course_competency(['courseid' => $this->courses['forklift']->id, 'competencyid' => $forklift->get('id')]);
        $generator->create_course_competency(['courseid' => $this->courses['fire']->id, 'competencyid' => $fire->get('id')]);
        $generator->create_user_competency(['userid' => $this->users['ada']->id, 'competencyid' => $forklift->get('id'), 'proficiency' => true, 'grade' => $count]);
        $generator->create_user_competency(['userid' => $this->users['bruno']->id, 'competencyid' => $forklift->get('id'), 'proficiency' => false, 'grade' => 1]);

        $template = $generator->create_template(['shortname' => 'Warehouse start', 'duedate' => 0]);
        $generator->create_template_competency(['templateid' => $template->get('id'), 'competencyid' => $forklift->get('id')]);
        $generator->create_template_competency(['templateid' => $template->get('id'), 'competencyid' => $fire->get('id')]);
        $generator->create_template_cohort(['templateid' => $template->get('id'), 'cohortid' => $this->cohorts['warehouse']->id]);
        $generator->create_template(['shortname' => 'Nothing linked yet', 'duedate' => 0]);
        $generator->create_plan(['userid' => $this->users['ada']->id, 'templateid' => $template->get('id'), 'name' => 'Warehouse start', 'status' => \core_competency\plan::STATUS_ACTIVE]);
        $own = $generator->create_plan(['userid' => $this->users['bruno']->id, 'name' => 'A plan of his own', 'status' => \core_competency\plan::STATUS_COMPLETE]);
        $generator->create_user_competency_plan(['userid' => $this->users['bruno']->id, 'competencyid' => $fire->get('id'), 'planid' => $own->get('id'), 'proficiency' => true, 'grade' => $count]);
    }

    private function badges(): void {
        global $DB;

        $badge = (object) [
            'name' => 'Safe driver', 'description' => 'Completed Forklift basics.', 'timecreated' => lab_day(0), 'timemodified' => lab_day(0),
            'usercreated' => get_admin()->id, 'usermodified' => get_admin()->id, 'issuername' => 'Moodle lab', 'issuerurl' => 'http://moodle.lab.test', 'issuercontact' => 'admin@lab.test',
            'expiredate' => null, 'expireperiod' => null, 'type' => BADGE_TYPE_COURSE, 'courseid' => $this->courses['forklift']->id, 'messagesubject' => 'Badge', 'message' => 'Well done.',
            'attachment' => 1, 'notification' => 0, 'status' => BADGE_STATUS_ACTIVE_LOCKED, 'version' => '1', 'language' => 'en', 'imagecaption' => 'A truck',
        ];
        $badge->id = $DB->insert_record('badge', $badge);
        $DB->insert_record('badge_issued', (object) ['badgeid' => $badge->id, 'userid' => $this->users['ada']->id, 'uniquehash' => sha1('lab badge ada'), 'dateissued' => lab_day(41), 'dateexpire' => lab_day(406), 'visible' => 1, 'issuernotified' => null]);
    }

    /**
     * The records of the custom certificate plug-in. The plug-in does not come with Moodle, so where it is missing its two
     * tables are made with the columns a move reads.
     */
    private function certificates(): void {
        global $DB;
        $manager = $DB->get_manager();

        foreach (['customcert' => ['course' => XMLDB_TYPE_INTEGER, 'templateid' => XMLDB_TYPE_INTEGER, 'name' => XMLDB_TYPE_CHAR, 'timecreated' => XMLDB_TYPE_INTEGER, 'timemodified' => XMLDB_TYPE_INTEGER], 'customcert_issues' => ['userid' => XMLDB_TYPE_INTEGER, 'customcertid' => XMLDB_TYPE_INTEGER, 'code' => XMLDB_TYPE_CHAR, 'emailed' => XMLDB_TYPE_INTEGER, 'timecreated' => XMLDB_TYPE_INTEGER]] as $name => $columns) {
            if ($manager->table_exists($name)) {
                continue;
            }

            $table = new xmldb_table($name);
            $table->add_field('id', XMLDB_TYPE_INTEGER, '10', null, XMLDB_NOTNULL, XMLDB_SEQUENCE);

            foreach ($columns as $column => $type) {
                $text = $type === XMLDB_TYPE_CHAR;
                $table->add_field($column, $type, $text ? '255' : '10', null, XMLDB_NOTNULL, null, $text ? null : '0');
            }

            $table->add_key('primary', XMLDB_KEY_PRIMARY, ['id']);
            $manager->create_table($table);
        }

        $certificate = $DB->insert_record('customcert', (object) ['course' => $this->courses['forklift']->id, 'templateid' => 1, 'name' => 'Forklift certificate', 'timecreated' => lab_day(0), 'timemodified' => lab_day(0)]);
        $DB->insert_record('customcert_issues', (object) ['userid' => $this->users['ada']->id, 'customcertid' => $certificate, 'code' => 'LabCert001', 'emailed' => 1, 'timecreated' => lab_day(41)]);
        $DB->insert_record('customcert_issues', (object) ['userid' => $this->users['ivan']->id, 'customcertid' => $certificate, 'code' => 'LabCert002', 'emailed' => 0, 'timecreated' => lab_day(42)]);
    }

    /** Lets Moodle work out who completed what, and gives the records the dates of the made-up history. */
    private function finish(): void {
        global $DB;

        foreach (['forklift', 'fire'] as $key) {
            grade_regrade_final_grades($this->courses[$key]->id);
        }

        // The course total of one person was set by hand.
        $total = grade_item::fetch_course_item($this->courses['fire']->id);
        $total->update_final_grade($this->users['bruno']->id, 61, 'gradebook', 'Agreed with the trainer.');

        ob_start();
        (new \core\task\completion_daily_task())->execute();
        (new \core\task\completion_regular_task())->execute();
        // Moodle leaves out what changed in the second it starts in.
        sleep(2);
        (new \core\task\completion_regular_task())->execute();
        ob_end_clean();

        foreach ($DB->get_records_select('course_modules_completion', 'completionstate > 0', null, 'id') as $row) {
            $DB->set_field('course_modules_completion', 'timemodified', lab_day(20, (int) ($row->userid % 50)), ['id' => $row->id]);
        }

        $days = ['FORK-1' => 40, 'FIRE' => 50];

        foreach ($DB->get_records_select('course_completions', 'timecompleted IS NOT NULL', null, 'id') as $row) {
            $DB->set_field('course_completions', 'timecompleted', lab_day($days[$DB->get_field('course', 'shortname', ['id' => $row->course])], (int) ($row->userid % 50)), ['id' => $row->id]);
        }

        $DB->execute('UPDATE {user_enrolments} SET timecreated = ?, timemodified = ?', [lab_day(1), lab_day(1)]);
        $DB->execute('UPDATE {cohort_members} SET timeadded = ?', [lab_day(1)]);

        // Left the company after the records were made: Moodle keeps the row and its records.
        delete_user($DB->get_record('user', ['id' => $this->users['ivan']->id]));
        rebuild_course_cache(0, true);
    }
}
