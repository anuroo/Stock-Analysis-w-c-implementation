#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

if ! command -v dotnet >/dev/null 2>&1; then
  echo "dotnet SDK not found. Install .NET 8 or newer."
  exit 1
fi

dotnet restore "$ROOT_DIR/backend/Backend.csproj"
exec dotnet run --project "$ROOT_DIR/backend/Backend.csproj" --urls http://0.0.0.0:8000
