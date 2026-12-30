# Build and operate the prototype

## Prerequisites

Use Unity Hub with Unity 6000.3.10f1, Android Build Support, the matching SDK/NDK and OpenJDK. The project uses the built-in render pipeline. Open the folder containing Assets, Packages and ProjectSettings. The first import needs an internet connection for Unity packages. Allow time to resolve them and enable the Input System package if Unity prompts for a restart. Keep Android on Input System Package (New).

The manifest targets Meta XR Core 85.0.0, Unity OpenXR 1.16.1 and Unity OpenXR Meta 2.3.1. The depth adapter depends on the shader global names and conventions in that specific Core package. Review them before upgrading. Unity generates remaining project defaults and the package lock on import. Commit the lock and generated project settings after reviewing them.

## Desktop fixture

1. Select **CivilXR > Open desktop fixture**. The menu creates Assets/CivilXR/Scenes/Fixture.unity on first use. No scene YAML or binary SDK is needed in the original ZIP.
2. Use a landscape 16:9 Game window and press Play. Expect an overhead view labeled SYNTHETIC. Turn off automatic XR initialization for desktop if it was enabled. Do not use the Quest scene in desktop Play mode.
3. Use the arrow keys for speed and opacity. Space cycles views. D toggles defects only. C changes chord length. Tab selects a legend row and Enter toggles it. H hides the panel. Click the pavement to inspect a cell.

## Android scene and build

1. Use File > Build Profiles to activate Android. In Project Settings > XR Plug-in Management enable OpenXR for Android and initialize XR on startup. Select the Meta Quest feature group, Meta Quest Support, Meta Quest Session, Meta Quest Occlusion and Oculus Touch Controller Profile. Enable the Meta XR feature for Meta XR Core if offered. Use Single Pass Instanced (Multiview).
2. Select **CivilXR > Prepare Quest**. This creates Assets/CivilXR/Scenes/Quest.unity from the package rig with a transparent camera background, stage origin, passthrough underlay and depth manager. The menu sets Android ARM64, IL2CPP, Vulkan, minimum API 32, required Scene and passthrough features, and the development identifier com.civilxr.pavementinspector. If a scene already exists the menu opens it without overwriting edits.
3. Use Meta > Tools > Project Setup Tool and OpenXR Project Validation. Resolve required items for Android and check the selected Quest devices, OpenXR backend, passthrough, Scene permission, controller profile and color space. Confirm the Android manifest includes com.oculus.permission.USE_SCENE. Avoid enabling a second loader or competing depth component.
4. Select **CivilXR > Build development APK**. The output path is Builds/CivilXR-dev.apk. Build errors should be investigated in the Unity console. No signing credentials are included.
5. On a development-enabled Quest 3 connected via authorized USB, use `adb install -r Builds/CivilXR-dev.apk`. Launch it from the headset and grant spatial data access. If no depth appears, verify permissions, OpenXR session and occlusion, Vulkan and the rendered underlay. Check `adb logcat -s Unity` for diagnostics.
6. Confirm the captured grid coincides with independent physical targets at multiple viewing angles before evaluating any surface. If displaced, mirrored or unstable, stop and check the inverse projection, texture origin, stage floor and tracking.

## Repeatable development build

On a licensed Unity workstation (Linux), the optional shell wrapper runs the scene generator or build and retains editor logs in ignored Logs/. `prepare` now configures Android XR Plug-in Management, OpenXR, Meta Quest features, Single Pass Instanced rendering, Linear color space, and AndroidManifest.xml automatically; `ci` runs `prepare` and `build` in one step.

```sh
export UNITY_EDITOR=/path/to/Unity
bash scripts/build-quest.sh ci
# Or step-by-step:
bash scripts/build-quest.sh fixture
bash scripts/build-quest.sh prepare
bash scripts/build-quest.sh build
```

### Automated Quest 3 APK build (GitHub Actions)

The repository includes `.github/workflows/build-quest-apk.yml` powered by `game-ci/unity-builder@v6` (`unityci/editor:ubuntu-6000.3.10f1-android-4`). To build `CivilXR-dev.apk` in GitHub Actions without installing Unity locally:

1. Obtain a free Unity Personal license file (`Unity_lic.ulf`) via Unity Hub (**Preferences > Licenses > Add > Get a free personal license**). On Windows it is at `C:\ProgramData\Unity\Unity_lic.ulf`, on macOS at `/Library/Application Support/Unity/Unity_lic.ulf`, and on Linux at `~/.local/share/unity3d/Unity/Unity_lic.ulf`.
2. In your GitHub repository go to **Settings > Secrets and variables > Actions** and add:
   - `UNITY_LICENSE` — full XML contents of `Unity_lic.ulf` (or `UNITY_SERIAL` for a Unity Pro license)
   - `UNITY_EMAIL` — Unity account email
   - `UNITY_PASSWORD` — Unity account password
3. Open the **Actions** tab, select **Build Quest 3 APK**, and click **Run workflow** (or push a `v*` tag).
4. Download the `civilxr-quest3-apk` artifact, unzip `CivilXR-dev.apk`, and sideload it to a developer-mode Quest 3 via `adb install -r CivilXR-dev.apk` or Meta Quest Developer Hub.

This wrapper does not install Unity, activate a license, configure credentials, or use paid runners. The core checks do not certify Unity compilation. On the device, record GPU readback/fusion timings from Unity logcat; the app reports accepted depth points, duplicates, and observed readback-plus-fusion latency without logging device identity or raw scans. Check the raw-depth-to-world convention against the pinned SDK's perspective reprojection and actual physical control points in both eyes before unlocking classifications.

## Quest controls

Start facing the intended direction of travel. The origin is approximately 0.4 m behind your floor position. Use a stationary test setup in a closed, clear indoor space. Never wear a headset around vehicles, moving machinery or live road traffic. No driving is required to test the app.

| Input | Effect |
| --- | --- |
| A | Anchor and start, then freeze or resume acquisition |
| B | Combined, Ride, Panels, Drainage, Profile and Chord views |
| X | Hide or restore smooth green cells |
| Y | Clear area and reference. Press A again to align a fresh strip |
| Right stick horizontal / vertical | Adjust speed in 5 mph steps / opacity in 10% steps |
| Right stick click | Toggle dashboard |
| Right trigger | Select cell along right controller direction, or gaze if untracked |
| Left trigger | Clear a 0.4 m radius around the selected cell for rescan |
| Left grip | Check a known-level patch around the selected cell and set the local height zero |
| Left stick horizontal / click | Select legend row / toggle that color |
| Left stick up | Cycle nominal 3, 6, 10 and 16 ft chord lengths |
| Left stick down | Toggle denser sampling with 12 observations per cell instead of 6 |

Gray-only live operation is intentional until a matching independent calibration profile and in-session reference pass. A scene resolution setting cannot unlock colors. [Read the validation procedure](Validation.md). In Profile and Chord views, visible ride colors are limited to locations with offsets above the noise gate. Use the cell readout for signed geometry. White hatching in Ride view marks the wheel paths. A selected cell is highlighted white.

## Developer references

- [Meta Depth API for Unity](https://developers.meta.com/vr/documentation/unity/unity-depthapi-overview/)
- [Unity Depth API sample](https://github.com/oculus-samples/Unity-DepthAPI)
- [Meta Quest safety information](https://www.meta.com/quest/safety-center/)
