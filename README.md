# CivilXR Pavement Inspector

**Quest 3 research prototype • Unity 6 • local processing**

Inspect a short pavement strip for ride roughness, transverse steps and potential ponding. The test fixture is ready to explore. The headset integration requires a Unity build, device testing and independent field calibration.

**Start here**  ·  [Dot handoff](DOT_HANDOFF.md)  ·  [Unity and Quest setup](docs/Setup.md)  ·  [Measurement validation](docs/Validation.md)

## Try it without Unity

Extract the archive and open [docs/Preview.html](docs/Preview.html) in a browser. GitHub's source viewer displays HTML as text. Use the local file for interaction. Change the speed from 5 to 50 mph, compare layers, hide individual colors or select a point on the 39.4 ft synthetic strip. All ten speed cases come from the same C# analyzer as the Unity prototype. The page requires no network connection.

![Synthetic test strip at 25 mph with ride, step and ponding overlays](docs/Preview.png)

| Color | Condition | Interpretation |
| --- | --- | --- |
| 🟢 Green | Smooth ride | Lowest modeled ride response |
| 🟡 Yellow | Minor vibration | First response band |
| 🟠 Orange | Noticeable bump | Second response band |
| 🔴 Red | Significant ride discomfort | Highest modeled response |
| 🟣 Purple | Abrupt panel elevation mismatch | Candidate transverse step |
| 🔵 Blue | Potential water ponding | Depression above depth threshold |
| Gray | Insufficient confidence | Unknown, uncalibrated or insufficient profile support |

Purple has priority over blue. Hatching preserves a second condition. Use Ride view to isolate the underlying response. No samples means no painted cell. Green cannot certify pavement acceptance.

## Reproduce the checks

Install .NET SDK 8. From the project root run the following commands.

```sh
dotnet run -c Release --project Tests/CoreChecks.csproj -- docs/Preview.html
git diff --exit-code -- docs/Preview.html
```

The first command compiles the standalone C# core, runs the checks and regenerates the offline preview. Omit the final two arguments to run only checks. Run the Git command after committing or cloning. The included GitHub Actions workflow repeats both steps. The desktop timings exclude Unity, GPU readback and rendering.

## What is implemented

- A Unity editor tool generates a desktop fixture scene and a separate Android scene with an OVR camera rig, passthrough underlay and EnvironmentDepthManager.
- Quest adapter reads the left-eye depth texture and matching projection matrix, unprojects points on the GPU and transfers them asynchronously to a stage-aligned grid. No RGB camera recording or application-level cloud processing.
- Distinct-depth-content screening, conservative median height fusion, repeatability screening, flat reference check, local slope and offset estimates, two-axis chord comparisons, transverse step candidates, priority-flood ponding, speed-sensitive quarter-car response and left/right track summaries.
- A world-space overlay, controller selection, visibility filters, configurable opacity, scan pause, patch rescan, dense sampling, reset and tracking-loss handling.
- Core checks exercise synthetic geometry, grade, channels, missing observations, flat reference, speed dependence, calibration matching, retained measurement uncertainty, color stability, repeated/ambiguous observations and independent instrument fallback.

## Scope and status

This is a source handoff. No APK or vendor SDK binaries are included. The C# core and browser preview were exercised off-device. Unity import, shader compilation, Android build, input, tracking, passthrough, timing and accuracy remain unverified. The source has a batch build wrapper for a licensed Unity installation and continues to preserve the gray lock. The generic suspension is a research approximation. It has no measured Tesla parameters or validated comfort thresholds.

Live classification starts locked to gray. A repeatable surface can still be biased. A private, matching independent calibration profile and in-session reference are now required; a scene resolution value alone cannot unlock colors. A headset may never meet the ride classifier's 2 mm screen. Use the fixture to review color behavior while the sensor is being evaluated.

The grid covers a fixed 3.6 × 12 m strip. It does not stitch a tunnel survey, identify material types, compensate continuous tracking drift or guarantee exclusion of people, equipment, walls or curbs. The floor envelope, neighborhood rejection and isolated raised-object screen are conservative geometric filters, not validated semantic obstacle rejection. See the validation notes for further limits.

## Repository map

| Path | Purpose |
| --- | --- |
| Assets/CivilXR/Core | Standalone elevation, fusion, calibration, roughness and drainage calculations |
| Assets/CivilXR/Resources | Compute kernel and stereo overlay shader |
| Assets/CivilXR/Editor | Scene generation and development build menu |
| Assets/CivilXR | Headset acquisition, controls, tile rendering and dashboard |
| Packages and ProjectSettings | Pinned dependencies and Unity editor version |
| Tests | Executable .NET checks and preview generator |
| docs | Offline demo, setup instructions and test plan |

Third-party packages are resolved by Unity under their respective terms. This project is independent of Tesla and Meta. No public distribution license is selected.
