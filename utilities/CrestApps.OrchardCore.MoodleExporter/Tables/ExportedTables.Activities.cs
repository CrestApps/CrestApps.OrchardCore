namespace CrestApps.OrchardCore.MoodleExporter.Tables;

/// <content>
/// Activities and what people did in them.
/// </content>
internal static partial class ExportedTables
{
    private static IEnumerable<ExportedTable> Activities =>
    [
        new("quiz")
        {
            Columns = """
                course name intro introformat timeopen timeclose timelimit overduehandling graceperiod preferredbehaviour canredoquestions attemptonlast
                grademethod decimalpoints questiondecimalpoints reviewattempt reviewcorrectness reviewmarks reviewspecificfeedback reviewgeneralfeedback
                reviewrightanswer reviewoverallfeedback questionsperpage navmethod shuffleanswers sumgrades grade timecreated timemodified password subnet
                browsersecurity delay1 delay2 showuserpicture showblocks completionattemptsexhausted completionminattempts allowofflineattempts reviewmaxmarks?
                duedate?
                """,
            Skipped = "attempts precreateattempts?",
            Extra = [("attempts_number", "t.attempts")],
            Masked = "password",
            Module = "quiz",
        },
        new("quiz_attempts")
        {
            Columns = """
                quiz userid attempt uniqueid layout currentpage preview state timestart timefinish timemodified timemodifiedoffline sumgrades
                gradednotificationsenttime
                """,
            Skipped = "timecheckstate",
            Module = "quiz",
            Joins = "JOIN {quiz_attempts} t ON t.quiz = a.id",
            Where = "t.preview = 0",
            Person = "t.userid",
        },
        new("quiz_grades")
        {
            Columns = "quiz userid grade timemodified",
            Module = "quiz",
            Joins = "JOIN {quiz_grades} t ON t.quiz = a.id",
            Person = "t.userid",
        },
        new("question_attempts")
        {
            Columns = "questionusageid slot behaviour questionid variant maxmark minfraction maxfraction flagged questionsummary rightanswer responsesummary timemodified",
            Module = "quiz",
            Joins = "JOIN {quiz_attempts} z ON z.quiz = a.id JOIN {question_attempts} t ON t.questionusageid = z.uniqueid",
            Extra = [("quiz", "a.id"), ("quizattemptid", "z.id")],
            Where = "z.preview = 0",
            Person = "z.userid",
            Order = "z.id, t.slot, t.id",
        },
        new("question_attempt_steps")
        {
            Columns = "questionattemptid sequencenumber state fraction timecreated userid",
            Module = "quiz",
            Joins = "JOIN {quiz_attempts} z ON z.quiz = a.id JOIN {question_attempts} q ON q.questionusageid = z.uniqueid JOIN {question_attempt_steps} t ON t.questionattemptid = q.id",
            Extra = [("quizattemptid", "z.id")],
            Where = "z.preview = 0",
            Person = "z.userid",
            Order = "z.id, q.slot, q.id, t.sequencenumber, t.id",
        },
        new("question_attempt_step_data")
        {
            Columns = "attemptstepid name value",
            Id = "CONCAT(t.attemptstepid, ':', t.name)",
            Module = "quiz",
            Joins = "JOIN {quiz_attempts} z ON z.quiz = a.id JOIN {question_attempts} q ON q.questionusageid = z.uniqueid JOIN {question_attempt_steps} s ON s.questionattemptid = q.id JOIN {question_attempt_step_data} t ON t.attemptstepid = s.id",
            Extra = [("quizattemptid", "z.id"), ("questionattemptid", "q.id")],
            Where = "z.preview = 0",
            Person = "z.userid",
            Order = "z.id, q.slot, q.id, s.sequencenumber, s.id, t.id",
        },
        new("scorm")
        {
            Columns = """
                course name scormtype reference intro introformat version maxgrade grademethod whatgrade maxattempt forcecompleted forcenewattempt lastattemptlock
                masteryoverride displayattemptstatus displaycoursestructure updatefreq sha1hash md5hash revision launch skipview hidebrowse hidetoc nav
                navpositionleft navpositiontop auto popup options width height timeopen timeclose timemodified completionstatusrequired completionscorerequired
                completionstatusallscos autocommit
                """,
            Module = "scorm",
        },
        new("scorm_scoes")
        {
            Columns = "scorm manifest organization parent identifier launch scormtype title sortorder",
            Module = "scorm",
            Joins = "JOIN {scorm_scoes} t ON t.scorm = a.id",
            Order = "t.sortorder, t.id",
        },
        new("scorm_scoes_track")
        {
            Columns = "scormid scoid userid attempt element value timemodified",
            Module = "scorm",
            Joins = "JOIN {scorm_scoes} s ON s.scorm = a.id JOIN {scorm_scoes_track} t ON t.scoid = s.id",
            Person = "t.userid",
            Order = "s.sortorder, s.id, t.id",
            IsOptional = true,
        },

        // Moodle 4.3 cut the table above into three.
        new("scorm_scoes_track")
        {
            Source = "scorm_scoes_value",
            Columns = "scoid value timemodified",
            Skipped = "attemptid elementid",
            Module = "scorm",
            Joins = "JOIN {scorm_scoes} s ON s.scorm = a.id JOIN {scorm_scoes_value} t ON t.scoid = s.id JOIN {scorm_attempt} p ON p.id = t.attemptid JOIN {scorm_element} e ON e.id = t.elementid",
            Extra = [("scormid", "p.scormid"), ("userid", "p.userid"), ("attempt", "p.attempt"), ("element", "e.element")],
            Person = "p.userid",
            Order = "s.sortorder, s.id, t.id",
            IsOptional = true,
        },
        new("assign")
        {
            Columns = """
                course name intro introformat alwaysshowdescription submissiondrafts sendnotifications sendlatenotifications duedate allowsubmissionsfromdate grade
                timemodified requiresubmissionstatement completionsubmit cutoffdate gradingduedate teamsubmission requireallteammemberssubmit teamsubmissiongroupingid
                blindmarking hidegrader revealidentities attemptreopenmethod maxattempts markingworkflow markingallocation sendstudentnotifications
                preventsubmissionnotingroup activityformat timelimit submissionattachments markinganonymous? markercount? optionalmarkercount? gradepenalty?
                """,
            Skipped = "nosubmissions activity multimarkmethod? multimarkrounding?",
            Module = "assign",
        },
        new("assign_submission")
        {
            Columns = "assignment userid timecreated timemodified status groupid attemptnumber latest",
            Skipped = "timestarted",
            Module = "assign",
            Joins = "JOIN {assign_submission} t ON t.assignment = a.id",
            Person = "t.userid",
        },
        new("assignsubmission_onlinetext")
        {
            Columns = "assignment submission onlinetext onlineformat",
            Id = "t.submission",
            Module = "assign",
            Joins = "JOIN {assign_submission} s ON s.assignment = a.id JOIN {assignsubmission_onlinetext} t ON t.submission = s.id",
            Person = "s.userid",
            Order = "s.id, t.id",
        },
        new("assign_grades")
        {
            Columns = "assignment userid timecreated timemodified grader grade attemptnumber penalty?",
            Module = "assign",
            Joins = "JOIN {assign_grades} t ON t.assignment = a.id",
            Person = "t.userid",
        },
        new("assignfeedback_comments")
        {
            Columns = "assignment grade commenttext commentformat",
            Skipped = "mark?",
            Id = "t.grade",
            Module = "assign",
            Joins = "JOIN {assign_grades} g ON g.assignment = a.id JOIN {assignfeedback_comments} t ON t.grade = g.id",
            Person = "g.userid",
            Order = "g.id, t.id",
        },
        new("assign_user_flags")
        {
            Columns = "userid assignment locked mailed extensionduedate workflowstate allocatedmarker?",
            Module = "assign",
            Joins = "JOIN {assign_user_flags} t ON t.assignment = a.id",
            Person = "t.userid",
        },
        new("feedback")
        {
            Columns = """
                course name intro introformat anonymous email_notification multiple_submit autonumbering site_after_submit page_after_submit page_after_submitformat
                publish_stats timeopen timeclose timemodified completionsubmit
                """,
            Module = "feedback",
        },
        new("feedback_item")
        {
            Columns = "feedback template name label presentation typ hasvalue position required dependitem dependvalue options",
            Module = "feedback",
            Joins = "JOIN {feedback_item} t ON t.feedback = a.id",
            Order = "t.position, t.id",
        },
        new("feedback_completed")
        {
            Columns = "feedback userid timemodified random_response anonymous_response",
            Skipped = "courseid",
            Module = "feedback",
            Joins = "JOIN {feedback_completed} t ON t.feedback = a.id",
            Replaced = [("userid", "CASE t.anonymous_response WHEN 1 THEN 0 ELSE t.userid END")],
            Person = "t.userid",
        },
        new("feedback_value")
        {
            Columns = "course_id item completed value",
            Skipped = "tmp_completed",
            Module = "feedback",
            Joins = "JOIN {feedback_completed} c ON c.feedback = a.id JOIN {feedback_value} t ON t.completed = c.id",
            Person = "c.userid",
            Order = "c.id, t.id",
        },
        new("choice")
        {
            Columns = """
                course name intro introformat publish showresults display allowupdate allowmultiple showunanswered includeinactive limitanswers timeopen timeclose
                showpreview timemodified completionsubmit showavailable
                """,
            Module = "choice",
        },
        new("choice_options")
        {
            Columns = "choiceid text maxanswers timemodified",
            Module = "choice",
            Joins = "JOIN {choice_options} t ON t.choiceid = a.id",
        },
        new("choice_answers")
        {
            Columns = "choiceid userid optionid timemodified",
            Module = "choice",
            Joins = "JOIN {choice_answers} t ON t.choiceid = a.id",
            Person = "t.userid",
        },

        // The custom certificate plug-in. Somebody can have a certificate of an activity that is gone.
        new("customcert")
        {
            Columns = "course name templateid timecreated timemodified",
            Skipped = "intro? introformat? requiredtime? verifyany? deliveryoption? emailstudents? emailteachers? emailothers? protection? language?",
            Joins = "LEFT JOIN {modules} m ON m.name = 'customcert' LEFT JOIN {course_modules} cm ON cm.module = m.id AND cm.instance = t.id",
            Extra = [("coursemoduleid", "cm.id")],
            Course = "t.course",
            IsOptional = true,
        },
        new("customcert_issues")
        {
            Columns = "userid customcertid code timecreated",
            Skipped = "emailed",
            Joins = "JOIN {customcert} a ON a.id = t.customcertid",
            Extra = [("courseid", "a.course")],
            Course = "a.course",
            Person = "t.userid",
            Order = "t.customcertid, t.id",
            IsOptional = true,
        },
        new("workshop")
        {
            Columns = """
                course name intro introformat instructauthors instructauthorsformat instructreviewers instructreviewersformat timemodified phase useexamples
                usepeerassessment useselfassessment grade gradinggrade strategy evaluation gradedecimals submissiontypetext submissiontypefile nattachments
                latesubmissions maxbytes examplesmode submissionstart submissionend assessmentstart assessmentend conclusion conclusionformat overallfeedbackmode
                overallfeedbackfiles overallfeedbackmaxbytes
                """,
            Skipped = "submissionfiletypes phaseswitchassessment overallfeedbackfiletypes",
            Module = "workshop",
        },
        new("folder")
        {
            Columns = "course name intro introformat revision timemodified display showexpanded showdownloadfolder forcedownload",
            Module = "folder",
        },
        new("lti")
        {
            Columns = """
                course name intro introformat timecreated timemodified typeid toolurl instructorchoicesendname instructorchoicesendemailaddr
                instructorchoiceacceptgrades grade launchcontainer debuglaunch showtitlelaunch showdescriptionlaunch
                """,
            Skipped = "securetoolurl instructorchoiceallowroster instructorchoiceallowsetting instructorcustomparameters icon secureicon",
            Secrets = "resourcekey password servicesalt",
            Module = "lti",
        },
        new("chat")
        {
            Columns = "course name intro introformat keepdays studentlogs chattime schedule timemodified",
            Module = "chat",
            IsOptional = true,
        },
        new("survey")
        {
            Columns = "course template days timecreated timemodified name intro introformat questions completionsubmit",
            Module = "survey",
            IsOptional = true,
        },
        new("h5pactivity")
        {
            Columns = "course name timecreated timemodified intro introformat grade displayoptions enabletracking grademethod reviewmode",
            Module = "h5pactivity",
            IsOptional = true,
        },
        new("bigbluebuttonbn")
        {
            Columns = "type course name intro introformat wait record openingtime closingtime timecreated timemodified lockedlayout? grade?",
            Skipped = """
                meetingid moderatorpass viewerpass recordallfromstart recordhidebutton welcome voicebridge presentation participants userlimit recordings_html
                recordings_deleted recordings_imported recordings_preview clienttype muteonstart disablecam disablemic disableprivatechat disablepublicchat
                disablenote hideuserlist completionattendance completionengagementchats completionengagementtalks completionengagementraisehand
                completionengagementpollvotes completionengagementemojis guestallowed mustapproveuser guestlinkuid guestpassword showpresentation?
                """,
            Module = "bigbluebuttonbn",
            IsOptional = true,
        },
    ];
}
