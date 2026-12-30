# Field validation and interpretation

## What to validate first

Use a controlled indoor test bay with an independently checked level reference and removable test pieces. Keep people, tools, machinery and traffic out of the scan. Treat the overlay as an experimental visualization. Do not approve pavement, direct grinding or determine vehicle operating speeds from it.

1. Keep live classification locked (no matched calibration profile). Use dense mode over a clean flat patch, inspect cells and record raw scatter, sample count, incidence and range. Check the overlay against markers with known coordinates. Repeat after changing viewpoint and restarting tracking.
2. Select the centre of the level patch and squeeze the left grip. The nominal 0.65 m square needs at least 80% coverage with eight observations per cell. The median defines a relative height zero. The 95th percentile absolute deviation must be at most 12 mm and the zero must be within 100 mm of the stage floor. These are gross rejection rules. A pass does not establish accuracy.
3. With that reference, record relative heights manually from the cell readout. Compare the same footprints against independently measured surfaces, cross slopes and steps. Include a calibrated flat plate, 3, 6, 12, 25 and 50 mm offsets, a shallow closed depression, an open channel and a grade break. These are test inputs, not promised resolution. Use representative dry materials, distances, incidence angles, lighting and multiple independent passes.
4. Quantify vertical bias, repeatability, horizontal registration error, missed narrow steps, drift, sign errors and false alarms. Check worst-case differences between pairs of points as well as individual heights. Retest in a separate holdout area. If errors are inconsistent or the test coverage is inadequate, leave the resolution setting at zero.
5. Only after validation, provision a matched local calibration profile (below). Repeat the level reference in every new area. The app uses the larger of the independently established bound, observed reference spread and local scatter. A manually entered optimistic value can give false confidence. A scene resolution value alone no longer unlocks live classifications.
6. Compare predicted motion against repeatable instrumentation in the actual vehicle, using a separate controlled procedure with no headset on the driver. Match station, speed, wheel paths, vehicle configuration, load and tire conditions. Validate against unseen runs before assigning comfort bands. A sensor that misses short defects needs a more precise profile source.

Suggested log fields are date, device, software version, test piece, station, lateral offset, range, view angle, surface, light, scan pass, reference height, estimated height, scatter, signed error, class, false positive and false negative.

## How results are calculated

- One height vote per cell per accepted acquisition. The adapter rejects repeated SDK texture identities and recently repeated sampled raw-depth fingerprints. This is not a hardware timestamp. A rolling median of up to 15 votes reduces transient noise. The scatter screen conservatively retains the maximum half within-frame range over the entire retained history as well as 2.97 times median absolute deviation. Mixed returns reset that cell completely; a cleared patch discards pending observations. Spatially correlated errors and system bias can survive averaging.
- The grid is 72 by 240 at 50 mm spacing. Samples are limited to approximately 0.6 to 3.1 m from the headset with downward direction cosine at least 0.42. A floor envelope widens with distance down the strip. Sharp, narrow or oblique features can be missed. No automatic material recognition, instrument-grade registration or absolute datum is available.
- Local offsets use a symmetric plane neighborhood. A chord reports centre height minus endpoint average, taking the larger absolute discrepancy across available longitudinal and transverse directions. Spans round to grid increments. This is a virtual chord check, not a certified physical straightedge test.
- A step candidate requires an abrupt change relative to neighboring slopes across three adjacent longitudinal profiles. A default 8 mm minimum and four times local error apply. Results do not identify actual panel boundaries with certainty.
- Priority flood uses eight neighbors. Edges and missing data are potential outlets. The blue screen uses the larger of 5 mm and four times the maximum conservative error along the selected spill path and at the cell. An incomplete scan may miss ponding. Internal drains, infiltration, rain intensity and transient runoff are not modeled. Volume is a geometric estimate over observed cells only.
- The ride simulation uses independent sprung and unsprung masses with a linear spring, damper and tire stiffness. It estimates local unweighted acceleration RMS over nine samples on each longitudinal line. Colors can trail a physical bump due to the modeled suspension. Speed changes the dynamics. Two centered paths use 1.626 m nominal track. The 2.89 m wheelbase is used for a separate geometric pitch proxy only. The simulation does not model coupled pitch, roll, seat response, tire contact patch or actual Tesla suspension behavior.
- Provisional thresholds are 0.23, 0.53 and 1.10 m/s². The ride layer requires continuous profiles and error at or below 2 mm along the modeled run. Uncertain heights break the run, and downstream warmup remains gray. This screen alone cannot establish dynamic-model precision. No IRI, ISO 2631 or regulatory compliance result is produced. Neither green nor unpainted regions prove the absence of a defect.
- Displayed ride, step and ponding flags require three fresh consistent per-cell analysis snapshots. Disagreement clears the previous color immediately, including green; invalidation clears color before the next analysis finishes. A timed-out depth stream clears the scan. A small, isolated positive obstruction candidate (above both opposing neighbors in each axis by at least the greater of 60 mm or four times local error) stays gray, not flattened to pavement. This is a synthetic-tested heuristic, not validated obstacle recognition; it can mark a genuine severe bump unknown and miss larger objects.
- Observation, analysis and display are decoupled. The target acquisition interval is 120 ms and nominal background analysis interval is 330 ms. Verify frame time, dropped frames, heat, battery usage and motion alignment on the actual device. No achieved Quest frame rate is claimed.

