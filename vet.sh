#!/usr/bin/env bash
# Temporary. Lists the lock files and the build-time files of the restored packages.
set -euo pipefail
W=$PWD
mkdir -p vet
find . -name packages.lock.json -not -path './vet/*' -exec cp --parents {} vet/ \;
cd "$HOME/.nuget/packages"
find . -path '*/build*' \( -name '*.props' -o -name '*.targets' \) | sort > "$W/vet/build-files.txt"
xargs -r grep -l -E '<(Exec|UsingTask|DownloadFile)[ >]' < "$W/vet/build-files.txt" > "$W/vet/run-code.txt" || true
echo "Packages with build files"
cut -d/ -f2 "$W/vet/build-files.txt" | sort | uniq -c
echo "Build files that run code"
cat "$W/vet/run-code.txt"
echo "Install scripts and analyzers"
find . \( -name '*.ps1' -o -path '*/analyzers/*.dll' \) | cut -d/ -f2 | sort | uniq -c
