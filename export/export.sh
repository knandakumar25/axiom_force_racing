#!/bin/sh
set -eu

case "${1:-help}" in
  help|-h|--help)
    echo 'After owner authorization: docker compose run --rm export <linux|windows|web|android>'
    exit 0 ;;
  linux) target=Linux64; output=AxiomForceRacing.x86_64 ;;
  windows) target=Win64; output=AxiomForceRacing.exe ;;
  web) target=WebGL; output=site ;;
  android) target=Android; output=AxiomForceRacing.aab ;;
  ios|macos) echo 'iOS and macOS signing require a native Mac workflow.' >&2; exit 2 ;;
  *) echo 'Select one supported target: linux, windows, web, android.' >&2; exit 2 ;;
esac

if [ "$#" -ne 1 ] || [ "${GITHUB_ACTIONS:-false}" = true ]; then
  echo 'Use a local invocation with exactly one target.' >&2
  exit 2
fi

project=/workspace/DriftCircuit
if [ ! -f "$project/ProjectSettings/ProjectVersion.txt" ]; then
  echo 'Unity project not found at /workspace/DriftCircuit.' >&2
  exit 2
fi

if [ ! -f /root/.local/share/unity3d/Unity/Unity_lic.ulf ]; then
  echo 'Missing /root/.local/share/unity3d/Unity/Unity_lic.ulf. Activate your Student license into ./unity-license first.' >&2
  exit 2
fi

destination="/workspace/Builds/$1/$output"
mkdir -p "$(dirname "$destination")"
exec unity-editor -quit -batchmode -nographics \
  -projectPath "$project" \
  -buildTarget "$target" \
  -executeMethod DriftCircuit.Editor.BuildScript.PerformBuild \
  -buildOutput "$destination" \
  -logFile -
