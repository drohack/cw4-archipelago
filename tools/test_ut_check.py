"""Tests that tools/ut_check.py leaves an Archipelago checkout as it found it.

    py -3.13 -m unittest discover -s tools -p "test_ut_check.py"

Needs neither Archipelago nor Universal Tracker: the files are placeholders in a
temporary folder.
"""
import os
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import ut_check  # noqa: E402


class TrackerInstalled(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name) / "ap"
        self.root.mkdir()
        self.installed = self.root / "custom_worlds" / "tracker.apworld"
        self.given = Path(tmp.name) / "tracker.apworld"
        self.given.write_bytes(b"given")

    def install_own(self):
        self.installed.parent.mkdir()
        self.installed.write_bytes(b"own")

    def test_a_tracker_that_was_not_there_is_removed(self):
        with ut_check.tracker_installed(self.root, self.given):
            self.assertEqual(self.installed.read_bytes(), b"given")
        self.assertFalse(self.installed.exists())

    def test_an_installed_tracker_comes_back_even_after_a_crash(self):
        self.install_own()
        with self.assertRaises(ZeroDivisionError):
            with ut_check.tracker_installed(self.root, self.given):
                self.assertEqual(self.installed.read_bytes(), b"given")
                raise ZeroDivisionError
        self.assertEqual(self.installed.read_bytes(), b"own")

    def test_the_installed_tracker_can_be_the_one_given(self):
        self.install_own()
        with ut_check.tracker_installed(self.root, self.installed):
            self.assertEqual(self.installed.read_bytes(), b"own")
        self.assertEqual(self.installed.read_bytes(), b"own")

    def test_files_ut_writes_are_put_back(self):
        host = self.root / "host.yaml"
        storage = self.root / "_persistent_storage.yaml"
        host.write_bytes(b"mine")
        with ut_check.tracker_installed(self.root, self.given):
            host.write_bytes(b"changed")
            storage.write_bytes(b"new")
        self.assertEqual(host.read_bytes(), b"mine")
        self.assertFalse(storage.exists())


if __name__ == "__main__":
    unittest.main()
