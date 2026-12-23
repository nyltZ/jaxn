#!/bin/sh
set -e
cd "$(dirname "$0")/TidalMobile"
out=$(mktemp -d)
dotnet publish -c Release -o "$out"
rm -rf ../../Resources/TidalHeX
cp -R "$out/wwwroot" ../../Resources/TidalHeX
rm -rf "$out"
