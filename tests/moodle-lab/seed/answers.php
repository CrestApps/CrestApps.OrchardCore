<?php
// Writes what this Moodle holds, by names instead of ids, so a move of it can be compared with it. It only reads.

define('CLI_SCRIPT', true);
require('/var/www/html/config.php');
require_once(__DIR__ . '/lib.php');

echo json_encode((new lab_answers())->all(), JSON_PRETTY_PRINT | JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR), "\n";

/** Reads the records with their names. Every list has an order of its own, so two runs write the same text. */
final class lab_answers {
    public function all(): array {
        return [
            'people' => $this->people(),
            'roles' => $this->roles(),
            'categories' => $this->categories(),
            'cohorts' => $this->cohorts(),
            'courses' => $this->courses(),
            'groups' => $this->groups(),
            'enrolments' => $this->enrolments(),
            'activityCompletions' => $this->activity_completions(),
            'courseCompletions' => $this->course_completions(),
            'grades' => $this->grades(),
            'quizAttempts' => $this->quiz_attempts(),
            'packageTracks' => $this->package_tracks(),
            'submissions' => $this->submissions(),
            'surveyAnswers' => $this->survey_answers(),
            'choiceAnswers' => $this->choice_answers(),
            'certificates' => $this->certificates(),
            'badges' => $this->badges(),
            'competencies' => $this->competencies(),
            'plans' => $this->plans(),
            'archive' => $this->archive(),
            'rows' => $this->rows(),
        ];
    }

    private function people(): array {
        $people = $this->read('SELECT id, username, firstname, lastname, email, auth, lang, timezone, country, city, suspended, deleted FROM {user}');

        foreach ($people as &$person) {
            $person['fields'] = array_column($this->read('SELECT f.shortname, d.data FROM {user_info_data} d JOIN {user_info_field} f ON f.id = d.fieldid WHERE d.userid = ? ORDER BY f.shortname', [$person['id']]), 'data', 'shortname');
            unset($person['id']);
        }

        return $this->sorted($people);
    }

    private function roles(): array {
        $rows = $this->read('SELECT r.shortname AS role, u.username AS person, c.contextlevel AS level, c.instanceid FROM {role_assignments} a JOIN {role} r ON r.id = a.roleid JOIN {user} u ON u.id = a.userid JOIN {context} c ON c.id = a.contextid');

        foreach ($rows as &$row) {
            $row['place'] = match ((int) $row['level']) {
                CONTEXT_COURSECAT => implode(' / ', $this->category_path((int) $row['instanceid'])),
                CONTEXT_COURSE => $this->course_name((int) $row['instanceid']),
                default => '',
            };
            unset($row['instanceid']);
        }

        return $this->sorted($rows);
    }

    private function categories(): array {
        global $DB;

        return $this->sorted(array_map(fn($row) => ['path' => $this->category_path((int) $row->id), 'idnumber' => (string) $row->idnumber, 'visible' => (int) $row->visible], array_values($DB->get_records('course_categories'))));
    }

    private function cohorts(): array {
        $rows = $this->read('SELECT id, name, idnumber FROM {cohort}');

        foreach ($rows as &$row) {
            $row['members'] = $this->names('SELECT u.username FROM {cohort_members} m JOIN {user} u ON u.id = m.userid WHERE m.cohortid = ?', [$row['id']]);
            unset($row['id']);
        }

        return $this->sorted($rows);
    }

    private function courses(): array {
        $rows = $this->read('SELECT id, shortname, fullname, idnumber, category, visible, enablecompletion, startdate FROM {course} WHERE id <> ?', [SITEID]);

        foreach ($rows as &$row) {
            $row['category'] = $this->category_path((int) $row['category']);
            $row['startdate'] = $this->time($row['startdate']);
            $row['activities'] = $this->sorted($this->read('SELECT m.name AS type, cm.instance, cm.visible, cm.completion FROM {course_modules} cm JOIN {modules} m ON m.id = cm.module WHERE cm.course = ? AND m.name <> ?', [$row['id'], 'qbank'], function (array $activity) {
                $activity['name'] = $this->activity_name($activity['type'], (int) $activity['instance']);
                unset($activity['instance']);

                return $activity;
            }));
            unset($row['id']);
        }

        return $this->sorted($rows);
    }

