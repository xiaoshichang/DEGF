from pathlib import Path
import sys

DEMO = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(DEMO.parent / "Engine" / "Scripts"))
from degf_cluster import main


if __name__ == "__main__":
    raise SystemExit(main(DEMO, stop=False))
