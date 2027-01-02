#!/usr/bin/env python3
"""Checks that the report of a move from Moodle accounts for every record of the course backups (A11 in
docs/engineering/big-bets/05-training-business-and-moodle-mover.md).

It reads only the backups and the downloaded list of records, and shares no code and no table of paths with the product:
a row the product does not know of is found here too. Every element with an id has to be one of the records below, or a
part of one that is named below.

    python3 -I tests/moodle-lab/check_report.py records.csv backups/5.3/*.mbz

It ends with 0 when every record of Moodle is in the list exactly once and the list has no other.
"""

import csv
import sys
import tarfile
import xml.etree.ElementTree as ElementTree
import zipfile
from collections import Counter, defaultdict

# file name, element: the table of Moodle the element is a row of.
RECORDS = {
    ("users.xml", "user"): "user",
    ("roles.xml", "assignment"): "role_assignments",
    ("course.xml", "category"): "course_categories",
    ("course.xml", "course"): "course",
    ("module.xml", "module"): "course_modules",
    ("groups.xml", "group"): "groups",
    ("groups.xml", "group_member"): "groups_members",
    ("groups.xml", "grouping"): "groupings",
    ("enrolments.xml", "enrolment"): "user_enrolments",
    ("completion.xml", "completion"): "course_modules_completion",
    ("completion.xml", "course_completions"): "course_completions",
    ("gradebook.xml", "grade_item"): "grade_items",
    ("grades.xml", "grade_item"): "grade_items",
    ("gradebook.xml", "grade_grade"): "grade_grades",
    ("grades.xml", "grade_grade"): "grade_grades",
    ("gradebook.xml", "grade_letter"): "grade_letters",
    ("quiz.xml", "attempt"): "quiz_attempts",
    ("scorm.xml", "sco_track"): "scorm_history",
    ("assign.xml", "submission"): "assign_submission",
    ("assign.xml", "grade"): "assign_grades",
    ("feedback.xml", "completed"): "feedback_completed",
    ("choice.xml", "answer"): "choice_answers",
    ("customcert.xml", "issue"): "customcert_issues",
    ("badges.xml", "badge"): "badge",
    ("forum.xml", "discussion"): "forum_discussions",
    ("forum.xml", "post"): "forum_posts",
    ("glossary.xml", "entry"): "glossary_entries",
    ("wiki.xml", "page"): "wiki_pages",
    ("data.xml", "record"): "data_records",
    ("comments.xml", "comment"): "comments",
}

# The activities the archive keeps as they are, each once, when there is something in them to read.
ARCHIVED = {"forum", "glossary", "wiki", "data", "book", "lesson", "folder", "workshop", "lti", "chat", "survey", "h5pactivity", "bigbluebuttonbn"}

# What a record above is made of, or what makes the course itself: the course import reports those activity by activity.
PARTS = {
    "users.xml": None,
    "course.xml": None,
    "section.xml": None,
    "files.xml": None,
    "questions.xml": None,
    "scales.xml": None,
    "outcomes.xml": None,
    "inforef.xml": None,
    "calendar.xml": None,
    "blocks.xml": None,
    "block.xml": None,
    "filters.xml": None,
    "competencies.xml": None,
    "contentbank.xml": None,
    "moodle_backup.xml": None,
    "grade_history.xml": None,  # older values of grades whose last value is a record
    "roles.xml": {"role"},
    "enrolments.xml": {"enrol"},
    "module.xml": {"tag"},
    "completion.xml": {"course_completion_criteria", "course_completion_aggr_methd", "course_completion_crit_compl", "completionview"},
    "gradebook.xml": {"grade_category", "grade_setting"},
    "grades.xml": set(),
    "grading.xml": None,
    "logs.xml": None,
    "logstores.xml": None,
    "groups.xml": {"grouping_group"},
}

# The file with the settings of an activity has the name of its kind. Its people are the records above and these.
ACTIVITY_PARTS = {
    "quiz.xml": {"question_usage", "question_attempt", "step", "grade", "feedback", "section", "question_instance", "question_reference", "question_set_reference", "override"},
    "scorm.xml": {"sco", "sco_data", "seq_objective", "seq_mapinfo", "seq_ruleconds", "seq_rulecond", "seq_rolluprule", "seq_rolluprulecond"},
    "assign.xml": {"submission_onlinetext", "submission_file", "feedback_comments", "feedback_file", "feedback_editpdf", "userflag", "plugin_config", "override"},
    "feedback.xml": {"item", "value"},
    "choice.xml": {"option"},
    "customcert.xml": {"page", "element", "template"},
    "forum.xml": {"rating", "subscription", "digest", "readpost", "trackedprefs", "discussion_sub", "grade"},
    "glossary.xml": {"category", "alias", "rating", "categoryentries"},
    "wiki.xml": {"subwiki", "synonym", "link", "version", "tag"},
    "data.xml": {"field", "content", "rating", "tag"},
    "book.xml": {"chapter", "tag"},
}


