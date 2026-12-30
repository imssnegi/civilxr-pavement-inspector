#!/usr/bin/env bash
# Use an already licensed Unity 6000.3.10f1 installation with Android modules.
# No licensing commands, paid services, or SDK credentials are embedded.
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
unity="${UNITY_EDITOR:-}"
if [[ ! -x "$unity" ]]; then
  echo "Set UNITY_EDITOR to the executable for licensed Unity 6000.3.10f1 with Android Build Support." >&2
  exit 2
fi
mkdir -p "$root/Logs"
case "${1:-}" in
  fixture)
    "$unity" -batchmode -nographics -quit -projectPath "$root" -buildTarget StandaloneLinux64 \
      -executeMethod CivilXR.Editor.ProjectTools.Demo -logFile "$root/Logs/fixture.log"
    ;;
  prepare)
    "$unity" -batchmode -nographics -quit -projectPath "$root" -buildTarget Android \
      -executeMethod CivilXR.Editor.ProjectTools.Prepare -logFile "$root/Logs/prepare-quest.log"
    ;;
  build)
    "$unity" -batchmode -nographics -quit -projectPath "$root" -buildTarget Android \
      -executeMethod CivilXR.Editor.ProjectTools.Build -logFile "$root/Logs/build-quest.log"
    [[ -s "$root/Builds/CivilXR-dev.apk" ]] || { echo "No APK produced." >&2; exit 1; }
    echo "APK built at Builds/CivilXR-dev.apk. Headset testing and calibration still required."
    ;;
  ci)
    "$unity" -batchmode -nographics -quit -projectPath "$root" -buildTarget Android \
      -executeMethod CivilXR.Editor.ProjectTools.BuildCI -logFile "$root/Logs/build-quest.log"
    [[ -s "$root/Builds/CivilXR-dev.apk" ]] || { echo "No APK produced." >&2; exit 1; }
    echo "APK built at Builds/CivilXR-dev.apk. Headset testing and calibration still required."
    ;;
  *)
    echo "Usage: UNITY_EDITOR=/path/to/Unity bash scripts/build-quest.sh fixture|prepare|build|ci" >&2; exit 2
    ;;
esac
