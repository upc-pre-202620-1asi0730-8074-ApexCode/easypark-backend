#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
command -v dotnet >/dev/null || { echo 'Instala .NET 10 SDK'; exit 1; }
dotnet restore EasyPark.Platform.slnx
dotnet build EasyPark.Platform.slnx -c Release --no-restore
dotnet test EasyPark.Platform.slnx -c Release --no-build