    private function groups(): array {
        $rows = $this->read('SELECT g.id, g.courseid, g.name, g.idnumber FROM {groups} g');

        foreach ($rows as &$row) {
            $row['course'] = $this->course_name((int) $row['courseid']);
            $row['members'] = $this->names('SELECT u.username FROM {groups_members} m JOIN {user} u ON u.id = m.userid WHERE m.groupid = ?', [$row['id']]);
            $row['groupings'] = $this->names('SELECT p.name FROM {groupings_groups} x JOIN {groupings} p ON p.id = x.groupingid WHERE x.groupid = ?', [$row['id']]);
            unset($row['id'], $row['courseid']);
        }

        return $this->sorted($rows);
    }

    private function enrolments(): array {
        return $this->sorted($this->read('SELECT c.shortname AS course, u.username AS person, e.enrol AS method, x.status AS suspended, e.status AS closed, x.timestart, x.timeend FROM {user_enrolments} x JOIN {enrol} e ON e.id = x.enrolid JOIN {course} c ON c.id = e.courseid JOIN {user} u ON u.id = x.userid', [], fn($row) => $this->times($row, 'timestart', 'timeend')));
    }

    private function activity_completions(): array {
        return $this->sorted($this->read('SELECT c.shortname AS course, m.name AS type, cm.instance, u.username AS person, x.completionstate AS state, x.timemodified FROM {course_modules_completion} x JOIN {course_modules} cm ON cm.id = x.coursemoduleid JOIN {modules} m ON m.id = cm.module JOIN {course} c ON c.id = cm.course JOIN {user} u ON u.id = x.userid WHERE x.completionstate > 0', [], function (array $row) {
            $row['activity'] = $this->activity_name($row['type'], (int) $row['instance']);
            unset($row['instance']);

            return $this->times($row, 'timemodified');
        }));
    }

    private function course_completions(): array {
        return $this->sorted($this->read('SELECT c.shortname AS course, u.username AS person, x.timecompleted FROM {course_completions} x JOIN {course} c ON c.id = x.course JOIN {user} u ON u.id = x.userid WHERE x.timecompleted IS NOT NULL', [], fn($row) => $this->times($row, 'timecompleted')));
    }

    private function grades(): array {
        return $this->sorted($this->read('SELECT c.shortname AS course, i.itemtype AS kind, i.itemname AS item, k.fullname AS category, i.grademin, i.grademax, u.username AS person, g.rawgrade, g.finalgrade, g.overridden, g.excluded, g.feedback FROM {grade_grades} g JOIN {grade_items} i ON i.id = g.itemid JOIN {course} c ON c.id = i.courseid JOIN {user} u ON u.id = g.userid LEFT JOIN {grade_categories} k ON k.id = i.iteminstance AND i.itemtype = ? WHERE g.finalgrade IS NOT NULL', ['category'], function (array $row) {
            foreach (['grademin', 'grademax', 'rawgrade', 'finalgrade'] as $name) {
                $row[$name] = $this->number($row[$name]);
            }

            $row['overridden'] = (int) ($row['overridden'] > 0);
            $row['excluded'] = (int) ($row['excluded'] > 0);

            return $row;
        }));
    }

