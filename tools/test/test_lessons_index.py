"""docs/LESSONS_INDEX.md lists every lesson of docs/LESSONS.org once, by its exact title (an agent opens a lesson by title).
Run: python3 -I -m unittest discover -s tools/test -p 'test_*.py' (also the [Fact] CheckPyTests of the sim suite)."""
import collections
import os
import re
import unittest

DOCS = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "docs")


def read(name):
    with open(os.path.join(DOCS, name), encoding="utf-8") as f:
        return f.read()


class LessonsIndexTests(unittest.TestCase):
    def setUp(self):
        self.lessons = re.findall(r"^\*\* (.+?)\s*$", read("LESSONS.org").split("\n* Costi\n")[0], re.M)
        self.index = read("LESSONS_INDEX.md")
        self.listed = re.findall(r"^- \*\*(.+?)\*\*: \S", self.index, re.M)

    def test_every_lesson_is_in_the_index_once(self):
        self.assertGreater(len(self.lessons), 100)
        self.assertEqual([t for t in self.lessons if t not in self.listed], [], "lessons without a line in LESSONS_INDEX.md")
        self.assertEqual([t for t, n in collections.Counter(self.listed).items() if n > 1], [], "listed twice")

    def test_every_index_title_exists(self):
        self.assertEqual([t for t in self.listed if t not in self.lessons], [], "titles that LESSONS.org does not have")
        self.assertEqual(len(re.findall(r"^- \*\*", self.index, re.M)), len(self.listed), "a line without its rule")

    def test_the_table_links_to_sections_that_exist(self):
        # GitHub anchors: lower case, punctuation dropped, spaces to hyphens.
        anchors = {re.sub(r"[^\w\- ]", "", h.lower()).replace(" ", "-") for h in re.findall(r"^## (.+)$", self.index, re.M)}
        links = re.findall(r"\]\(#([^)]+)\)", self.index)
        self.assertGreaterEqual(len(set(links)), 16)
        self.assertEqual([a for a in links if a not in anchors], [])


if __name__ == "__main__":
    unittest.main()