## Remaining engineering work

Establish a measured error model by range, material and incidence. Verify the synthetic-tested confidence screens, registration and temporal behavior on real surfaces. Add continuous drift detection against fixed controls, validated floor segmentation, down-track stitching, and independent ride-model validation. Do not send synthetic points through the live acquisition path.

## Local independent calibration profile

The Quest app writes a **local-only** `calibration-request.json` to Unity's application persistent data directory with its exact hardware/software keys and the scene's `calibrationConditionsKey`. The device key is private; do not commit or share it. The request is deliberately incomplete and cannot activate colors.

After the independently measured holdout tests above, a qualified operator may copy that request locally to `calibration-profile.json` and fill these fields with documented results:

| Field | Required evidence |
| --- | --- |
| schema, hardwareKey, softwareKey, conditionsKey | Exact request values; set a nonempty conditions key for the specific surface, lighting and acquisition setup in the scene before scanning. |
| evidenceId | Reference to the retained independent control and holdout report. |
| validUntilUtc | Expiry timestamp in ISO round-trip format, e.g. seven fractional seconds and UTC offset. |
| verticalBoundMm | Strictly positive conservative vertical error bound, including bias, repeatability and registration. No value is supplied in this repository. |
| minRangeM, maxRangeM, minDownCosine | Tested acquisition envelope (within 0.6–3.1 m and down cosine 0.42–1). All retained samples in a cell must fit it. |
| independentHoldoutPassed, registrationPassed, frameFreshnessPassed | Set true only when the respective independent device validation has actually passed. |

An incompatible, expired, absent, invalid or incomplete profile locks live colors to gray; a valid profile also needs an in-session reference. The application cannot authenticate the operator's independent report. Never use a hypothetical example or the synthetic fixture as validation. If conditions change, clear the scan and use the corresponding new verified profile. Device software/OS changes invalidate the profile.

## Independent precision instrument fallback

The standalone `InstrumentGrid` adapter accepts registered, pavement-only metric coordinates with conservative horizontal and vertical bounds from an independent instrument. It refuses observations whose horizontal error could cross a cell boundary, requires at least two independent observations per cell, retains the union of uncertainty intervals, and marks conflicting intervals unknown. It does not perform coordinate registration, assume a datum, interpolate missing data, or feed the live Quest scan. Use a fresh Survey and run Inspector on that Survey only after verifying registration and instrument evidence. This adapter has synthetic checks but no actual instrument/Quest alignment test yet.