    private function quiz_attempts(): array {
        $rows = $this->read('SELECT a.uniqueid, q.name AS quiz, c.shortname AS course, u.username AS person, a.attempt, a.state, a.timestart, a.timefinish, a.sumgrades FROM {quiz_attempts} a JOIN {quiz} q ON q.id = a.quiz JOIN {course} c ON c.id = q.course JOIN {user} u ON u.id = a.userid WHERE a.preview = 0');

        foreach ($rows as &$row) {
            $row = $this->times($row, 'timestart', 'timefinish');
            $row['sumgrades'] = $this->number($row['sumgrades']);
            $row['questions'] = $this->read('SELECT x.id, x.slot, q.qtype AS type, q.name, x.maxmark, x.questionsummary, x.rightanswer, x.responsesummary FROM {question_attempts} x JOIN {question} q ON q.id = x.questionid WHERE x.questionusageid = ? ORDER BY x.slot', [$row['uniqueid']], function (array $question) {
                global $DB;
                $steps = $DB->get_records('question_attempt_steps', ['questionattemptid' => $question['id']], 'sequencenumber DESC', 'id, state, fraction', 0, 1);
                $last = reset($steps);
                $question['state'] = $last->state;
                $question['mark'] = $last->fraction === null ? null : $this->number($last->fraction * $question['maxmark']);
                $question['maxmark'] = $this->number($question['maxmark']);

                // Moodle writes the choices in the order this person saw them, which differs from run to run.
                if ($question['type'] === 'multichoice' || $question['type'] === 'match') {
                    unset($question['questionsummary'], $question['rightanswer']);
                    $question['responsesummary'] = $this->unordered($question['responsesummary']);
                }

                unset($question['id']);

                return $question;
            });
            unset($row['uniqueid']);
        }

        return $this->sorted($rows);
    }

    private function package_tracks(): array {
        global $DB;

        // Moodle 4.3 split the table of tracks in three.
        $sql = $DB->get_manager()->table_exists('scorm_scoes_value')
            ? 'SELECT s.name AS package, c.shortname AS course, u.username AS person, a.attempt, o.identifier AS sco, e.element, v.value FROM {scorm_scoes_value} v JOIN {scorm_attempt} a ON a.id = v.attemptid JOIN {scorm_element} e ON e.id = v.elementid JOIN {scorm_scoes} o ON o.id = v.scoid JOIN {scorm} s ON s.id = a.scormid JOIN {course} c ON c.id = s.course JOIN {user} u ON u.id = a.userid'
            : 'SELECT s.name AS package, c.shortname AS course, u.username AS person, t.attempt, o.identifier AS sco, t.element, t.value FROM {scorm_scoes_track} t JOIN {scorm_scoes} o ON o.id = t.scoid JOIN {scorm} s ON s.id = t.scormid JOIN {course} c ON c.id = s.course JOIN {user} u ON u.id = t.userid';

        return $this->sorted($this->read($sql));
    }

    private function submissions(): array {
        return $this->sorted($this->read('SELECT s.id, s.assignment, s.userid, a.name AS assignment_name, c.shortname AS course, u.username AS person, s.attemptnumber AS attempt, s.status, s.latest, s.timemodified, t.onlinetext FROM {assign_submission} s JOIN {assign} a ON a.id = s.assignment JOIN {course} c ON c.id = a.course JOIN {user} u ON u.id = s.userid LEFT JOIN {assignsubmission_onlinetext} t ON t.submission = s.id', [], function (array $row) {
            global $DB;
            $grade = $DB->get_record('assign_grades', ['assignment' => $row['assignment'], 'userid' => $row['userid'], 'attemptnumber' => $row['attempt']]);
            $row['grade'] = $grade && $grade->grade >= 0 ? $this->number($grade->grade) : null;
            $row['feedback'] = $grade ? (string) $DB->get_field('assignfeedback_comments', 'commenttext', ['grade' => $grade->id]) : '';
            $row['files'] = $this->files('assignsubmission_file', 'submission_files', (int) $row['id']);
            $row['feedbackFiles'] = $grade ? $this->files('assignfeedback_file', 'feedback_files', (int) $grade->id) : [];
            unset($row['id'], $row['assignment'], $row['userid']);

            return $this->times($row, 'timemodified');
        }));
    }

    private function survey_answers(): array {
        return $this->sorted($this->read('SELECT x.id, f.name AS form, c.shortname AS course, u.username AS person, x.anonymous_response AS anonymity, x.timemodified FROM {feedback_completed} x JOIN {feedback} f ON f.id = x.feedback JOIN {course} c ON c.id = f.course LEFT JOIN {user} u ON u.id = x.userid', [], function (array $row) {
            $row['answers'] = $this->read('SELECT i.typ AS type, i.name AS question, v.value FROM {feedback_value} v JOIN {feedback_item} i ON i.id = v.item WHERE v.completed = ? ORDER BY i.position, i.id', [$row['id']]);
            unset($row['id']);

            return $this->times($row, 'timemodified');
        }));
    }

