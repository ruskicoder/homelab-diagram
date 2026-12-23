#!/usr/bin/env bash
# Builds the editor as a static site in dist/site. Run "dotnet restore" first.
# Usage: scripts/build-site.sh [base-path]     default /homelab-diagram/
set -euo pipefail
cd "$(dirname "$0")/.."
BASE=${1:-/homelab-diagram/}
VERSION=${VERSION:-1.0.0}
[[ $BASE == / || $BASE == /*/ ]] || { echo "the base path must start and end with /, not '$BASE'" >&2; exit 1; }
rm -rf dist
dotnet publish src/HomelabDiagram.App -c Release -o dist/publish --no-restore --nologo \
  -p:Version="$VERSION" -p:InformationalVersion="$VERSION+$(git rev-parse --short HEAD)" \
  -p:IncludeSourceRevisionInInformationalVersion=false
mv dist/publish/wwwroot dist/site
rm -rf dist/publish
sed -i -E "s|<base href=\"[^\"]*\" ?/?>|<base href=\"$BASE\" />|" dist/site/index.html
grep -q "<base href=\"$BASE\" />" dist/site/index.html || { echo "base href not set" >&2; exit 1; }
rm -f dist/site/index.html.br dist/site/index.html.gz   # compressed before the base path was set
cp dist/site/index.html dist/site/404.html
cp LICENSE dist/site/LICENSE.txt
# the notices of what the site ships: .NET and YamlDotNet
cp notices/LICENSE-dotnet.txt notices/LICENSE-YamlDotNet.txt dist/site/
# the runtime pack's own list of third-party parts, when the restore brought the pack
third=$(find "${NUGET_PACKAGES:-$HOME/.nuget/packages}" -ipath '*microsoft.netcore.app.runtime*browser-wasm*' \
  -iname 'THIRD-PARTY-NOTICES.TXT' -print -quit 2>/dev/null || true)
if [[ -n $third ]]; then cp "$third" dist/site/THIRD-PARTY-NOTICES.txt; echo "third-party notices from $third"
else echo "no runtime pack notices found"; fi
touch dist/site/.nojekyll
