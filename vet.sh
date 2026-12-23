#!/usr/bin/env bash
# Temporary. Lists the restored packages, known advisories and the build-time files.
set -euo pipefail
dotnet list HomelabDiagram.slnx package --include-transitive
dotnet list HomelabDiagram.slnx package --include-transitive --vulnerable
dotnet list HomelabDiagram.slnx package --include-transitive --deprecated
cd "$HOME/.nuget/packages"
echo "Build files that run code"
find . -path '*/build*' \( -name '*.props' -o -name '*.targets' \) -print0 | xargs -0 -r grep -l -E '<(Exec|UsingTask|DownloadFile)[ >]' | sort
