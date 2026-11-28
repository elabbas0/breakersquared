#!/usr/bin/env bash
# Compile everything outside Unity and run the EditMode tests.
#   UNITY_EDITOR_DATA=<Unity 6000.3>/Editor/Data INPUTSYSTEM_SRC=<extracted com.unity.inputsystem> tools/checkbuild/build_all.sh
# Without the two variables only the pure assemblies + tests are built.
set -euo pipefail
cd "$(dirname "$0")"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
dotnet test Tests --nologo -v q
if [[ -n "${UNITY_EDITOR_DATA:-}" && -n "${INPUTSYSTEM_SRC:-}" ]]; then
  dotnet build Unity/Runtime.csproj --nologo -v q
  dotnet build Unity/Editor.csproj --nologo -v q
else
  echo "UNITY_EDITOR_DATA / INPUTSYSTEM_SRC not set: skipped Unity-dependent compile check."
fi
