#!/usr/bin/env bash
# Dev build on Linux/macOS with the .NET SDK's C# compiler (the same compiler build.ps1 uses on Windows).
#   ./build.sh <Managed dir> <BepInEx core dir>
set -euo pipefail
MANAGED="$1"; CORE="$2"
HERE="$(cd "$(dirname "$0")" && pwd)"
CSC="$(dirname "$(dirname "$(readlink -f "$(command -v dotnet)")")")/dotnet/sdk/$(dotnet --version)/Roslyn/bincore/csc.dll"
[ -f "$CSC" ] || CSC="$(find / -name csc.dll -path '*Roslyn*' 2>/dev/null | head -1)"
REFS=()
for f in "$MANAGED"/*.dll; do REFS+=("-r:$f"); done
REFS+=("-r:$CORE/BepInEx.dll" "-r:$CORE/0Harmony.dll")
mkdir -p "$HERE/bin"
dotnet "$CSC" -nologo -nostdlib -noconfig -target:library -optimize+ -deterministic -langversion:9 -nullable:disable \
  -nowarn:CS1701,CS1702 -debug:embedded -out:"$HERE/bin/HenlosMinimap.dll" "${REFS[@]}" $(find "$HERE/src" -name '*.cs')
echo "Built $HERE/bin/HenlosMinimap.dll"
