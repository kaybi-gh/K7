"""Judges an Android NativeAOT tour run and writes what to fix.

Reads the result and logcat that run-aot-tour.sh wrote. Fails when the tour did not reach
AotProfileTour-done, when a Reflection_InsufficientMetadata_EdbNeeded line shows up, or on any
K7-Error line. For every missing instantiation it drafts the NativeAot.rd.xml entry to add.

Usage: python aot-check-report.py OUT_DIR [ASSEMBLIES_TXT] [SUMMARY_MD]
"""

import re
import sys
from pathlib import Path

EDB = "Reflection_InsufficientMetadata_EdbNeeded"
RD_XML = "src/Clients/MAUI/Platforms/Android/NativeAot.rd.xml"

# Namespaces whose types live in System.Private.CoreLib, whatever assembly shares the prefix.
CORELIB_NAMESPACES = {
    "System",
    "System.Collections.Generic",
    "System.Collections.ObjectModel",
    "System.Runtime.CompilerServices",
    "System.Threading",
    "System.Threading.Tasks",
}

# Assemblies whose name is not a namespace prefix of their types.
KNOWN_ASSEMBLIES = {
    "ApexCharts": "Blazor-ApexCharts",
}

LOG_LINE = re.compile(r"\s[VDIWEF]\s+(K7-[A-Za-z]+)\s*:\s?(.*)$")


def read_lines(path: Path) -> list[str]:
    if not path.exists():
        return []
    return path.read_text(encoding="utf-8", errors="replace").splitlines()


def split_args(text: str) -> list[str]:
    """Splits generic arguments at top-level commas."""
    args, depth, current = [], 0, ""
    for char in text:
        if char == "[":
            depth += 1
        elif char == "]":
            depth -= 1
        if char == "," and depth == 0:
            args.append(current.strip())
            current = ""
        else:
            current += char
    if current.strip():
        args.append(current.strip())
    return args


def parse_type(name: str) -> tuple[str, list[str], str]:
    """Returns (definition, generic arguments, array suffix) of a runtime type name."""
    suffix = ""
    while name.endswith("[]"):
        suffix += "[]"
        name = name[:-2]
    if "[" in name and name.endswith("]"):
        start = name.index("[")
        return name[:start], split_args(name[start + 1:-1]), suffix
    return name, [], suffix


def assembly_of(definition: str, assemblies: list[str]) -> str:
    namespace = definition.rsplit(".", 1)[0] if "." in definition else ""
    if namespace in CORELIB_NAMESPACES:
        return "System.Private.CoreLib"
    for prefix, assembly in KNOWN_ASSEMBLIES.items():
        if definition.startswith(prefix + "."):
            return assembly
    matches = [a for a in assemblies if definition == a or definition.startswith(a + ".")]
    if matches:
        return max(matches, key=len)
    if definition.startswith("System."):
        return "System.Private.CoreLib"
    return "CHECK-ASSEMBLY"


def to_rd_name(name: str, assemblies: list[str]) -> str:
    """Runtime form Foo`1[Bar] to the rd.xml form Foo`1[[Bar,BarAssembly]]."""
    definition, args, suffix = parse_type(name)
    if not args:
        return definition + suffix
    inner = ",".join(
        "[" + to_rd_name(arg, assemblies) + "," + assembly_of(parse_type(arg)[0], assemblies) + "]"
        for arg in args
    )
    return definition + "[" + inner + "]" + suffix


def missing_type(message: str) -> str | None:
    index = message.find(EDB)
    if index < 0:
        return None
    rest = message[index + len(EDB):].lstrip(" ,:")
    if not rest:
        return None
    # The type name has no spaces; balance the brackets to drop trailing text.
    depth, end = 0, 0
    for end, char in enumerate(rest):
        if char == "[":
            depth += 1
        elif char == "]":
            depth -= 1
        elif char in " \t'\")" and depth == 0:
            end -= 1
            break
    return rest[: end + 1].rstrip(".,;") or None


