#!/usr/bin/env python3
"""Build the two ReviewMemory skill ZIPs from explicit UTF-8 text allowlists."""

import argparse
from pathlib import Path
import stat
import zipfile


SKILL_FILES = (
    "SKILL.md",
    "agents/openai.yaml",
    "references/tools.md",
)
LICENSE_FILES = ("LICENSE", "NOTICE")
ZIP_TIMESTAMP = (1980, 1, 1, 0, 0, 0)
EDITIONS = {
    "review-memory": SKILL_FILES,
    "review-memory-standalone": ("SKILL.md",),
}


def read_text_file(repository_root: Path, relative: Path) -> bytes:
    path = repository_root
    for component in relative.parts:
        path /= component
        if path.is_symlink():
            raise ValueError(f"Symlinks are not allowed: {path}")
    if not path.is_file():
        raise ValueError(f"Required skill file is missing or not a regular file: {relative}")
    content = path.read_bytes()
    try:
        text = content.decode("utf-8")
    except UnicodeDecodeError as error:
        raise ValueError(f"Required skill file must be UTF-8 text: {relative}") from error
    if any(ord(character) < 32 and character not in "\t\n\r" for character in text):
        raise ValueError(f"Required skill file contains non-text control characters: {relative}")
    return content


def read_skill_files(repository_root: Path, edition: str = "review-memory") -> list[tuple[str, bytes]]:
    entries = []
    for name in EDITIONS[edition]:
        relative = Path("skills") / edition / name
        entries.append((f"{edition}/{name}", read_text_file(repository_root, relative)))
    for name in LICENSE_FILES:
        entries.append((f"{edition}/{name}", read_text_file(repository_root, Path(name))))
    return entries


def package_skill(repository_root: Path, edition: str = "review-memory") -> Path:
    entries = read_skill_files(repository_root, edition)
    output = repository_root / "out/skills" / f"{edition}.zip"
    output.parent.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(output, "w", compression=zipfile.ZIP_DEFLATED) as archive:
        for name, content in entries:
            info = zipfile.ZipInfo(name, date_time=ZIP_TIMESTAMP)
            info.create_system = 3
            info.external_attr = (stat.S_IFREG | 0o644) << 16
            info.compress_type = zipfile.ZIP_DEFLATED
            archive.writestr(info, content, compresslevel=9)
    return output


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--edition", choices=(*EDITIONS, "all"), default="all")
    parser.add_argument("--check", action="store_true", help="Validate inputs without writing a ZIP.")
    args = parser.parse_args()
    repository_root = Path(__file__).resolve().parents[1]
    editions = EDITIONS if args.edition == "all" else (args.edition,)
    try:
        for edition in editions:
            if args.check:
                read_skill_files(repository_root, edition)
                print(f"Validated {edition}.")
            else:
                print(package_skill(repository_root, edition))
    except (OSError, ValueError) as error:
        parser.exit(1, f"error: {error}\n")


if __name__ == "__main__":
    main()
