"""Verify the distributable's contents, reproducibility, and input boundaries."""

import os
from pathlib import Path
import stat
import sys
import tempfile
import unittest
import zipfile


sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "scripts"))
from package_skill import package_skill


class PackageSkillTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.addCleanup(self.temporary.cleanup)
        self.root = Path(self.temporary.name)
        self.skill = self.root / "skills/review-memory"
        self.contents = {
            "SKILL.md": "---\nname: review-memory\ndescription: Review with history.\n---\n",
            "agents/openai.yaml": 'interface:\n  display_name: "ReviewMemory"\n',
            "references/tools.md": "# Tools\n\nRead prior review discussions.\n",
        }
        for name in ("LICENSE", "NOTICE"):
            (self.root / name).write_text(f"{name}\n", encoding="utf-8")
        standalone = self.root / "skills/review-memory-standalone/SKILL.md"
        standalone.parent.mkdir(parents=True)
        standalone.write_text("---\nname: review-memory-standalone\ndescription: Review with GitHub history.\n---\n", encoding="utf-8")
        for name, text in self.contents.items():
            path = self.skill / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text(text, encoding="utf-8")

    def test_archive_contains_only_approved_files_and_license(self):
        for name in (".env", "runtime.py", "nested/SKILL.md"):
            path = self.skill / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text("This unapproved file must not be packaged.\n", encoding="utf-8")

        output = package_skill(self.root)

        self.assertEqual(self.root / "out/skills/review-memory.zip", output)
        with zipfile.ZipFile(output) as archive:
            self.assertIsNone(archive.testzip())
            self.assertEqual(
                ["review-memory/SKILL.md", "review-memory/agents/openai.yaml",
                 "review-memory/references/tools.md", "review-memory/LICENSE", "review-memory/NOTICE"],
                archive.namelist(),
            )
            for info in archive.infolist():
                self.assertEqual((1980, 1, 1, 0, 0, 0), info.date_time)
                self.assertEqual(stat.S_IFREG | 0o644, info.external_attr >> 16)
                self.assertEqual(3, info.create_system)
                name = info.filename.removeprefix("review-memory/")
                expected = self.contents[name] if name in self.contents else (self.root / name).read_text(encoding="utf-8")
                self.assertEqual(expected, archive.read(info).decode("utf-8"))

    def test_archive_is_repeatable_despite_source_metadata_changes(self):
        first = package_skill(self.root).read_bytes()
        for name in self.contents:
            path = self.skill / name
            os.utime(path, (1_700_000_000, 1_700_000_000))
            path.chmod(0o755)

        self.assertEqual(first, package_skill(self.root).read_bytes())

    def test_missing_required_file_fails_before_creating_archive(self):
        for name, text in self.contents.items():
            with self.subTest(name=name):
                path = self.skill / name
                path.unlink()
                with self.assertRaisesRegex(ValueError, "Required skill file"):
                    package_skill(self.root)
                self.assertFalse((self.root / "out/skills/review-memory.zip").exists())
                path.write_text(text, encoding="utf-8")

    def test_required_file_symlink_is_rejected(self):
        target = self.root / "outside.md"
        target.write_text("This external file must not be packaged.\n", encoding="utf-8")
        path = self.skill / "SKILL.md"
        path.unlink()
        path.symlink_to(target)

        with self.assertRaisesRegex(ValueError, "Symlinks are not allowed"):
            package_skill(self.root)

    def test_required_directory_symlink_is_rejected(self):
        target = self.root / "outside-references"
        (self.skill / "references").rename(target)
        (self.skill / "references").symlink_to(target, target_is_directory=True)

        with self.assertRaisesRegex(ValueError, "Symlinks are not allowed"):
            package_skill(self.root)

    def test_standalone_contains_no_server_configuration_or_unapproved_files(self):
        standalone = self.root / "skills/review-memory-standalone"
        (standalone / ".env").write_text("secret", encoding="utf-8")
        output = package_skill(self.root, "review-memory-standalone")
        self.assertEqual(self.root / "out/skills/review-memory-standalone.zip", output)
        with zipfile.ZipFile(output) as archive:
            self.assertIsNone(archive.testzip())
            self.assertEqual([
                "review-memory-standalone/SKILL.md",
                "review-memory-standalone/LICENSE",
                "review-memory-standalone/NOTICE",
            ], archive.namelist())
            for name in ("LICENSE", "NOTICE"):
                self.assertEqual((self.root / name).read_bytes(),
                                 archive.read(f"review-memory-standalone/{name}"))

    def test_standalone_is_reproducible(self):
        first = package_skill(self.root, "review-memory-standalone").read_bytes()
        self.assertEqual(first, package_skill(self.root, "review-memory-standalone").read_bytes())

    def test_missing_license_blocks_packaging(self):
        (self.root / "LICENSE").unlink()
        for edition in ("review-memory", "review-memory-standalone"):
            with self.subTest(edition=edition):
                with self.assertRaisesRegex(ValueError, "Required skill file"):
                    package_skill(self.root, edition)

    def test_standalone_symlink_is_rejected(self):
        path = self.root / "skills/review-memory-standalone/SKILL.md"
        path.unlink()
        path.symlink_to(self.skill / "SKILL.md")
        with self.assertRaisesRegex(ValueError, "Symlinks are not allowed"):
            package_skill(self.root, "review-memory-standalone")


if __name__ == "__main__":
    unittest.main()
