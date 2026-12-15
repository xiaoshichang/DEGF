"""Link common source and managed plugins into each Unity project before opening it."""
import argparse
import os
from pathlib import Path
import subprocess


ROOT = Path(__file__).resolve().parent
LINKS = {
    "DEFramework/Scripts": "DEFramework/Scripts",
    "Plugins/Shared": "Plugins",
}


def link_directory(destination: Path, source: Path) -> None:
    source = source.resolve(strict=True)
    if os.path.lexists(destination):
        if destination.exists() and destination.samefile(source):
            return
        raise FileExistsError(f"Unexpected existing path: {destination}. Expected a link to {source}.")

    relative = os.path.relpath(source, destination.parent)
    try:
        destination.symlink_to(relative, target_is_directory=True)
    except OSError as error:
        if getattr(error, "winerror", None) != 1314:
            raise
        # Windows without Developer Mode allows local directory junctions.
        subprocess.run(
            ["powershell.exe", "-NoProfile", "-Command",
             "$ErrorActionPreference='Stop'; New-Item -ItemType Junction "
             "-Path $env:DEGF_LINK -Target $env:DEGF_SOURCE | Out-Null"],
            env={**os.environ, "DEGF_LINK": str(destination), "DEGF_SOURCE": str(source)},
            check=True,
        )
    print(f"{destination} -> {source}")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("project", nargs="?", choices=("MMO", "MOBA"))
    project = parser.parse_args().project
    for name in ([project] if project else ["MMO", "MOBA"]):
        for target, source in LINKS.items():
            link_directory(ROOT / name / "Assets" / target, ROOT / "Shared" / source)


if __name__ == "__main__":
    main()
