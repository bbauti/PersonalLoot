#!/bin/bash
# Builds dist/PersonalLoot-<version>.zip, to import in a mod manager or upload to Thunderstore.
# Thunderstore needs full addresses: the links and pictures of the page point to the tag v<version> on GitHub.
set -euo pipefail
cd "$(dirname "$0")/.."
version=$(sed -n 's/.*"version_number": "\(.*\)".*/\1/p' manifest.json)
repo=$(sed -n 's#.*"website_url": "https://github.com/\(.*\)".*#\1#p' manifest.json)
[ -n "$repo" ] || { echo "manifest.json has no GitHub address in website_url"; exit 1; }
grep -q "Version = \"$version\"" src/Plugin.cs && grep -q "<Version>$version<" PersonalLoot.csproj || { echo "The version differs between manifest.json, Plugin.cs and the project"; exit 1; }
dotnet build PersonalLoot.csproj -c Release -v q
mkdir -p dist
for page in README.md README.es.md; do
  sed "s#](docs/images/#](https://raw.githubusercontent.com/$repo/v$version/docs/images/#g; s#](\([^):]*\))#](https://github.com/$repo/blob/v$version/\1)#g" "$page" > "obj/$page"
done
zip="dist/PersonalLoot-$version.zip"
rm -f "$zip"
zip -jq "$zip" manifest.json obj/README.md obj/README.es.md CHANGELOG.md LICENSE assets/icon.png bin/Release/netstandard2.1/PersonalLoot.dll
unzip -l "$zip"
