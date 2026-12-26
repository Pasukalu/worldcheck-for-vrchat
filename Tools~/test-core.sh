#!/bin/sh
set -eu
cd "$(dirname "$0")/.."
root="$(pwd)"
dir="$(mktemp -d)"
trap 'rm -rf "$dir"' EXIT
if command -v dotnet >/dev/null; then
  v="$(dotnet --version | cut -d. -f1)"
  cp Editor/Model.cs Editor/Output.cs Editor/ReportJson.cs Tools~/CoreFixture.cs "$dir/"
  printf '%s\n' "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net$v.0</TargetFramework></PropertyGroup></Project>" > "$dir/Fixture.csproj"
  cd "$dir"; dotnet run --project Fixture.csproj -- "$dir/out"
elif command -v mcs >/dev/null && command -v mono >/dev/null; then
  mcs -out:"$dir/test.exe" Editor/Model.cs Editor/Output.cs Editor/ReportJson.cs Tools~/CoreFixture.cs; mono "$dir/test.exe" "$dir/out"
else
  echo 'Install .NET SDK 6+ or Mono (mcs + mono) to compile the independent core fixture.' >&2; exit 2
fi

python3 "$root/Tools~/report-smoke.py" "$dir/out"
