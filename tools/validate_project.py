#!/usr/bin/env python3
"""Backward-compatible entry point for repository validation."""
from __future__ import annotations
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))

from tools.validators.validate import main

if __name__ == "__main__":
    sys.exit(main())
