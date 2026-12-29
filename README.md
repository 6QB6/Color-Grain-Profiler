# Color Grain Profiler

This Unity project adapts the color perception experiment by Koenderink, van Doorn, Braun, and Gegenfurtner (2026) to VR. It measures each participant's threshold for a notable qualitative difference (NQD) between a reference color and a comparison color. It supports RGB and OKLCH adjustment protocols. See the Methods section on pages 4–6 and Figure 2 for the original study conditions.

## Running the experiment

1. Open `Assets/Scenes/ColorGrainExperiment.unity` in Unity **2022.3.62f3** and enter Play mode. `ColorGrainExperiment` is the first scene in the build list. The gaze task lives in `ColorGrainSearch` (see [Gaze search task](#gaze-search-task)). On the participant ID screen, F2 or the left controller's X button switches between the two.
2. For VR, check that the OpenXR runtime is active, the headset is tracked, and the controller profile supports thumbsticks and buttons. The project uses **URP 14.0.12**, **Linear Color Space**, **Input System 1.14.0**, **XR Management 4.5.1**, **OpenXR 1.14.3**, and **XR Interaction Toolkit 3.1.2**. The scene uses the Starter Assets `XR Origin (XR Rig)` and its tracking inputs. The scene disables rig locomotion, turning, teleportation, and interaction scripts.
3. On the first screen, select **RGB** or **OKLCH** with ←/→ or the right thumbstick, then press Enter or the confirm button. Enter a participant ID of 1–24 characters. Start with a letter or digit, then use letters, digits, underscores, or hyphens. IDs are saved in uppercase. Select the same protocol and re-enter the same ID in the same data mode to resume.
4. After the instructions, face forward and align the panel using the high-contrast screen. Check the distance while holding that position. Confirm when the **thin black outline appears continuous in both eyes**. The panel stays fixed at that position. The researcher can configure viewing distance, input, mosaic settings, and color calibration status and notes in the `Color Grain Experiment` component.
5. Practice adjusting and recording a response on both sides, then start the main study. Sessions contain up to 49 trials. At the end of a session, quit or start the next one. To resume an existing participant, use the settings from their original run. To collect data with different settings, use a new ID.

### Controls

| Action | Default VR controls | Unity Editor without a headset |
| --- | --- | --- |
| Enter an ID | Move the right stick left or right to select a character, Delete, or Start. Press right A to confirm. | Type the ID, use Backspace to delete, and press Enter to start. |
| Adjust the comparison color | Move the right stick left or right. | Use ←/→ or A/D. |
| Continue or record a response | Right A (`primaryButton`) | Enter |
| Report that no point was found within the gamut on this side | Reach the gamut limit, then press right B (`secondaryButton`). | Reach the gamut limit, then press G. |
| Pause or realign the panel | Left secondary button (`secondaryButton`, Y on Touch) | R or Esc |

Follow the on-screen cues. First, go past the point where the colors feel clearly different once on each side and confirm each pass. Then record the point on the indicated side. After recording, continue toward the other side from the current comparison color. The app logs contact with the gamut limit. To confirm a measurement at the limit, move inward first. If you cannot find a point within the gamut, report it at the limit. The app marks that repetition as missing and advances to the opposite side. Realign after pausing, losing headset tracking, or putting the app in the background. When changing controller bindings, update the corresponding button labels in the Inspector.

The Linux Editor and Linux standalone players always use keyboard debug mode and save to `debug`, including release builds. XR startup is skipped automatically. Windows retains the configured VR behavior.

In the Editor, the same trial flow runs with keyboard controls when headset tracking is unavailable and saves to `debug`. Enable `Force Editor Debug` to use the keyboard while a headset is connected. Development builds also support keyboard operation without a headset. On VR platforms, the main study in a regular build requires active headset tracking and an XR display.

## Paper conditions and VR implementation

| Item | Original study | VR implementation |
| --- | --- | --- |
| Viewing conditions | Dark room, calibrated MacBook Liquid Retina XDR display, binocular viewing, and a comfortable reading distance. | Seated viewing with a fixed planar panel, black surroundings, and the same colors rendered to both eyes. Default distance is 1.25 m and the panel spans 26° × 17°. Alignment allows ±5 cm in distance and up to 3° each for panel-normal and gaze offsets. |
| Stimulus | Adjustable central disk with a 5° diameter, fixed reference ring with a 10° outer diameter, and a 4 arcmin black outline. | Physical disk and ring diameters use `2d·tan(θ/2)`. The outline width is the radial difference between the disk edge and the angle 4 arcmin farther out. The geometry is independent of pixel size. |
| Mosaic | Dynamic Voronoi mosaic sampled from a distribution of natural surface colors. | A replaceable palette of 16 approximate sRGB colors. The default grid is 30 × 18, and sites move by up to ±0.25 cell widths at 0.045 Hz. Thin, antialiased dark outlines follow the tile boundaries. Each tile blends between two palette colors at 0.035 Hz, with a seeded phase offset so tiles change at different times. The animation phase carries across main trials and excludes time spent in practice or alignment. |
| Color coordinates | Comparison colors are adjusted and measured in sRGB-encoded RGB coordinates. | Reference colors, calculations, and logs use gamma-encoded sRGB [0,1]. In a Linear project, the CPU decodes IEC sRGB once and passes the values as vectors. The unlit shader writes linear output to the Unity/XR render target. Camera HDR, HDR output, post-processing, MSAA, and dynamic resolution are disabled. |
| Measurement | Adjust in both directions and go past the NQD before recording five turning points per side. Reference colors and axes are randomized across five sessions. | Alternate between the positive and negative sides. Confirm with a physical button. The default stick speed is 0.10 sRGB units per second, with a dead zone of 0.20. One practice trial records one repetition per side. A participant-specific seed shuffles the main trials, which are split into five groups of 49. |

The reference colors are the 27 points of `{0.2, 0.5, 0.8}³` and the 8 points of `{0.35, 0.65}³`. The axes are `(1,0,0)`, `(0,1,0)`, `(0,0,1)`, `(1,1,1)`, `(1,1,-1)`, `(1,-1,1)`, and `(-1,1,1)`. With unit vector `u`, the comparison color follows `c(t) = c₀ + t·u`. The app limits the scalar `t` to the intersection of the ranges permitted by all three channels. The participant sees direction cues and progress.

### OKLCH extension

The OKLCH protocol uses the same 35 sRGB reference colors. The 30 chromatic references use Hue, Chroma, Lightness, H+C, H+L, and C+L. Each of the 5 gray references uses Lightness. This gives 185 trials in four sessions of 49, 49, 49, and 38 trials.

At the reference, a hue change in radians contributes `C₀·ΔH` to local Oklab distance. A chroma or lightness change contributes `ΔC` or `ΔL`. For a combined axis, each selected component contributes `t/√2` at the reference. This matches the first-order distance contributions. The rendered color follows the resulting OKLCH trajectory and is converted to sRGB. Adjustment stops at the first detected displayable range boundary, or at the chroma or half-turn hue limit. See the conversion between polar OKLCH and Cartesian Oklab. [W3C CSS Color Module Level 4](https://www.w3.org/TR/css-color-4/#oklch)

### Measuring a subset of axes

`Settings → Axis Ids` on the `Color Grain Experiment` component selects which of the seven RGB axes are measured, and `Settings → Oklch Axis Ids` selects which of the six OKLCH axes (1 Hue, 2 Chroma, 3 Lightness, 4 H+C, 5 H+L, 6 C+L). Leave a list empty for the full study in that protocol. Axis and color IDs keep their meaning, and the trial order of the full study is unchanged. The settings are part of the saved plan, so use a new participant ID when you change them.

- RGB with one axis, for example `[7]` for `(-1,1,1)`: 35 trials in a single session of about 40 minutes.
- OKLCH with `[1]` for Hue: 30 trials in a single session. Gray references have no hue or chroma direction, so they appear only when Lightness is selected.

`direction_summary.csv` and `direction_summary.json` report the measured radii. Ellipsoids need every axis of the protocol and are reported as `insufficient_data` otherwise. In an OKLCH plan without Lightness, `ellipsoids.json` has no entries for the gray references.

Set **Mosaic Color Cycles Per Second** on the `Color Grain Experiment` component before opening a participant ID. Use `0` for fixed tile colors. The app records the color rate per run, so keep it consistent across sessions when collecting under the same conditions.

## Data storage and analysis

The Unity Console prints the absolute data path. On Windows, the default is `%USERPROFILE%\AppData\LocalLow\DefaultCompany\ColorGrainProfiler\ColorGrainExperiment`. On other platforms, use `Application.persistentDataPath/ColorGrainExperiment`.

RGB records use `study/<ID>/` or `debug/<ID>/`. OKLCH records use `oklch/study/<ID>/` or `oklch/debug/<ID>/`. In OKLCH plans, `referenceOklch` and `oklchStep` use component order `L, C, H` with hue in radians. Response events store both the comparison OKLCH values and the displayed sRGB values.

| File in the participant directory | Contents |
| --- | --- |
| `plan.json` in `study/<ID>/` or `debug/<ID>/` | Participant seed, full trial order and session split, sRGB reference colors, axes, scalar gamut bounds, visual angles, input, distance, mosaic seed, speed, and palette. |
| `runs/<runId>.json` | Per-run headset model, XR display, tracking mode, rendering resolution, Unity/URP and graphics settings, color space, input mode, mosaic color rate, and researcher-recorded color calibration status and notes. |
| `alignments/*.json` | Target distance, measured center-eye position and panel pose, panel-normal and gaze offsets, estimated thickness in pixels of the 4 arcmin outline, and visibility confirmation. |
| `trials/trial-NNN.0.json`, `trials/trial-NNN.1.json` | Alternating raw checkpoints for each trial. Use the file with the **highest `revision`** as the complete record. `events` includes the participant, session and trial IDs, reference color, axis and unit vector, side and repetition number, `t`, comparison color, UTC timestamp, gamut contact, and response validity. |
| `practice/<runId>/` | Separate raw practice logs. Once practice is complete, relaunching with the same ID takes the participant to main-study setup. |
| `direction_summary.csv` | Unity export for completed main trials with signed medians, radii, valid counts, and statuses. A median is blank if its side has fewer than five valid responses. The radius is blank when either median is unavailable. |
| `direction_summary.json`, `ellipsoids.json` | The Python analysis writes these files to the same directory. Statuses identify incomplete data, gamut censoring, and fit failures. |

The app saves checkpoints at valid turning points, gamut contacts, explicit missing responses, and pauses. Two alternating save slots and a per-participant write lock prevent duplicate counting of completed trials and confirmed responses on resume. After an abrupt exit, adjustments made since the last save are restored to the most recent checkpoint position.

Use Python 3.10 or later with NumPy. After data collection, exit Play mode or close the player and run these commands from the project root.

```powershell
python -m pip install numpy
$root = "$env:USERPROFILE\AppData\LocalLow\DefaultCompany\ColorGrainProfiler\ColorGrainExperiment"
python Analysis/fit_ellipsoids.py --participant-dir "$root\study\P001"
python Analysis/fit_ellipsoids.py --participant-dir "$root\debug\CHECK01" --allow-debug
python Analysis/fit_ellipsoids.py --participant-dir "$root\oklch\study\P001"
python Analysis/fit_ellipsoids.py --self-test
```

For each axis, the analysis calculates the signed medians `t_plus` and `t_minus` from five valid turning points per side and saves `r = (t_plus - t_minus)/2`. When all seven radii are available, it fits the minimum-volume enclosing ellipsoid of the 14 symmetric endpoints `c₀ ± r·u`. It solves a D-optimal dual problem with the center fixed at `c₀` and checks endpoint containment and the relative gap between the upper and lower volume bounds. The maximum allowed relative volume gap is `2e-6`.

`sigma_srgb_squared` stores **Σ** in `(x-c₀)ᵀΣ⁻¹(x-c₀) ≤ 1`, in squared sRGB distance units. The columns of `eigenvectors_columns` correspond to `semiaxis_lengths_srgb` in descending length order. Each result includes counts of input axes, endpoints, and valid turning points, plus a fit status. Insufficient data and failed fits use `null` for the matrix and semiaxis lengths. The analysis preserves each participant's absolute scale. A full study with no censored responses yields **2,450 valid turning points, 245 radii, and 35 ellipsoids**.

For OKLCH, the analysis builds 12 symmetric tangent endpoints from the six measured radii and fits the centered ellipsoid in Cartesian Oklab `(L, a, b)`. The matrix is `sigma_oklab_squared`. The tangent endpoints describe the local fit around the reference. The raw events contain the actual displayed colors along the adjustment paths. Gray references report their signed Lightness limits and radius in `lightness_interval`, with a null ellipsoid matrix. A full OKLCH study with no censored responses yields **1,850 valid turning points, 185 radii, 30 ellipsoids, and 5 Lightness intervals**.

## Verification

- In Unity, choose **Tools → Color Grain → Verify Protocol and Resume** to check both trial plans, session splits, single-axis plans in both protocols, axis scaling, gamut limits, resume behavior, and duplicate prevention.
- Choose **Tools → Color Grain → Verify Search Protocol** to check the gaze task schedules. See [Gaze search task](#gaze-search-task).
- The Python `--self-test` checks synthetic spheres with asymmetric medians, an anisotropic ellipsoid with known semiaxes, duplicate checkpoint slots, gamut censoring, and single-axis plans in both protocols.
- On the target headset, check outline continuity in each eye, estimated outline thickness, panel distance and visual angles, controller mappings, rendered color and luminance, and calibration status. The pixel thickness estimate uses per-eye projection and render target dimensions. Verify the effects of the lenses, foveated rendering, display, and compositor on the device.

## Gaze search task

`Assets/Scenes/ColorGrainSearch.unity` is a ten-minute visual search task for estimating the Profiler radii from eye movements. It tests one adjustment axis at a time. The default is the OKLCH Hue axis, which pairs with an OKLCH Profiler run limited to Hue (see [Settings](#settings)). The code is in `Assets/ColorGrain/Search/`.

The display is open loop. Nothing on screen reacts to gaze or to buttons while the task runs. The whole stimulus is a function of the saved schedule and the task clock, so every participant with the same schedule sees the same frames.

The participant looks at each target found and pulls a controller trigger once, without aiming. The press is only recorded (see [Found-it response](#found-it-response)).

### Stimulus

| Item | Default |
| --- | --- |
| Panel | Fixed planar panel at 1.25 m spanning 40° × 28°, black surroundings, same alignment procedure and tolerances as the Profiler. |
| Background | Uniform by default: the mean of the 16 mosaic palette colors, averaged in linear light and encoded back to sRGB. A static mosaic of the same palette can be selected instead (see [Background](#background)). |
| Discs | 60 filled discs with a 2.2° diameter and a 4 arcmin black outline on a hexagonal grid with a 4.4° pitch (rows of 9, 8, 9, 8, 9, 8, 9) and a per-run position jitter of ±0.3°. Discs are always visible. |
| Geometry | Disc positions use `d·tan(θ)` per axis from the aligned eye position. Disc shape is corrected for oblique viewing so that each disc subtends its nominal angle to within 1% anywhere on the panel. |
| Colors | Gamma-encoded sRGB, decoded once on the CPU as on the Profiler panel. Every disc shows the Profiler's comparison color at `t = m·R(c)` on the selected axis, where `c` is the current reference color, `R(c)` the reference radius for that color and `m` a signed multiple. On an OKLCH axis this is the sRGB color of `LCH(c) + m·R(c)·step`, with `R(c)` in local Oklab distance. On the Hue axis lightness and chroma stay fixed and the hue angle changes by `m·R(c)/C` radians. On an RGB axis the color is `c + m·R(c)·u` with `R(c)` in sRGB units. |
| Non-target discs | Each disc keeps a fixed multiple drawn from ±0.1, so the array is never perfectly uniform. |
| Color targets | Ramp targets by default (`Search → Target Profile`). The offset of the target disc grows at a constant rate, on the positive or the negative side, until it is 2.0 times the reference radius from the reference color (`Ramp Max Multiple`). A ramp from zero to 2.0 takes 4 s or 8 s (`Ramp Seconds`), which is 0.5 or 0.25 multiples per second. The target holds its peak for about 2 s (`Ramp Hold Seconds`) and returns over 1 s (smoothstep). With the default OKLCH radius of 0.025 the peak is 0.05 in Oklab distance. Consecutive targets use the two durations in random order, and within a color the two sides alternate for each duration. A new target starts every 1.6 to 2.4 s, so four or five are on screen most of the time. See [Target time course](#target-time-course) for the details and for the earlier step targets. |
| Size targets | About 12% of targets grow in diameter instead of changing color, with the same time course as a color target: a ramp to +15% (`Ramp Size Increment`). They measure the perceptual span that does not depend on color. They are spread evenly over the task, one in every stretch of about eight targets. Set `Size Target Fraction` to 0 to leave them out. |
| Reference colors | The 30 chromatic colors on the default Hue axis, one block of 20 s each. Gray references have no hue or chroma direction and are left out, as in the Profiler's OKLCH plan. The Lightness axis and the RGB axes use all 35 colors in blocks of 600 / 35 ≈ 17.1 s. The base color moves to the next one over the last second of a block. During that second each disc blends in sRGB from its color in this block to its color in the next. The order is a random walk with steps of at most 0.6 sRGB units. |
| Break | One planned break on the block boundary nearest 300 s. No target is on screen at the break and the task clock stops during it. |
| Start and resume | The array fades in from the alignment screen over 1 s. The task clock starts, or resumes, when the fade is complete. `frames.csv` records this as `array_visibility`. |
| Target placement | At least 6° from targets that are still on screen, never on a disc that changed in the last 6 s, and balanced over a 3 × 2 partition of the panel. |

### Target time course

`Search → Target Profile` selects how a target changes. Use one choice for every participant of a study.

- **Ramp** (default). A target starts at its disc's own offset and moves away from the reference color at a constant rate of `Ramp Max Multiple / Ramp Seconds` until it reaches its peak. It holds the peak and returns over `Fade Out Seconds`. A target lives for `Ramp Seconds + Ramp Hold Seconds + Fade Out Seconds`, which is 7 s or 11 s by default, whatever its peak. A disc starts up to 0.1 multiples away from zero, so a ramp reaches 2.0 up to 5% sooner or later than its nominal duration and holds for 1.6 to 2.4 s. Size targets grow linearly to `Ramp Size Increment`. Practice uses the same ramps. The instruction adds that colors change gradually and that the participant should not wait until sure.
- **Step**. The earlier design. A target fades in over 1 s (`Fade In Seconds`, smoothstep) to one of the `Color Multiples` (0.3, 0.5, 0.75, 1.0, 1.5 and 2.0 with both signs), holds for 8 s (`Hold Seconds`) and fades out over 1 s. A color shows every multiple once before one repeats: its first six color targets use all six multiples with alternating signs, and the next six use the other side. Size targets grow by one of the `Size Increments` (6, 10 or 15%), and practice uses the `Practice Multiples` (1.5 and 2.5). Four to six targets are on screen.

The settings of one profile do not change the schedules of the other. Step schedules are the same as before the ramp profile was added.

`plan.json` lists the time course of every target: `riseSeconds`, `holdSeconds`, `fallSeconds`, and `rampSeconds` (the nominal duration, zero for a step target). `targets_state.csv` lists what every target shows in every frame (`level`). On a display with 8 bits per channel, 1,423 ramps to 2.0 on the default Hue axis went through 32 to 118 display steps (56 on average), so one display step is at most about 0.06 multiples.

#### Gamut limits

The reference radius is never reduced to fit the gamut. Every offset stays within 95% of the gamut limit (`Gamut Fraction`) of the current color and of the neighbor a target fades into.

- **Ramp**: a ramp stops at the limit, rounded down to a thousandth of a multiple, and holds there for the rest of its life. It rises at the same rate as every other ramp of its duration. A side that cannot reach `Ramp Min Peak Multiple` (0.75) gets no targets and is listed under `exclusions` in the plan, and its targets go to the other side. If neither side of a color reaches it, the plan fails its verification and the task does not start. On the Hue axis that happens for color 7 from 0.79 upwards. Of the two sides the one that can rise further at that moment goes first, so a neighbor with a tighter limit shortens as few ramps as possible.
- **Step**: an offset beyond the limit is dropped and listed under `exclusions`. The same multiple on the other side then takes its place, so the color still shows that magnitude.

On the Hue axis with the default radius, 22 of the 30 colors reach 2.0 on both sides. The other eight lie near the gamut boundary:

| Color ID | sRGB | Ramp peak + | Ramp peak − | Largest step multiple + | − |
| --- | --- | --- | --- | --- | --- |
| 2 | (0.2, 0.2, 0.5) | 2.0 | 1.856 | 2.0 | 1.5 |
| 3 | (0.2, 0.2, 0.8) | 2.0 | 1.369 | 2.0 | 1.0 |
| 4 | (0.2, 0.5, 0.2) | 0.927 | 1.584 | 0.75 | 1.5 |
| 6 | (0.2, 0.5, 0.8) | 2.0 | 0.888 | 2.0 | 0.75 |
| 7 | (0.2, 0.8, 0.2) | none (0.453) | 0.786 | 0.3 | 0.75 |
| 8 | (0.2, 0.8, 0.5) | none (0.56) | 2.0 | 0.5 | 2.0 |
| 16 | (0.5, 0.8, 0.2) | 2.0 | 0.896 | 2.0 | 0.75 |
| 19 | (0.8, 0.2, 0.2) | 1.323 | 2.0 | 1.0 | 2.0 |

Colors 7 and 8 therefore have ramp targets on the negative side only. With step targets 333 of the 360 combinations of color, multiple and side fit.

#### Counts from actual schedules

Sixty default schedules (30 participant IDs, two runs each) were generated outside Unity. All passed the plan verification.

| | Ramp (default) | Step |
| --- | --- | --- |
| Targets in the main task | 290 (286 to 294) | 290 (286 to 296) |
| Color targets | 256 (252 to 259) | 256 (252 to 261) |
| Color targets per color | 8.5 (5 to 10), about half with each ramp duration (2 to 6) | 8.5 (6 to 11) |
| Targets on screen | 4.5 on average, four or five for 89% of the time, two to seven at the extremes | 5.0 on average, four to six |
| Color targets on screen during a change of the base color | 48% | 53% |
| Color targets still rising during such a change | 30% | 9% |
| Color ramps that reach 2.0 | 81% (4% stop between 1.5 and 2.0, 4% between 1.0 and 1.5, 11% below 1.0) | not applicable |

Without size targets the ramp profile gives 289 color targets, 9.6 per color (5 to 12).

Both default radii are placeholders until pilot data exist.

### Found-it response

On finding a target the participant looks at it and pulls the trigger of either controller once. The controller is not aimed, and the display does not react: there is no feedback and the target stays as scheduled. Each press is written to `responses.csv` with its time, the task time and the targets that were on screen, and is sent to the Companion recording as a `cgs.response` event.

The press does not say which disc it refers to. The analysis assigns it to the disc the participant was looking at around the press, so the instruction asks for the press while looking at the disc. A press with the gaze on a non-target disc counts as a false alarm.

Controller input is read once per frame, so `unix_ms` has the resolution of one frame. `input_unity_s` is the Input System's time stamp for the same press.

`Search → Response Bindings` holds the buttons, by default both triggers. With an empty list the task collects no response and the instruction tells the participant not to press anything. In keyboard debugging the space bar stands in for the trigger.

### Background

`Search → Background` selects the panel background during the task.

- **Uniform** (default): one color, the linear-light mean of the Profiler's mosaic palette.
- **Mosaic**: a static Voronoi mosaic of that palette, as on the Profiler panel but frozen. `Mosaic Grid` sets the number of cells (38 × 26, about 1° each), `Mosaic Seed` the pattern, and `Mosaic Outline Arcminutes` and `Mosaic Outline Darkness` the dark cell borders. The pattern is rendered once at start-up into a texture `Mosaic Texture Width` pixels wide, so it never moves or changes color.

The mosaic is the same for every participant and run with the same settings. Its mean is about 4% darker in linear light than the uniform color because of the cell borders. Gaze validation and alignment always use a plain background.

With the mosaic each disc sits in a different local surround, which can shift its apparent color. `background.json` therefore lists the mean color of the pattern in a ring around every disc. Use one background for all participants of a study.

The background and the response setting do not change the schedule: the same participant ID and run index give the same discs and targets either way.

### Session flow

1. Participant ID and panel alignment. Alignment shows the discs in light gray on a dark panel.
2. Gaze validation: nine dots (±16° × ±10°), 1.5 s each, with fades. With a real-time gaze source the mean error is shown and the researcher decides whether to continue or repeat.
3. Head synchronization: the participant nods and shakes the head for 5 s, which gives a signal for aligning the Neon IMU with the headset pose afterwards.
4. Practice: 60 s on four colors that can show the targets on both sides. Ramp targets are the same as in the main task. Step targets use easy multiples of 1.5 and 2.5.
5. Main task: 600 s with the planned break.
6. Validation and head synchronization again.

The pause button (left Y, or R/Esc in debug mode) and loss of headset tracking stop the task clock. The task resumes from the same moment after realignment. Each stop is logged.

### Settings

Set these on the `Color Grain Search` component before opening a participant ID.

- `Search → Axis Space` and `Search → Axis Id`: the axis of the color targets. The default is OKLCH with axis 1, Hue. OKLCH axes are 1 Hue, 2 Chroma, 3 Lightness, 4 H+C, 5 H+L and 6 C+L. RGB axes are 1–7 in the order listed above. The participant ID screen shows the selected axis.
- `Search → Color Ids`: optional subset of reference colors. Blocks stretch to fill the task. The gray references (IDs 1, 14, 27, 28 and 35) are only allowed on the Lightness axis and the RGB axes.
- `Search → Background`, `Search → Response Bindings`: see [Background](#background) and [Found-it response](#found-it-response).
- `Search → Size Target Fraction`: share of targets that change size instead of color, 0.12 by default. With 0 the instruction leaves out the sentence about larger discs.
- `Search → Target Profile`, `Ramp Seconds`, `Ramp Max Multiple`, `Ramp Hold Seconds`, `Ramp Min Peak Multiple`, `Ramp Size Increment`: see [Target time course](#target-time-course). `Ramp Seconds` takes one to eight different durations. The values 4 s, 8 s and 2 s are provisional.
- `Search → Neon Host`: IP address of the Neon Companion phone. See below.
- Reference radii: put `reference_radii.json` in `Application.persistentDataPath/ColorGrainExperiment/`. Without it every color uses `Default Oklch Reference Radius` (0.025 in Oklab distance) on an OKLCH axis and `Default Reference Radius` (0.06 in sRGB units) on an RGB axis.

```json
{ "axisSpace": "oklch", "axisId": 1, "source": "pilot medians", "radii": [0, 0.024, 0.027] }
```

`radii` must hold 35 values in color ID order (the example is shortened). `axisSpace` (`"oklch"` or `"rgb"`, `"rgb"` when absent) and `axisId` must match the settings. Radii are in the Profiler's units for that axis: local Oklab distance on OKLCH axes and sRGB units on RGB axes, which is `r` in `direction_summary.json`. Entries of colors the axis does not use are ignored, so the gray references can be 0 on the Hue axis.

To measure the matching ground truth, select **OKLCH** on the Profiler's first screen with `Settings → Oklch Axis Ids` set to `[1]`. That plan has the same 30 colors on the Hue axis in one session, and its comparison color at `t` is the color a disc shows at `m·R(c) = t`.

Each run of a participant gets the next run index, and the schedule seed is derived from the participant ID and that index. A retest therefore uses a different schedule.

### Eye tracking with Neon

The Neon Companion recording at 200 Hz is the primary gaze record. The app does not need real-time gaze.

- **Recording control, events and clock offset** need no extra package. Set `Neon Host`. The app then starts a Companion recording when the participant is opened, stops it at the end, sends events named `cgs.*` (phase start and end, each color block, break, resume, validation points, head synchronization, each found-it press), and estimates the clock offset every 15 s with the Companion time echo service. Each estimate uses the five shortest of 20 round trips. If the phone cannot be reached the task still runs. Start the recording on the phone by hand in that case.
- **Real-time gaze logging** is optional and uses the Neon XR Core package. Add `https://github.com/pupil-labs/neon-xr.git?path=/com.pupil-labs.neon-xr.core` in the Package Manager, place its `NeonXR` prefab in the scene, add a `Neon Gaze Source` component, and add `COLOR_GRAIN_NEON_XR` to **Player Settings → Scripting Define Symbols**. Samples arrive once per Unity frame and are written unfiltered to `gaze_rt.csv`. They are also used for the on-screen validation error.
- For Android builds set **Player Settings → Internet Access** to **Require**. The headset and the phone must be on the same network.

### Data

Files are written to `study/<ID>/search/<runId>/` or `debug/<ID>/search/<runId>/` next to the Profiler data.

| File | Contents |
| --- | --- |
| `plan.json` | All settings, the axis space (`axisSpace` is 0 for RGB and 1 for OKLCH, as in the Profiler plan) and axis, the 60 disc positions in degrees with their background multiples, the background kind and color, the response bindings, the reference radii with their units and source, both phases with their color blocks (reference color, OKLCH reference and step on OKLCH axes, radius and gamut interval) and every target (onset, end, disc, kind, signed multiple or size increment at its peak, rise, hold and fall times, ramp duration), exclusions, and seeds. `targetProfile` is `ramp` or `step`. `schemaVersion` is 3 since the time course is listed with each target. |
| `run.json` | Headset, refresh rate, resolution, rendering settings, gaze source, Companion address, calibration notes. |
| `frames.csv` | One row per frame from the first alignment on: clock, stage, task time, color block, transition weight, base color, radius in the units of the axis, number of targets on screen, array visibility, head pose, eye-to-panel distance. |
| `targets_state.csv` | One row per frame and target on screen with the envelope weight and `level`: the signed multiple of the target's disc in that frame for a color target, or the fractional diameter increase for a size target. |
| `responses.csv` | One row per found-it press during practice and the main task: frame, clock, the Input System time stamp, the control that was pressed, phase, task time, color block, transition weight, array visibility, and the IDs of the targets on screen (`target_ids`, joined with a vertical bar). |
| `background.json` | Only with the mosaic: grid, seed, border settings, texture size, the mean color of the pattern, and its mean color in a ring around each disc (from the outline of the largest disc to 1.1° beyond). |
| `gaze_rt.csv` | Real-time gaze samples as received, with the intersection on the panel in degrees. |
| `sync.jsonl` | Clock offset estimates (local minus Companion) with the shortest round trip. |
| `events.jsonl` | Alignments with the panel pose, markers, interruptions, and Companion replies. |
| `validation_pre.json`, `validation_post.json` | Onset and offset of each validation dot and, with real-time gaze, the mean angular error. |
| `summary.json` | Frame counts, frames longer than 12 ms during the task, gaze and clock sample counts, number of found-it presses. |

`unix_ms` columns use one clock: UTC at start-up plus a monotonic stopwatch. Lines are flushed every 5 s and synced to disk at breaks, interruptions and the end.

### Verification

- **Tools → Color Grain → Verify Search Protocol** builds schedules for several participants, runs and axes in both spaces and checks disc spacing, block timing, target separation and reuse, sign and region balance, that a color shows every step multiple before one repeats, that ramp targets rise linearly at the rate of their duration, stop at the gamut limit and use every duration equally often, that the two profiles leave each other's schedules alone, the number of targets on screen, that every color at every sampled moment stays in gamut, that plateau colors equal the Profiler's comparison color at `t = m·R`, that the same seed reproduces a schedule, that out-of-gamut offsets are excluded, that the background and response settings leave the schedule unchanged, and that the mosaic is deterministic with a mean close to the uniform background.
- The same checks run on the actual plan every time a participant is opened.

Check on the headset, because none of this can be verified in the Editor:

- [ ] No flicker or jump at target onset and offset, at base color transitions, at the break, or when the task starts.
- [ ] A ramp target grows smoothly, with no visible steps, at both ramp durations.
- [ ] A trigger pull during the task adds one row to `responses.csv` and changes nothing on screen.
- [ ] With `Background` set to Mosaic the pattern is sharp, does not shimmer with small head movements, and disc edges show no fringe against it.
- [ ] Both eyes show the same colors and the disc outlines are continuous.
- [ ] Discs near the panel edge match the color of central discs (lens periphery).
- [ ] `run.json` reports the intended refresh rate. The app records the rate and does not request one. Set 120 Hz in the headset or with `adb shell setprop debug.oculus.refreshRate 120`.
- [ ] `summary.json` reports few long frames. Per-frame logging allocates memory and has not been profiled on the device.
- [ ] Fixed foveated rendering is off in the OpenXR Meta Quest feature settings.
- [ ] `sync.jsonl` shows round trips of a few milliseconds and a stable offset.
- [ ] Measure the display latency with a photodiode once. The logs hold the time a frame was computed and not the time it was shown.

The interface uses Noto Sans KR. The license is in `Assets/ColorGrain/NotoSansKR-OFL.txt`. [Noto Sans KR OFL](https://github.com/google/fonts/blob/main/ofl/notosanskr/OFL.txt)
