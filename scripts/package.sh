#!/usr/bin/env bash
# Zips the Release publish folder as a player installs it: the zip holds one folder, xertrov.widerscreen/, to drop
# into Fahrenheit's mods/, or for the launcher's Mods > Install Mod.
#   scripts/package.sh <version>    (run after `dotnet build -c Release`)
# Output: artifacts/package/xertrov.widerscreen.zip. Refuses a publish folder that lacks a needed file.
# The zip name and layout follow Fahrenheit's distribution guide ({MOD_ID}.zip holding {MOD_ID}/).
set -euo pipefail
version=${1:?usage: scripts/package.sh <version>}
root=$(cd "$(dirname "$0")/.." && pwd)
mod=xertrov.widerscreen
src="$root/artifacts/deploy/rel/mods/$mod"
for f in "$mod.dll" "$mod.manifest.json" "$mod.deps.json" "$mod.runtimeconfig.json" "$mod.pdb" "lang/Xertrov.Widerscreen.WiderscreenModule/en-US.json"; do
    [ -f "$src/$f" ] || { echo "package: $src/$f is missing (build -c Release first)" >&2; exit 1; }
done
# the SDK writes the manifest with WriteLinesToFile, which splits on ';': a semicolon in a csproj property breaks it
python3 -I -c 'import json, sys; m = json.load(open(sys.argv[1])); assert m["Id"] == sys.argv[2], m["Id"]' \
    "$src/$mod.manifest.json" "$mod" || { echo "package: $mod.manifest.json is not valid JSON or has the wrong Id" >&2; exit 1; }
out="$root/artifacts/package"
mkdir -p "$out"
zip="$out/$mod.zip"
rm -f "$zip"
stage=$(mktemp -d)
trap 'rm -rf "$stage"' EXIT
cp -a "$src" "$stage/$mod"
# a player needs no NuGet package (the SDK packs every mod); the pdb stays for readable crash logs
find "$stage/$mod" -name '*.nupkg' -delete
cp "$root/LICENSE" "$stage/$mod/LICENSE.txt"
(cd "$stage" && zip -qr "$zip" "$mod")
echo "package: $zip"
unzip -l "$zip"
