#!/usr/bin/env python3
"""Decides whether a PR needs the Android NativeAOT tour.

The tour runs when the PR can change what goes into the APK:
- a file under a client path (client code, K7.Shared, the SDK pins, the check itself);
- in Directory.Packages.props, a version change of a package the app can load: one a client
  project references (src/Clients/MAUI and every project it references), or one no project
  references at all (a transitive pin, CentralPackageTransitivePinningEnabled), or any change
  outside the PackageVersion items (properties, global references).

A bump of a package only server or test projects reference skips the tour. The known gap: such a
package that the app also gets transitively, through another package, is pinned for the app too.

Usage: aot-check-scope.py BASE_REF HEAD_REF [GITHUB_OUTPUT] [GITHUB_STEP_SUMMARY]
Writes run=true|false to GITHUB_OUTPUT and the reason to the summary and stdout.
"""

from __future__ import annotations

import re
import subprocess
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

CLIENT_ROOT = Path("src/Clients/MAUI/K7.Clients.MAUI.csproj")
PACKAGES_FILE = "Directory.Packages.props"

# Any change under these paths can change the APK or the check itself.
CLIENT_PATHS = (
    "src/Clients/",
    "src/Shared/K7.Shared/",
    "tools/android/",
    ".github/workflows/android-aot-check.yml",
    "global.json",
    "Directory.Build.props",
    "Directory.Build.targets",
)

DISPLAY: set[str] = set()

PACKAGE_ITEM = re.compile(r'<(PackageReference|GlobalPackageReference)\s+(?:Include|Update)="([^"]+)"', re.IGNORECASE)
PROJECT_ITEM = re.compile(r'<ProjectReference\s+Include="([^"]+)"', re.IGNORECASE)


def git(*args: str) -> str:
    return subprocess.run(["git", *args], check=True, capture_output=True, text=True).stdout


def show(ref: str, path: str) -> str:
    try:
        return git("show", f"{ref}:{path}")
    except subprocess.CalledProcessError:
        return ""


def local_name(tag: str) -> str:
    return tag.rsplit("}", 1)[-1]


def parse_packages(text: str) -> tuple[dict[str, str], str]:
    """Returns {package: version} and a fingerprint of everything else in the file."""
    if not text.strip():
        return {}, ""
    root = ET.fromstring(text)
    packages: dict[str, str] = {}
    rest: list[str] = []
    for element in root.iter():
        name = local_name(element.tag)
        if name == "PackageVersion" and element.get("Include"):
            condition = element.get("Condition", "")
            key = element.get("Include", "").lower() + (f"|{condition}" if condition else "")
            packages[key] = element.get("Version", "")
            DISPLAY.add(element.get("Include", "") + (f"|{condition}" if condition else ""))
        elif name not in ("Project", "ItemGroup", "PropertyGroup", "PackageVersion"):
            rest.append(f"{name}|{sorted(element.attrib.items())}|{(element.text or '').strip()}")
        elif name in ("ItemGroup", "PropertyGroup") and element.get("Condition"):
            rest.append(f"{name}|{element.get('Condition')}")
    return packages, "\n".join(rest)


def project_closure(root: Path) -> list[Path]:
    seen: list[Path] = []
    pending = [root.resolve()]
    while pending:
        project = pending.pop()
        if project in seen or not project.is_file():
            continue
        seen.append(project)
        for include in PROJECT_ITEM.findall(project.read_text(encoding="utf-8-sig")):
            pending.append((project.parent / include.replace("\\", "/")).resolve())
    return seen


def references(paths: list[Path]) -> set[str]:
    names: set[str] = set()
    for path in paths:
        if path.is_file():
            names.update(name.lower() for _, name in PACKAGE_ITEM.findall(path.read_text(encoding="utf-8-sig")))
    return names


def build_files(projects: list[Path]) -> list[Path]:
    """Directory.Build.props / .targets files that apply to these projects."""
    repo = Path.cwd().resolve()
    files: set[Path] = set()
    for project in projects:
        folder = project.parent
        while True:
            for name in ("Directory.Build.props", "Directory.Build.targets"):
                if (folder / name).is_file():
                    files.add(folder / name)
            if folder == repo or folder.parent == folder:
                break
            folder = folder.parent
    return sorted(files)


def decide(base: str, head: str) -> tuple[bool, list[str]]:
    changed = [line for line in git("diff", "--name-only", f"{base}...{head}").splitlines() if line]
    client_files = [path for path in changed if path.startswith(CLIENT_PATHS)]
    if client_files:
        shown = ", ".join(f"`{path}`" for path in client_files[:5]) + (" ..." if len(client_files) > 5 else "")
        return True, [f"The PR changes client files: {shown}."]
    if PACKAGES_FILE not in changed:
        return False, ["The PR changes no client file and no package version."]

    merge_base = git("merge-base", base, head).strip()
    before, before_rest = parse_packages(show(merge_base, PACKAGES_FILE))
    after, after_rest = parse_packages(show(head, PACKAGES_FILE))
    if before_rest != after_rest:
        return True, [f"`{PACKAGES_FILE}` changes more than package versions (properties or global references)."]

    display = {key.lower(): key.split("|", 1)[0] for key in DISPLAY}
    bumped = sorted(key for key in set(before) | set(after) if before.get(key) != after.get(key))
    if not bumped:
        return False, [f"`{PACKAGES_FILE}` changes no package version."]

    projects = project_closure(CLIENT_ROOT)
    client_refs = references(projects + build_files(projects))
    all_projects = [path.resolve() for path in Path("src").rglob("*.csproj")] + [path.resolve() for path in Path("tests").rglob("*.csproj")]
    any_refs = references(all_projects + build_files(all_projects))

    reasons: list[str] = []
    run = False
    for key in bumped:
        name = key.split("|", 1)[0]
        shown = display.get(key, name)
        change = f"`{shown}` {before.get(key) or '(new)'} -> {after.get(key) or '(removed)'}"
        if name in client_refs:
            run = True
            reasons.append(f"{change}: referenced by a client project.")
        elif name not in any_refs:
            run = True
            reasons.append(f"{change}: a transitive pin (no project references it), it may reach the app.")
        else:
            reasons.append(f"{change}: only server or test projects reference it.")
    return run, reasons


def main() -> int:
    base, head = sys.argv[1], sys.argv[2]
    output = Path(sys.argv[3]) if len(sys.argv) > 3 and sys.argv[3] else None
    summary = Path(sys.argv[4]) if len(sys.argv) > 4 and sys.argv[4] else None

    run, reasons = decide(base, head)
    lines = ["## Android NativeAOT tour scope", "", "Tour: **" + ("runs" if run else "skipped") + "**", ""]
    lines += [f"- {reason}" for reason in reasons]
    text = "\n".join(lines) + "\n"
    print(text)
    if output:
        with output.open("a", encoding="utf-8") as handle:
            handle.write(f"run={'true' if run else 'false'}\n")
    if summary:
        with summary.open("a", encoding="utf-8") as handle:
            handle.write(text)
    return 0


if __name__ == "__main__":
    sys.exit(main())
