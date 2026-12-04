#!/bin/sh
# Build the installable package: launcher + service -> dist/LightFlowSync-<version>.wgt
#
#   tv/packaging/build.sh            release build
#   REPORT_URL=http://<ip>:<port>/report tv/packaging/build.sh
#                                    development build that posts measurements there
#   PROBE=1 REPORT_URL=… tv/packaging/build.sh
#                                    the same, and it measures what each effect costs
set -eu

root=$(cd "$(dirname "$0")/../.." && pwd)
version=$(sed -n 's/.*<widget[^>]* version="\([^"]*\)".*/\1/p' "$root/tv/packaging/config.xml")

cd "$root/tv/app"
[ -d node_modules ] || npm ci --no-audit --no-fund
if [ -n "${REPORT_URL:-}" ]; then
  VITE_REPORT_URL="$REPORT_URL" VITE_PROBE="${PROBE:-}" npm run build
  network=--allow-network
  selftest=-p:SelfTest=true
  out="$root/dist/LightFlowSync-$version-dev.wgt"
else
  npm run build
  network=
  selftest=
  out="$root/dist/LightFlowSync-$version.wgt"
fi

dotnet build "$root/tv/service/Service.csproj" -c Release --nologo -v quiet $selftest

python3 "$root/tv/packaging/pack.py" \
  --service-tpk "$root/tv/service/bin/Release/tizen50/LtFlowSync-$version.tpk" \
  --web "$root/tv/app/dist" \
  --config "$root/tv/packaging/config.xml" \
  --icon "$root/tv/service/shared/res/light-flow-sync.png" \
  --licenses "$root/tv/licenses" --licenses "$root/tv/app/licenses" \
  $network --out "$out"