def main() -> int:
    out = Path(sys.argv[1])
    assemblies = [a.strip() for a in read_lines(Path(sys.argv[2]))] if len(sys.argv) > 2 else []
    assemblies = [a for a in assemblies if a]
    summary_path = Path(sys.argv[3]) if len(sys.argv) > 3 else None

    result = (read_lines(out / "result") or ["missing"])[0].strip()
    logs = read_lines(out / "logcat-k7.txt")

    errors: list[str] = []
    missing: dict[str, int] = {}
    markers: list[str] = []
    for line in logs:
        match = LOG_LINE.search(line)
        tag, message = (match.group(1), match.group(2)) if match else ("", line)
        if tag == "K7-Error":
            errors.append(message)
        if tag == "K7-Startup" and "AotProfileTour-" in message:
            markers.append(message.split()[0])
        name = missing_type(message)
        if name:
            missing[name] = missing.get(name, 0) + 1

    failed = result != "done" or bool(errors) or bool(missing)
    md: list[str] = ["## Android NativeAOT tour", ""]
    md.append(f"Tour: **{result}**" + ("" if result == "done" else f" (last marker: `{markers[-1] if markers else 'none'}`)"))
    md.append("")
    if (read_lines(Path(f"{out}-attempt1") / "result") or [""])[0].strip() == "emulator-lost":
        md.append("The emulator died during the first attempt; this is the second one. The first attempt's logs are in `aot-check-out-attempt1` in the logcat artifact.")
        md.append("")
    if result == "install-failed":
        md.append("The APK did not install on the emulator. See `install.txt` in the logcat artifact.")
        md.append("")
    elif result == "crashed":
        md.append("The app process died before `AotProfileTour-done`. Look for `FATAL EXCEPTION` or `crash` in `logcat-full.txt`.")
        md.append("")
    elif result == "emulator-lost":
        md.append("The emulator died during the tour, twice (adb lost the device and the logcat stops). That is the runner, not the app: re-run the job.")
        md.append("")
    elif result == "timeout" and any("TourServer-device-link" in line for line in logs) and not any("AotProfileTour-start" in line for line in logs):
        approve = (read_lines(out / "approve.txt") or ["approve-device-code.py did not run (K7_TOUR_USERNAME / K7_TOUR_PASSWORD secrets missing?)"])
        md.append("The tour account never signed in, so the tour did not start. Device code approval said:")
        md.append("")
        md.append("```text")
        md.extend(approve)
        md.append("```")
        md.append("")
    elif result == "timeout" and any("TourServer-guest-login-failed" in line for line in logs):
        md.append("Guest sign-in to the tour server failed (`TourServer-guest-login-failed`): the tour never started. Check the guest grant on the server's `/connect/token`.")
        md.append("")
    elif result == "timeout" and any("TourServer-guest-disabled" in line for line in logs):
        md.append("Guest login is off on the tour server (`TourServer-guest-disabled`): the tour never started.")
        md.append("")
    elif result == "timeout" and missing:
        md.append("The tour stopped before `AotProfileTour-done`, most likely on the missing metadata below.")
        md.append("")
    elif result == "timeout":
        md.append("The tour did not reach `AotProfileTour-done` in time. Is the server up, and did the app sign in? `screen.png` shows the last screen.")
        md.append("")

    if missing:
        md.append(f"### Missing NativeAOT metadata ({len(missing)})")
        md.append("")
        md.append(f"Add these entries to `{RD_XML}`, in the `<Assembly>` element named before each one. Check any `CHECK-ASSEMBLY` name: it is guessed from the namespace.")
        md.append("")
        by_assembly: dict[str, list[str]] = {}
        for name in sorted(missing):
            definition = parse_type(name)[0]
            by_assembly.setdefault(assembly_of(definition, assemblies), []).append(to_rd_name(name, assemblies))
        md.append("```xml")
        for assembly, names in sorted(by_assembly.items()):
            md.append(f'<Assembly Name="{assembly}">')
            for rd_name in names:
                md.append(f'  <Type Name="{rd_name}" Dynamic="Required All" />')
            md.append("</Assembly>")
        md.append("```")
        md.append("")
        md.append("As logged:")
        md.append("")
        for name, count in sorted(missing.items()):
            md.append(f"- `{name}` ({count}x)")
        md.append("")

    # Stack frames of a multi-line error are logged as K7-Error lines of their own.
    other_errors = [e for e in errors if EDB not in e and not e.lstrip().startswith(("at ", "---", "Exception_EndOfInnerExceptionStack"))]
    if other_errors:
        unique: dict[str, int] = {}
        for error in other_errors:
            key = error[:300]
            unique[key] = unique.get(key, 0) + 1
        md.append(f"### K7-Error lines ({len(other_errors)})")
        md.append("")
        md.append("```text")
        for error, count in list(unique.items())[:30]:
            md.append(error + (f"  (x{count})" if count > 1 else ""))
        md.append("```")
        md.append("")

    if not failed:
        md.append("No missing metadata and no K7-Error line.")
        md.append("")

    text = "\n".join(md)
    print(text)
    if summary_path:
        with summary_path.open("a", encoding="utf-8") as summary:
            summary.write(text + "\n")
    for name in sorted(missing):
        print(f"::error title=Missing NativeAOT metadata::{name}")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
