#!/usr/bin/env python3
"""Looks for changes in the documents the payroll tax figures were read from.

    python3 utilities/payroll-tax/watch_sources.py --state DIR [--report FILE] [--only ID ...]
    python3 utilities/payroll-tax/watch_sources.py --report FILE --publish OWNER/REPO

Fetches every address of tests/fixtures/tax/sources.json that the shipped rules name, compares it with the last version
seen and writes what changed to the report. A web page is compared by its text, a file by its SHA-256. DIR keeps the text
last seen, so a change can be shown; without it, a file is compared with the hash in the register and a web page is only
recorded. With --publish, nothing is fetched: each changed document of the report gets an issue (one, however often it runs)
and the documents that can't be read share one. So the program that reads other people's files never has the token that
writes to the repository. It never changes a figure: a person reads the document and follows docs/engineering/payroll/new-tax-year.md.
"""
import argparse
import difflib
import hashlib
import html
import json
import pathlib
import re
import subprocess
import sys
import tempfile
import time
import urllib.error
import urllib.request

ROOT = pathlib.Path(__file__).resolve().parents[2]
REGISTER = ROOT / "tests" / "fixtures" / "tax" / "sources.json"
RECIPES = ROOT / "src" / "Modules" / "CrestApps.OrchardCore.Taxation" / "Recipes"
LABEL = "payroll-tax-source"
UNREACHABLE = "Payroll tax documents that can't be read automatically"
AGENT = "payroll-tax-source-watch/1.0"
MOST_LINES = 80
MOST_BYTES = 100 * 1024 * 1024
# GitHub refuses an issue of more than 65,536 characters.
MOST_CHARACTERS = 60_000


def rules_by_source():
    found = {}
    for path in sorted(RECIPES.glob("income-tax-*.recipe.json")):
        for step in json.loads(path.read_text(encoding="utf-8-sig"))["steps"]:
            for rule in step.get("Rules", []):
                if rule.get("SourceId"):
                    found.setdefault(rule["SourceId"], set()).add(f"{rule['TaxCode']} ({path.name})")
    return found


def fetch(url):
    """The bytes of an address and whether they are a web page. Raises OSError when it can't be read."""
    request = urllib.request.Request(url, headers={"User-Agent": AGENT, "Accept": "*/*"})
    for attempt in range(3):
        try:
            with urllib.request.urlopen(request, timeout=60) as response:
                data = response.read(MOST_BYTES + 1)
                if len(data) > MOST_BYTES:
                    raise ValueError(f"the document is larger than {MOST_BYTES // 1024 // 1024} MB")
                return data, "html" in response.headers.get("Content-Type", "")
        except urllib.error.HTTPError:
            # The site answered: asking again would not change its mind.
            raise
        except OSError:
            if attempt == 2:
                raise
            time.sleep(5 * (attempt + 1))


def text_of(data, is_page):
    """The words of a document, for comparing pages and showing what changed; empty when they can't be read."""
    if is_page:
        page = data.decode("utf-8", errors="replace")
        page = re.sub(r"(?is)<(script|style|noscript|svg|nav|header|footer)\b.*?</\1>", " ", page)
        page = re.sub(r"(?is)<!--.*?-->", " ", page)
        page = re.sub(r"(?i)</?(p|div|tr|li|h\d|br|table|section)\b[^>]*>", "\n", page)
        lines = (re.sub(r"\s+", " ", line).strip() for line in html.unescape(re.sub(r"<[^>]+>", " ", page)).splitlines())
        return "\n".join(line for line in lines if line)
    if data[:5] == b"%PDF-":
        with tempfile.TemporaryDirectory() as folder:
            path = pathlib.Path(folder) / "document.pdf"
            path.write_bytes(data)
            try:
                result = subprocess.run(["pdftotext", "-layout", str(path), "-"], capture_output=True, timeout=120)
            except (OSError, subprocess.TimeoutExpired):
                return ""
            return result.stdout.decode("utf-8", errors="replace") if result.returncode == 0 else ""
    return ""


def difference(before, after):
    lines = [line for line in difflib.unified_diff(before.splitlines(), after.splitlines(), "before", "now", n=1, lineterm="")]
    if len(lines) > MOST_LINES:
        lines = lines[:MOST_LINES] + [f"... {len(lines) - MOST_LINES} more lines"]
    return "\n".join(lines)


