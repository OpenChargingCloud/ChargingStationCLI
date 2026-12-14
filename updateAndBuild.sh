#!/bin/bash
#
# Pull and build the solution at its pinned submodule commits.
# Pass --remote to advance every submodule to the latest commit on its branch
# instead of checking out the pinned gitlinks.
#
# The ISO 15118 schemas are not in any of these repositories and are not
# fetched here either - that is a licence you accept yourself, once:
#
#   bash libs/WWCP_ISO15118/tools/download-schemas.sh
#
# Everything else the build needs it fetches itself: the TypeScript and SASS
# compilers the libraries pin are installed by "npm ci" on the first build, and
# the OCPP stylesheets and station frontend are built by MSBuild automatically.

set -euo pipefail

cd "$(dirname "$0")"

git pull --ff-only

if [ "${1:-}" = "--remote" ]; then
    git submodule update --init --recursive --remote
else
    git submodule update --init --recursive
fi

dotnet build ChargingStationCLI.slnx
