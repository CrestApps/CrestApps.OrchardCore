import json
import pathlib
import sys
import tempfile
import unittest

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parents[1]))

import watch_sources  # noqa: E402

SOURCE = {"id": "us-xx-guide", "agency": "Agency", "title": "Guide", "edition": "2027", "url": "https://example.com/guide"}


class WatchSourcesTests(unittest.TestCase):
    def setUp(self):
        self.folder = tempfile.TemporaryDirectory()
        self.state = pathlib.Path(self.folder.name) / "state"
        self.issues = []

    def tearDown(self):
        self.folder.cleanup()

    def check(self, page):
        def read(url):
            if isinstance(page, Exception):
                raise page
            return page.encode(), True
        return watch_sources.check(SOURCE, self.state, read)

    def gh(self, *arguments, body=None):
        if arguments[1] == "list":
            return json.dumps(self.issues)
        if arguments[1] == "create":
            self.issues.append({"number": len(self.issues) + 1, "title": arguments[arguments.index("--title") + 1], "body": body})
        else:
            self.issues[int(arguments[2]) - 1]["body"] = body
        return ""

    def publish(self, result):
        watch_sources.publish("owner/repo", {SOURCE["id"]: SOURCE}, [result], {SOURCE["id"]: {"US-XX-SIT (income-tax-us-xx-2027.recipe.json)"}}, self.gh)

    def test_a_changed_document_opens_one_issue_not_two(self):
        self.assertEqual("recorded", self.check("<p>Rate 4%</p>")["status"])
        self.assertEqual("unchanged", self.check("<script>token = 2</script><p>Rate   4%</p>")["status"])
        changed = self.check("<p>Rate 5%</p>")
        self.assertEqual("changed", changed["status"])
        self.publish(changed)
        self.publish(changed)
        self.assertEqual(1, len(self.issues))
        self.assertIn("-Rate 4%", self.issues[0]["body"])
        self.assertIn("+Rate 5%", self.issues[0]["body"])
        self.assertIn("US-XX-SIT", self.issues[0]["body"])

    def test_a_moved_page_is_reported_and_keeps_what_was_seen(self):
        self.check("<p>Rate 4%</p>")
        gone = self.check(OSError("404 Not Found"))
        self.assertEqual("unreachable", gone["status"])
        self.publish(gone)
        self.publish(gone)
        self.assertEqual([watch_sources.UNREACHABLE], [issue["title"] for issue in self.issues])
        self.assertEqual("unchanged", self.check("<p>Rate 4%</p>")["status"])

    def test_what_a_site_says_is_never_markdown_in_an_issue(self):
        self.publish(self.check(OSError("[free](https://bad.example) `` @someone\n# Title")))
        body = self.issues[0]["body"]
        self.assertIn("`` OSError: [free](https://bad.example) '' @someone # Title ``", body)
        self.assertNotIn("\n# Title", body)

    def test_a_long_change_fits_in_an_issue_with_its_fence_closed(self):
        self.check("<p>Rate 4%</p>")
        self.publish(self.check("<p>" + "x" * 200_000 + " ```` </p>"))
        body = self.issues[0]["body"]
        self.assertLess(len(body), 65_536)
        self.assertTrue(body.endswith("\n````"))
        self.assertEqual(2, body.count("````"))

    def test_a_file_is_compared_with_the_register_the_first_time(self):
        source = {**SOURCE, "sha256": "0" * 64}
        self.assertEqual("changed", watch_sources.check(source, self.state, lambda url: (b"%PDF-1.7 new", False))["status"])


if __name__ == "__main__":
    unittest.main()