def check(source, state, read=fetch):
    """Compares one document with the last one seen: unchanged, recorded, changed or unreachable."""
    try:
        data, is_page = read(source["url"])
    except (OSError, ValueError) as error:
        return {"id": source["id"], "status": "unreachable", "reason": f"{type(error).__name__}: {error}"[:200]}

    text = text_of(data, is_page)
    now = hashlib.sha256(text.encode() if is_page else data).hexdigest()
    seen, words = state / f"{source['id']}.json", state / f"{source['id']}.txt"
    before = json.loads(seen.read_text())["hash"] if seen.exists() else None if is_page else source.get("sha256")
    old = words.read_text(encoding="utf-8") if words.exists() else ""
    state.mkdir(parents=True, exist_ok=True)
    seen.write_text(json.dumps({"hash": now}))
    words.write_text(text, encoding="utf-8")
    if before is None:
        return {"id": source["id"], "status": "recorded"}
    if before == now:
        return {"id": source["id"], "status": "unchanged"}
    return {"id": source["id"], "status": "changed", "difference": difference(old, text) if old and text else ""}


def plain(text):
    """Text an agency's site gave, as code on one line: its Markdown, links and mentions do nothing in an issue."""
    return "`` " + re.sub(r"\s+", " ", text).replace("`", "'") + " ``"


def within(body):
    return body if len(body) <= MOST_CHARACTERS else body[:MOST_CHARACTERS] + "\n\n... (cut)"


def title_of(source):
    return f"Payroll tax document changed: {source['id']}"


def body_of(source, result, rules):
    parts = [
        f"**{source.get('agency', '')}: {source.get('title', '')}** ({source.get('edition', 'no edition')})",
        source["url"],
        "The document is not the one the shipped figures were read from. Read it, and follow `docs/engineering/payroll/new-tax-year.md` if a figure changed. No figure was changed by this check.",
        "Rules that use it:\n" + "\n".join(f"- {rule}" for rule in sorted(rules)),
    ]
    if result.get("difference"):
        # Cut before the fence is closed, so a long change can't leave it open.
        room = max(0, MOST_CHARACTERS - sum(len(part) + 2 for part in parts) - 100)
        change = re.sub(r"`{3,}", "'''", result["difference"])
        parts.append("What changed in its text:\n\n````diff\n" + (change if len(change) <= room else change[:room] + "\n... (cut)") + "\n````")
    return within("\n\n".join(parts))


def gh(*arguments, body=None):
    return subprocess.run(["gh", *arguments], input=body, capture_output=True, text=True, check=True).stdout


def publish(repository, sources, results, rules, run=gh):
    """One open issue for each changed document, and one for all that can't be read."""
    listed = json.loads(run("issue", "list", "--repo", repository, "--label", LABEL, "--state", "open", "--limit", "500", "--json", "number,title"))
    opened = {issue["title"]: issue["number"] for issue in listed}
    for result in results:
        title = title_of(sources[result["id"]])
        if result["status"] == "changed" and title not in opened:
            run("issue", "create", "--repo", repository, "--label", LABEL, "--title", title, "--body-file", "-", body=body_of(sources[result["id"]], result, rules[result["id"]]))
    failed = [result for result in results if result["status"] == "unreachable"]
    if not failed:
        return
    body = "These addresses did not answer the automated check, so a person has to open them to see whether they changed:\n\n" + "\n".join(
        f"- [{result['id']}]({sources[result['id']]['url']}): {plain(result['reason'])}" for result in failed)
    body = within(body)
    if UNREACHABLE in opened:
        run("issue", "edit", str(opened[UNREACHABLE]), "--repo", repository, "--body-file", "-", body=body)
    else:
        run("issue", "create", "--repo", repository, "--label", LABEL, "--title", UNREACHABLE, "--body-file", "-", body=body)


def main():
    parser = argparse.ArgumentParser(description="Looks for changes in the documents the payroll tax figures were read from.")
    parser.add_argument("--state", type=pathlib.Path)
    parser.add_argument("--report", type=pathlib.Path)
    parser.add_argument("--only", nargs="*", default=[])
    parser.add_argument("--publish", metavar="OWNER/REPO")
    options = parser.parse_args()
    if options.publish and not options.report:
        parser.error("--publish needs the --report of an earlier run")
    if not options.publish and not options.state:
        parser.error("--state is needed to compare the documents")
    rules = rules_by_source()
    sources = {source["id"]: source for source in json.loads(REGISTER.read_text(encoding="utf-8"))["sources"]
               if source.get("url") and source["id"] in rules and (not options.only or source["id"] in options.only)}
    if options.publish:
        results = [result for result in json.loads(options.report.read_text(encoding="utf-8")) if result["id"] in sources]
        publish(options.publish, sources, results, rules)
        return
    results = []
    for source in sources.values():
        results.append(check(source, options.state))
        print(f"{results[-1]['status']:<12}{source['id']}", flush=True)
        # Agencies' sites are small: one request a second is plenty.
        time.sleep(1)
    if options.report:
        options.report.write_text(json.dumps(results, indent=2) + "\n", encoding="utf-8")
    print({status: sum(result["status"] == status for result in results) for status in ("unchanged", "recorded", "changed", "unreachable")})


if __name__ == "__main__":
    sys.exit(main())
