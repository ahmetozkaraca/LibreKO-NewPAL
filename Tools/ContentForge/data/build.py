"""Builds the original item and skill data: python Tools/ContentForge/data/build.py (from the repo root)."""

import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

import build_items  # noqa: E402
import build_skills  # noqa: E402
import monster_skills  # noqa: E402


def main():
    monster_skills.main()
    build_items.main()
    build_skills.main()


if __name__ == "__main__":
    main()
