"""Build Handle With Care and make the release zip: python tools/pack.py

The version comes from [BepInPlugin] in Plugin.cs. An existing or signed zip is never overwritten:
the signature covers exactly that file.
"""
import re
import subprocess
import sys
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SRC = ROOT / "src/LFPoke"
DLL = SRC / "bin/Release/netstandard2.1/HandleWithCare.dll"
VERSIONS = SRC / "game-versions.txt"
FOLDER = "BepInEx/plugins/HandleWithCare/"

version = re.search(r'\[BepInPlugin\("[^"]+", "[^"]+", "([^"]+)"\)\]', (SRC / "Plugin.cs").read_text(encoding="utf-8-sig")).group(1)
if f"<Version>{version}</Version>" not in (SRC / "LFPoke.csproj").read_text(encoding="utf-8-sig"):
    sys.exit(f"The version in LFPoke.csproj is not {version}")
target = ROOT / f"dist/LethalFantasy-HandleWithCare-{version}.zip"
if target.exists() or target.with_name(target.name + ".sig").exists():
    sys.exit(f"{target} (or its .sig) exists already: raise the version, or delete an unsigned one yourself")
# the build leaves these out without a word when they are not there (they are not in git)
need = [VERSIONS] + [ROOT / f"assets/fours/hwc_{n}.bundle" for n in ("fours", "cradle", "tiny")]
missing = [str(f) for f in need if not f.exists()]
if missing:
    sys.exit(f"Missing: {missing}")

subprocess.run(["dotnet", "build", str(SRC / "LFPoke.csproj"), "-c", "Release", "--no-incremental"], check=True)
target.parent.mkdir(exist_ok=True)
with zipfile.ZipFile(target, "x", zipfile.ZIP_DEFLATED) as z:
    for f in (DLL, VERSIONS):
        z.write(f, FOLDER + f.name)
print(target)
