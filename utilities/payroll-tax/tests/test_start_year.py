import json
import pathlib
import sys
import unittest

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parents[1]))

import build_state_recipes  # noqa: E402
import start_year  # noqa: E402


def part(recipe, name):
    return [item for step in recipe["steps"] for item in step.get(name, [])]


class StartYearTests(unittest.TestCase):
    """The change of year from 2027 to 2028, rehearsed on the federal rules."""

    def setUp(self):
        self.before, path = start_year.latest("united-states", 2028)
        self.old = json.loads(path.read_text(encoding="utf-8-sig"))
        self.new, self.empty = start_year.started(self.old, "united-states", self.before, 2028)

    def test_every_tax_is_there_with_its_own_id_and_the_new_year(self):
        old, new = part(self.old, "Rules"), part(self.new, "Rules")
        self.assertEqual([rule["TaxCode"] for rule in old], [rule["TaxCode"] for rule in new])
        self.assertFalse({rule["ItemId"] for rule in old} & {rule["ItemId"] for rule in new})
        self.assertEqual({("2028-01-01", "2028-12-31")}, {(rule["EffectiveFrom"], rule["EffectiveTo"]) for rule in new})

    def test_no_figure_or_source_of_the_old_year_is_left(self):
        for rule in part(self.new, "Rules"):
            for name in ("Rate", "WageBase", "WageThreshold", "SupplementalRate", "PaymentThreshold", "SourceId"):
                self.assertIsNone(rule.get(name))
            self.assertEqual("None", rule["Evidence"])
            self.assertTrue(all(amount is None for amount in (rule.get("Parameters") or {}).values()))
        self.assertTrue(all(not table["Rows"] for table in part(self.new, "TaxTables")))
        self.assertNotIn("2027", json.dumps(self.new))

    def test_the_rules_name_the_new_tables(self):
        tables = {table["ItemId"] for table in part(self.new, "TaxTables")}
        named = {table for rule in part(self.new, "Rules") for table in (rule.get("Tables") or {}).values()}
        self.assertTrue(named)
        self.assertEqual(tables, named)

    def test_filled_in_it_is_a_whole_recipe_again(self):
        # Made-up figures: those of the year before, three percent higher.
        def higher(amount):
            return round(amount * 1.03, 2) if isinstance(amount, (int, float)) and not isinstance(amount, bool) else amount

        for old, new in zip(part(self.old, "Rules"), part(self.new, "Rules")):
            for name, amount in old.items():
                if name in new and new[name] is None:
                    new[name] = higher(amount)
                if name == "Parameters":
                    new[name] = {key: higher(figure) for key, figure in amount.items()}
            self.assertEqual(set(old), set(new))
            self.assertFalse([name for name, amount in new.items() if amount is None])


class RealMidYearChangeTests(unittest.TestCase):
    """Ohio's withholding tables of August 1, 2026: a second version of the rules within the year."""

    def test_the_old_version_ends_the_day_before_the_new_one_starts(self):
        rules = [rule for rule in part(build_state_recipes.build("OH", 2026), "Rules") if rule["TaxCode"] == "US-OH-SIT"]
        self.assertEqual([("2026-01-01", "2026-07-31"), ("2026-08-01", "2026-12-31")], [(rule["EffectiveFrom"], rule["EffectiveTo"]) for rule in rules])
        self.assertEqual(2, len({rule["ItemId"] for rule in rules}))
        self.assertEqual(2, len({rule["SourceId"] for rule in rules}))


if __name__ == "__main__":
    unittest.main()
