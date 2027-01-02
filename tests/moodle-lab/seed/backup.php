<?php
// Makes a backup of every course, with its people and their records, the way Moodle's own backup page does.

define('CLI_SCRIPT', true);
require('/var/www/html/config.php');
require_once($CFG->libdir . '/clilib.php');
require_once($CFG->dirroot . '/backup/util/includes/backup_includes.php');

[$options] = cli_get_params(['destination' => '/lab/output']);
core_php_time_limit::raise();
raise_memory_limit(MEMORY_EXTRA);

foreach ($DB->get_records_select('course', 'id <> ?', [SITEID], 'shortname') as $course) {
    $controller = new backup_controller(backup::TYPE_1COURSE, $course->id, backup::FORMAT_MOODLE, backup::INTERACTIVE_NO, backup::MODE_GENERAL, get_admin()->id);

    foreach (['users' => 1, 'role_assignments' => 1, 'activities' => 1, 'blocks' => 0, 'files' => 1, 'comments' => 1, 'badges' => 1, 'userscompletion' => 1, 'logs' => 0, 'grade_histories' => 0, 'questionbank' => 1, 'groups' => 1, 'competencies' => 1] as $name => $value) {
        $plan = $controller->get_plan();

        if ($plan->setting_exists($name) && $plan->get_setting($name)->get_status() === base_setting::NOT_LOCKED) {
            $plan->get_setting($name)->set_value($value);
        }
    }

    $controller->execute_plan();
    $file = $controller->get_results()['backup_destination'];
    $file->copy_content_to("$options[destination]/$course->shortname.mbz");
    $file->delete();
    $controller->destroy();
    echo "Backed up $course->shortname.\n";
}
