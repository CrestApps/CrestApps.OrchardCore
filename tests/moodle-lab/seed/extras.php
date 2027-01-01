<?php
// Adds what only some versions have, after the expected records were written: their backups have to import, and the
// records of every version stay the same.

define('CLI_SCRIPT', true);
require('/var/www/html/config.php');
require_once(__DIR__ . '/phpunit-stub.php');
require_once($CFG->libdir . '/testing/generator/lib.php');
require_once($CFG->dirroot . '/course/lib.php');

\core\session\manager::set_user(get_admin());

if (!file_exists($CFG->dirroot . '/mod/subsection/version.php')) {
    exit(0);
}

$gen = new testing_data_generator();
$DB->set_field('modules', 'visible', 1, ['name' => 'subsection']);
$course = $gen->create_course(['fullname' => 'A course with subsections', 'shortname' => 'SUB', 'format' => 'topics', 'numsections' => 2], ['createsections' => true]);
$gen->create_module('page', ['course' => $course->id, 'name' => 'Before the subsection', 'section' => 1, 'content' => '<p>One.</p>']);
$subsection = $gen->create_module('subsection', ['course' => $course->id, 'name' => 'A subsection', 'section' => 1]);
$section = $DB->get_field('course_sections', 'section', ['course' => $course->id, 'component' => 'mod_subsection', 'itemid' => $subsection->id], MUST_EXIST);
$gen->create_module('page', ['course' => $course->id, 'name' => 'In the subsection', 'section' => $section, 'content' => '<p>Two.</p>']);
$gen->create_module('page', ['course' => $course->id, 'name' => 'After the subsection', 'section' => 1, 'content' => '<p>Three.</p>']);
echo "Added what only this version has.\n";