def read_members(path):
    """Gives the name and the content of every XML file of a backup, without writing any of them to the disk."""
    if zipfile.is_zipfile(path):
        with zipfile.ZipFile(path) as archive:
            for info in archive.infolist():
                if info.filename.endswith(".xml"):
                    yield info.filename, archive.read(info)
    else:
        with tarfile.open(path, "r:gz") as archive:
            for member in archive:
                if member.isfile() and member.name.endswith(".xml"):
                    yield member.name.removeprefix("./"), archive.extractfile(member).read()


def read_backup(path):
    """Gives the records of a backup as (table, id), and the elements nobody knows."""
    records, unknown = [], Counter()

    for name, content in read_members(path):
        file = name.rsplit("/", 1)[-1]
        root = ElementTree.fromstring(content)
        hidden = 0

        if root.tag == "activity" and file == root[0].tag + ".xml":
            settings = root[0]
            elements = [element for element in settings.iter() if element is not settings]
            parts = ACTIVITY_PARTS.get(file)

            if settings.tag in ARCHIVED and (settings.findtext("intro", "").strip() or settings.find(".//chapter") is not None or settings.find("pages/page") is not None):
                records.append(("archive_activities", root.attrib["moduleid"]))
        else:
            elements = list(root.iter())
            parts = PARTS.get(file, set())

        for element in elements:
            if "id" not in element.attrib:
                continue

            table = RECORDS.get((file, element.tag))

            if table == "groups" and name.count("/") or table == "course_categories" and name != "course/course.xml":
                continue

            if table is None:
                # An activity whose kind the move has no reader for keeps its people in Moodle, and its course module says so.
                if parts is not None and element.tag not in parts:
                    unknown[(file, element.tag)] += 1
            elif table == "scorm_history":
                # Moodle has a row for each value a package wrote; the report has one for each person and package.
                history = (table, f"{settings.attrib['id']}-{element.findtext('userid')}")
                if history not in records:
                    records.append(history)
            elif table == "feedback_completed" and "1" in (settings.findtext("anonymous"), element.findtext("anonymous_response")):
                # The report may count an anonymous answer, and never say which one it is.
                hidden += 1
                records.append((table, f"anonymous:{root.attrib['moduleid']}:{hidden}"))
            else:
                records.append((table, element.attrib["id"]))

        if name == "course/competencies.xml":
            records += [("competency_coursecomp", element.findtext("id")) for element in root.iter("competency")]
            records += [("competency_usercompcourse", element.findtext("userid") + "-" + element.findtext("competencyid")) for element in root.iter("user_competency")]

    return records, unknown


def main(report, backups):
    expected, found, unknown = defaultdict(Counter), defaultdict(Counter), Counter()
    # Each backup has what the courses of a site share, and it is one record.
    shared = {"user", "course_categories", "badge"}

    for backup in backups:
        records, strangers = read_backup(backup)
        unknown += strangers

        for table, number in records:
            if table in shared:
                expected[table][number] = 1
            else:
                expected[table][number] += 1

    # What the run did here with the records has lines of its own, which Moodle knows nothing of.
    ours = {"course_notes", "course_published", "category_staff", "staff_site_roles", "course_gradebook", "course_grading_notes"}
    unexplained = 0

    with open(report, encoding="utf-8-sig", newline="") as file:
        for line in csv.DictReader(file):
            if line["Source kind"] in ours:
                continue

            found[line["Source kind"]][line["Source ID"]] += 1

            if line["Outcome"] in ("Not carried", "Needs a decision", "Failed") and len(line["Reason"].split()) < 3:
                unexplained += 1
                print(f"{line['Source kind']} {line['Source ID']}: {line['Outcome']} without a reason")

    wrong = unexplained

    for table in sorted(expected.keys() | found.keys()):
        in_moodle, in_report = expected[table], found[table]

        if table.startswith("competency_"):
            # Moodle gives these no number of their own, so only how many they are is compared.
            same = in_moodle.total() == in_report.total()
        else:
            same = in_moodle == in_report

        print(f"{'ok   ' if same else 'WRONG'} {table}: {in_moodle.total()} in Moodle, {in_report.total()} in the report")

        if not same:
            wrong += 1
            print("      not in the report:", sorted((in_moodle - in_report).elements())[:20])
            print("      not in Moodle:", sorted((in_report - in_moodle).elements())[:20])

    for (file, tag), count in sorted(unknown.items()):
        wrong += 1
        print(f"WRONG {file} has {count} '{tag}' that no table names")

    return 1 if wrong else 0


if __name__ == "__main__":
    if len(sys.argv) < 3:
        sys.exit(__doc__)

    sys.exit(main(sys.argv[1], sys.argv[2:]))
