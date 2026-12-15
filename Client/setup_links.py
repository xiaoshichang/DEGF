"""Link DEGF source into each Unity project before opening it."""
import argparse
import os
from pathlib import Path
import subprocess


ROOT = Path(__file__).resolve().parent
SCRIPTS = Path("DEFramework/Scripts")


def remove_legacy_plugin_link(assets: Path) -> None:
    """Retire only the old DEGF plugin link, never a project's own plugin folder."""
    link = assets / "Plugins" / "Shared"
    if not os.path.lexists(link):
        return
    try:
        target = os.readlink(link)
    except OSError:
        return  # An ordinary directory belongs to this project.
    if os.name == "nt" and target.startswith("\\\\?\\"):
        target = target[4:]
    if Path(os.path.abspath(link.parent / target)) != ROOT / "Shared" / "Plugins":
        return
    if os.name == "nt":
        link.rmdir()  # Directory junction or directory symlink, without recursion.
    else:
        link.unlink()
    print(f"Removed obsolete plugin link: {link}")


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
        assets = ROOT / name / "Assets"
        remove_legacy_plugin_link(assets)
        link_directory(assets / SCRIPTS, ROOT / "Shared" / SCRIPTS)


if __name__ == "__main__":
    main()
