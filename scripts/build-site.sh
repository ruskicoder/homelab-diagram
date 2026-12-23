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
touch dist/site/.nojekyll
