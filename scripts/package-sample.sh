#!/usr/bin/env bash
# Zips the sample mod's Release publish folder as a player installs it: the zip holds one folder,
# xertrov.widerscreen-sample/, to drop into Fahrenheit's mods/ next to xertrov.widerscreen/ (then add the line
# `xertrov.widerscreen-sample` to mods/loadorder). The sample ships apart from the mod: package.sh stays
# Widerscreen-only, and this zip is built for a release, next to the mod's.
#   scripts/package-sample.sh <version>    (run after `dotnet build -c Release`)
# Output: artifacts/package/xertrov.widerscreen-sample.zip. Refuses a publish folder without the dll,
# manifest, deps or settings.tiers.json, or with a second copy of xertrov.widerscreen.* in it.
# The zip name and layout follow Fahrenheit's distribution guide ({MOD_ID}.zip holding {MOD_ID}/).
set -euo pipefail
version=${1:?usage: scripts/package-sample.sh <version>}
root=$(cd "$(dirname "$0")/.." && pwd)
mod=xertrov.widerscreen-sample
src="$root/artifacts/deploy/rel/mods/$mod"
for f in "$mod.dll" "$mod.manifest.json" "$mod.deps.json" "$mod.runtimeconfig.json" "$mod.pdb" "settings.tiers.json"; do
    [ -f "$src/$f" ] || { echo "package-sample: $src/$f is missing (build -c Release first)" >&2; exit 1; }
done
if [ -n "$(find "$src" -name 'xertrov.widerscreen.*' -print -quit)" ]; then
    echo "package-sample: $src holds a copy of xertrov.widerscreen: the sample's reference is compile-only" >&2
    exit 1
fi
# the SDK writes the manifest with WriteLinesToFile, which splits on ';': a semicolon in a csproj property breaks it
python3 -I -c 'import json, sys; m = json.load(open(sys.argv[1])); assert m["Id"] == sys.argv[2], m["Id"]' \
    "$src/$mod.manifest.json" "$mod" || { echo "package-sample: $mod.manifest.json is not valid JSON or has the wrong Id" >&2; exit 1; }
out="$root/artifacts/package"
mkdir -p "$out"
zip="$out/$mod.zip"
rm -f "$zip"
stage=$(mktemp -d)
trap 'rm -rf "$stage"' EXIT
cp -a "$src" "$stage/$mod"
find "$stage/$mod" -name '*.nupkg' -delete
(cd "$stage" && zip -qr "$zip" "$mod")
echo "package-sample: $zip"
unzip -l "$zip"