    private function choice_answers(): array {
        return $this->sorted($this->read('SELECT h.name AS choice, c.shortname AS course, u.username AS person, o.text AS answer, x.timemodified FROM {choice_answers} x JOIN {choice} h ON h.id = x.choiceid JOIN {choice_options} o ON o.id = x.optionid JOIN {course} c ON c.id = h.course JOIN {user} u ON u.id = x.userid', [], fn($row) => $this->times($row, 'timemodified')));
    }

    private function certificates(): array {
        return $this->sorted($this->read('SELECT t.name AS certificate, c.shortname AS course, u.username AS person, x.code, x.timecreated FROM {customcert_issues} x JOIN {customcert} t ON t.id = x.customcertid JOIN {course} c ON c.id = t.course JOIN {user} u ON u.id = x.userid', [], fn($row) => $this->times($row, 'timecreated')));
    }

    private function badges(): array {
        return $this->sorted($this->read('SELECT b.name AS badge, c.shortname AS course, u.username AS person, x.uniquehash AS code, x.dateissued, x.dateexpire FROM {badge_issued} x JOIN {badge} b ON b.id = x.badgeid LEFT JOIN {course} c ON c.id = b.courseid JOIN {user} u ON u.id = x.userid', [], fn($row) => $this->times($row, 'dateissued', 'dateexpire')));
    }

    private function competencies(): array {
        return [
            'skills' => $this->sorted($this->read('SELECT f.shortname AS framework, c.shortname AS competency, c.idnumber, p.shortname AS parent FROM {competency} c JOIN {competency_framework} f ON f.id = c.competencyframeworkid LEFT JOIN {competency} p ON p.id = c.parentid')),
            'courses' => $this->sorted($this->read('SELECT k.shortname AS course, c.shortname AS competency FROM {competency_coursecomp} x JOIN {competency} c ON c.id = x.competencyid JOIN {course} k ON k.id = x.courseid')),
            'ratings' => $this->sorted($this->read('SELECT u.username AS person, c.shortname AS competency, x.proficiency, x.grade FROM {competency_usercomp} x JOIN {competency} c ON c.id = x.competencyid JOIN {user} u ON u.id = x.userid')),
        ];
    }

    private function plans(): array {
        $templates = $this->read('SELECT id, shortname AS template FROM {competency_template}', [], function (array $row) {
            $row['competencies'] = $this->names('SELECT c.shortname FROM {competency_templatecomp} x JOIN {competency} c ON c.id = x.competencyid WHERE x.templateid = ?', [$row['id']]);
            $row['cohorts'] = $this->names('SELECT c.name FROM {competency_templatecohort} x JOIN {cohort} c ON c.id = x.cohortid WHERE x.templateid = ?', [$row['id']]);
            unset($row['id']);

            return $row;
        });
        $plans = $this->read('SELECT p.name AS plan, u.username AS person, t.shortname AS template, p.status FROM {competency_plan} p JOIN {user} u ON u.id = p.userid LEFT JOIN {competency_template} t ON t.id = p.templateid');

        return ['templates' => $this->sorted($templates), 'plans' => $this->sorted($plans)];
    }

    private function archive(): array {
        return [
            'posts' => $this->sorted($this->read('SELECT c.shortname AS course, f.name AS forum, d.name AS discussion, p.subject, p.message, u.username AS person FROM {forum_posts} p JOIN {forum_discussions} d ON d.id = p.discussion JOIN {forum} f ON f.id = d.forum JOIN {course} c ON c.id = f.course JOIN {user} u ON u.id = p.userid')),
            'entries' => $this->sorted($this->read('SELECT c.shortname AS course, g.name AS glossary, e.concept, e.definition, u.username AS person FROM {glossary_entries} e JOIN {glossary} g ON g.id = e.glossaryid JOIN {course} c ON c.id = g.course JOIN {user} u ON u.id = e.userid')),
        ];
    }

