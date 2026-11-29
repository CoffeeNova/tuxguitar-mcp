#!/usr/bin/env bash
# Packages a published tuxguitar-mcp build into a release archive.
#
# Usage: package.sh <mode> <rid> <version> <publish-dir> <out-dir>
#   mode         native (only the executable) or portable (every published file)
#   rid          runtime identifier such as win-x64, linux-x64, osx-arm64; the literal "portable" for portable mode
#   version      version without the leading "v", for example 1.0.7
#   publish-dir  output folder of dotnet publish
#   out-dir      folder that receives the archive (created if missing)
#
# The archive holds one top-level folder named like the archive without its extension, with the executable (or the
# published files), LICENSE, LICENSE-LGPL-3.0, LICENSE-GPL-3.0 and NOTICE.txt. Windows and portable archives are zip files, the rest
# are tar.gz so the executable bit survives. The last line printed is the archive path.
set -euo pipefail

fail() {
  echo "package.sh: $1" >&2
  exit 1
}

[ $# -eq 5 ] || fail "usage: package.sh <native|portable> <rid> <version> <publish-dir> <out-dir>"

mode=$1
rid=$2
version=$3
publish_dir=$4
out_dir=$5

case "$mode" in
  native | portable) ;;
  *) fail "mode must be native or portable, got '$mode'" ;;
esac

root=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
[ -d "$publish_dir" ] || fail "publish directory not found: $publish_dir"
publish_dir=$(cd "$publish_dir" && pwd)

license_mit="$root/LICENSE"
license_lgpl="$root/src/TuxGuitar.Gp5/LICENSE"
license_gpl="$root/packaging/LICENSE-GPL-3.0"
notice="$root/packaging/NOTICE.txt"
for file in "$license_mit" "$license_lgpl" "$license_gpl" "$notice"; do
  [ -f "$file" ] || fail "missing input file: $file"
done

name="tuxguitar-mcp-v${version}-${rid}"
stage=$(mktemp -d)
trap 'rm -rf "$stage"' EXIT
mkdir -p "$stage/$name"

if [ "$mode" = native ]; then
  case "$rid" in
    win*) exe="TuxGuitar.Mcp.exe" ;;
    *) exe="TuxGuitar.Mcp" ;;
  esac
  [ -f "$publish_dir/$exe" ] || fail "executable not found: $publish_dir/$exe"
  cp -p "$publish_dir/$exe" "$stage/$name/$exe"
  case "$rid" in
    win*) ;;
    *) chmod 755 "$stage/$name/$exe" ;;
  esac
else
  cp -R "$publish_dir"/. "$stage/$name/"
fi

cp "$license_mit" "$stage/$name/LICENSE"
cp "$license_lgpl" "$stage/$name/LICENSE-LGPL-3.0"
cp "$license_gpl" "$stage/$name/LICENSE-GPL-3.0"
cp "$notice" "$stage/$name/NOTICE.txt"

mkdir -p "$out_dir"
out_dir=$(cd "$out_dir" && pwd)

make_zip() {
  local archive="$out_dir/$name.zip"
  rm -f "$archive"
  if command -v zip > /dev/null 2>&1; then
    (cd "$stage" && zip -qr "$archive" "$name")
  elif command -v 7z > /dev/null 2>&1; then
    (cd "$stage" && 7z a -tzip -bso0 -bsp0 "$archive" "$name")
  elif command -v pwsh > /dev/null 2>&1; then
    local win_stage="$stage" win_archive="$archive"
    if command -v cygpath > /dev/null 2>&1; then
      win_stage=$(cygpath -w "$stage")
      win_archive=$(cygpath -w "$archive")
    fi
    pwsh -NoProfile -Command "Compress-Archive -Path (Join-Path '$win_stage' '$name') -DestinationPath '$win_archive'"
  else
    fail "no zip tool found (tried zip, 7z, pwsh)"
  fi
  echo "$archive"
}

make_targz() {
  local archive="$out_dir/$name.tar.gz"
  rm -f "$archive"
  COPYFILE_DISABLE=1 tar -C "$stage" -czf "$archive" "$name"
  echo "$archive"
}

case "$rid" in
  win* | portable) make_zip ;;
  *) make_targz ;;
esac
