# Dot, publish the CivilXR source to GitHub

Extract this ZIP. It contains a Unity 6 source project for a standalone Quest 3 pavement inspection prototype. Use the directory with Assets, Packages and ProjectSettings as the Git root. Upload the extracted source, including hidden files and Unity .meta files.

1. Verify the connected GitHub account and repository. Suggested new private repository is imssnegi/civilxr-pavement-inspector. Use a different destination if Sanjay specifies one. Keep it separate from Stamper and Blackjack. Check permission before creating a public repository.
2. For a new empty repository, commit to main. If the destination already has work, compare it first and use a feature branch and pull request. Preserve existing history. Never force push.
3. Run the core checks in README.md. Confirm the preview reproduces from source and the workflow is included if GitHub grants workflow access. Keep build caches, headset scans, credentials, SDK binaries and signing keys out of Git.
4. Return the repository or pull request URL, commit ID, test results and any files skipped by the connector. Do not claim a headset build or test based on core checks alone.

## Follow-up engineering work

Open docs/Setup.md before changing packages. Run a Unity import and both scene generators. Confirm the device build, Scene permission request, passthrough, controller input, stereo registration, stage tracking and GPU readback on Quest 3. Log actual frame timings. Follow docs/Validation.md before enabling any live classifications. Preserve the gray lock. Do not invent a resolution value to produce colors.

Keep the six requested condition colors and gray for insufficient evidence. Prioritize stable spatial alignment, repeatable measurements and accurate classification over new features. Implement validated obstacle rejection, calibration persistence keyed to hardware and conditions, and a precision profiler adapter if headset measurements do not support the required tolerances. Validate the provisional ride model against real vehicle data before describing it as Model Y performance.
