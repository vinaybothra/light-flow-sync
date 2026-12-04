#!/bin/sh
# Build the installable package: launcher + service -> dist/LightFlowSync-<version>.wgt
#
#   tv/packaging/build.sh            release build
#   REPORT_URL=http://<ip>:<port>/report tv/packaging/build.sh
#                                    development build that posts measurements there
#   PROBE=1 REPORT_URL=… tv/packaging/build.sh
#                                    the same, and it measures what each effect costs
#
# The version is VERSION at the repository root. It is written into the launcher's
# config.xml, the service's tizen-manifest.xml and tv/app/package.json, stamped on the
# service assemblies and the launcher, and checked again by pack.py. A development
# build shows it with "-dev" (for example 0.2.0-dev) and is named ...-dev.wgt; it keeps
# the same app id, so it installs over a release build.
set -eu

root=$(cd "$(dirname "$0")/../.." && pwd)
version=$(tr -d ' \t\r\n' < "$root/VERSION")
if [ -z "$version" ]; then
  echo "build.sh: VERSION is empty" >&2
  exit 1
fi
# Tizen package versions are numbers: x.y.z
if ! printf '%s\n' "$version" | grep -Eq '^[0-9]+\.[0-9]+\.[0-9]+$'; then
  echo "build.sh: VERSION must look like 1.2.3, not '$version'" >&2
  exit 1
fi

# Keep the three manifests on VERSION (a no-op unless VERSION changed).
set_version() { # file sed-expression
  sed "$2" "$1" > "$1.tmp" && if cmp -s "$1" "$1.tmp"; then rm "$1.tmp"; else mv "$1.tmp" "$1"; echo "build.sh: $1 set to $version"; fi
}
set_version "$root/tv/packaging/config.xml" "/<widget /s/ version=\"[^\"]*\"/ version=\"$version\"/"
set_version "$root/tv/service/tizen-manifest.xml" "/<manifest /s/ version=\"[^\"]*\"/ version=\"$version\"/"
set_version "$root/tv/app/package.json" "1,/\"version\":/s/\"version\": *\"[^\"]*\"/\"version\": \"$version\"/"

if [ -n "${REPORT_URL:-}" ]; then
  release=
  app_version="$version-dev"
  out="$root/dist/LightFlowSync-$version-dev.wgt"
else
  release=1
  app_version="$version"
  out="$root/dist/LightFlowSync-$version.wgt"
fi

cd "$root/tv/app"
if [ -n "$release" ]; then
  # Exactly the locked dependencies, and nothing from a developer's environment:
  # no VITE_* variables and no tv/app/.env* files (vite.config.ts ignores them).
  npm ci --no-audit --no-fund
  for name in $(env | sed -n 's/^\(VITE_[A-Za-z0-9_]*\)=.*/\1/p'); do unset "$name"; done
  rm -rf dist
  APP_RELEASE=1 APP_VERSION="$app_version" npm run build -- --mode production
else
  [ -d node_modules ] || npm ci --no-audit --no-fund
  rm -rf dist
  VITE_REPORT_URL="$REPORT_URL" VITE_PROBE="${PROBE:-}" APP_VERSION="$app_version" npm run build
fi

# A clean service output, so no file from an earlier build or name is packaged.
rm -rf "$root/tv/service/bin/Release/tizen50"
if [ -n "$release" ]; then
  # Restore exactly what tv/service/packages.lock.json pins.
  dotnet build "$root/tv/service/Service.csproj" -c Release --nologo -v quiet -p:Version="$app_version" -p:RestoreLockedMode=true
else
  dotnet build "$root/tv/service/Service.csproj" -c Release --nologo -v quiet -p:Version="$app_version" -p:SelfTest=true
fi

set -- \
  --service-tpk "$root/tv/service/bin/Release/tizen50/LtFlowSync-$version.tpk" \
  --web "$root/tv/app/dist" \
  --config "$root/tv/packaging/config.xml" \
  --icon "$root/tv/service/shared/res/light-flow-sync.png" \
  --licenses "$root/tv/licenses" --licenses "$root/tv/app/licenses" \
  --project-license "$root/LICENSE" \
  --lockfile "$root/tv/app/package-lock.json" \
  --package-json "$root/tv/app/package.json" \
  --version "$version" --app-version "$app_version" \
  --out "$out"
if [ -n "$release" ]; then
  python3 "$root/tv/packaging/pack.py" "$@"
else
  python3 "$root/tv/packaging/pack.py" "$@" --report-url "$REPORT_URL"
fi
