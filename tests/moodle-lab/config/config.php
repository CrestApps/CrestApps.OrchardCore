<?php
// The configuration of every Moodle of the lab. Which Moodle and which database it is comes from the compose file.

unset($CFG);
global $CFG;
$CFG = new stdClass();

$CFG->dbtype = getenv('MOODLE_LAB_DBTYPE');
$CFG->dblibrary = 'native';
$CFG->dbhost = getenv('MOODLE_LAB_DBHOST');
$CFG->dbname = 'moodle';
$CFG->dbuser = 'moodle';
$CFG->dbpass = 'moodle';
$CFG->prefix = getenv('MOODLE_LAB_PREFIX') ?: 'mdl_';
$CFG->dboptions = ['dbcollation' => 'utf8mb4_unicode_ci'];

$CFG->wwwroot = 'http://moodle.lab.test';
$CFG->dataroot = '/var/www/moodledata';
$CFG->admin = 'admin';
$CFG->directorypermissions = 02777;

// Nothing leaves the lab.
$CFG->noemailever = true;
$CFG->disableupdatenotifications = true;

// Moodle's own test generator reads these; the lab never runs PHPUnit.
$CFG->phpunit_prefix = 'phpu_';
$CFG->phpunit_dataroot = '/var/www/phpunitdata';

require_once(getenv('MOODLE_LAB_SETUP'));