    // The tables a move reads. The log grows with what the scripts do, so only its presence counts.
    private function rows(): array {
        global $DB;
        $counts = [];

        foreach (['user', 'role_assignments', 'course_categories', 'cohort', 'cohort_members', 'groups', 'groups_members', 'course', 'course_modules', 'user_enrolments', 'course_modules_completion', 'course_completions', 'grade_items', 'grade_grades', 'quiz_attempts', 'question_attempts', 'assign_submission', 'assign_grades', 'feedback_completed', 'feedback_value', 'choice_answers', 'customcert_issues', 'badge_issued', 'competency', 'competency_usercomp', 'competency_plan', 'forum_posts', 'glossary_entries'] as $table) {
            $counts[$table] = $DB->count_records($table);
        }

        // From 5.0 a question bank is an activity.
        $counts['course_modules'] -= $DB->count_records_sql('SELECT COUNT(1) FROM {course_modules} cm JOIN {modules} m ON m.id = cm.module WHERE m.name = ?', ['qbank']);

        $counts['logstore_standard_log'] = $DB->record_exists('logstore_standard_log', []) ? 'some' : 'none';

        return $counts;
    }

    private function files(string $component, string $area, int $itemid): array {
        return $this->sorted($this->read("SELECT filename AS name, filesize AS size, contenthash AS hash FROM {files} WHERE component = ? AND filearea = ? AND itemid = ? AND filename <> '.'", [$component, $area, $itemid]));
    }

    private function read(string $sql, array $parameters = [], ?callable $change = null): array {
        global $DB;
        $rows = [];

        foreach ($DB->get_recordset_sql($sql, $parameters) as $row) {
            $row = (array) $row;
            $rows[] = $change === null ? $row : $change($row);
        }

        // Databases and versions differ in which columns come back as numbers. Moodle renames a person it deletes to the
        // address and the time of that moment, which is another one in every run.
        array_walk_recursive($rows, function (&$value) {
            $value = is_int($value) || is_float($value) ? (string) $value : $value;
            $value = is_string($value) ? preg_replace('/^(\S+@lab\.test)\.\d{10}$/', '$1.*', $value) : $value;
        });

        return $rows;
    }

    private function names(string $sql, array $parameters): array {
        global $DB;
        $names = $DB->get_fieldset_sql($sql, $parameters);
        sort($names, SORT_STRING);

        return $names;
    }

    private function sorted(array $rows): array {
        usort($rows, fn($a, $b) => strcmp(json_encode($a), json_encode($b)));

        return $rows;
    }

    private function unordered(?string $summary): ?string {
        if ($summary === null) {
            return null;
        }

        $parts = array_map('trim', explode(';', $summary));
        sort($parts, SORT_STRING);

        return implode('; ', $parts);
    }

    private function category_path(int $id): array {
        global $DB;
        $names = [];

        while ($id > 0) {
            $category = $DB->get_record('course_categories', ['id' => $id], 'name, parent', MUST_EXIST);
            array_unshift($names, $category->name);
            $id = (int) $category->parent;
        }

        return $names;
    }

    private function course_name(int $id): string {
        global $DB;

        return $DB->get_field('course', 'shortname', ['id' => $id], MUST_EXIST);
    }

    private function activity_name(string $type, int $instance): string {
        global $DB;

        return (string) $DB->get_field($type, 'name', ['id' => $instance]);
    }

    private function times(array $row, string ...$names): array {
        foreach ($names as $name) {
            $row[$name] = $this->time($row[$name]);
        }

        return $row;
    }

    private function time($value): ?string {
        return (int) $value > 0 ? gmdate('Y-m-d\TH:i:s\Z', (int) $value) : null;
    }

    private function number($value): ?string {
        return $value === null ? null : rtrim(rtrim(number_format((float) $value, 5, '.', ''), '0'), '.');
    }
}
