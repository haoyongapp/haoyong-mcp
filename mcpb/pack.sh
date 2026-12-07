#!/usr/bin/env bash
# Builds haoyong-video-<version>.mcpb: a self-contained haoyong-mcp.exe, the manifest and the icon.
# Needs the .NET 10 SDK and Python 3. Run from the repository root: bash mcpb/pack.sh
set -euo pipefail
version=$(sed -n 's/.*"version": "\([^"]*\)".*/\1/p' mcpb/manifest.json | head -1)
work=$(mktemp -d)
dotnet publish src -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true \
  -p:PublishTrimmed=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o "$work/server" -nologo -v q
cp mcpb/manifest.json mcpb/icon.png "$work/"
out="$PWD/haoyong-video-$version.mcpb"
rm -f "$out"
(cd "$work" && python -c "
import sys, zipfile
with zipfile.ZipFile(sys.argv[1], 'w', zipfile.ZIP_DEFLATED, compresslevel=9) as z:
    for p in ('manifest.json', 'icon.png', 'server/haoyong-mcp.exe'):
        z.write(p, p)
" "$out")
sha256sum "$out"
