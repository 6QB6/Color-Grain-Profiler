# Color Grain Profiler

This Unity project adapts the color perception experiment by Koenderink, van Doorn, Braun, and Gegenfurtner (2026) to VR. It measures each participant's threshold for a notable qualitative difference (NQD) between a reference color and a comparison color. It supports RGB and OKLCH adjustment protocols. See the Methods section on pages 4–6 and Figure 2 for the original study conditions.

## Running the experiment

1. Open `Assets/Scenes/ColorGrainExperiment.unity` in Unity **2022.3.62f3** and enter Play mode. `ColorGrainExperiment` is the only scene in the build list.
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

- In Unity, choose **Tools → Color Grain → Verify Protocol and Resume** to check both trial plans, session splits, axis scaling, gamut limits, resume behavior, and duplicate prevention.
- The Python `--self-test` checks synthetic spheres with asymmetric medians, an anisotropic ellipsoid with known semiaxes, duplicate checkpoint slots, and gamut censoring.
- On the target headset, check outline continuity in each eye, estimated outline thickness, panel distance and visual angles, controller mappings, rendered color and luminance, and calibration status. The pixel thickness estimate uses per-eye projection and render target dimensions. Verify the effects of the lenses, foveated rendering, display, and compositor on the device.

The interface uses Noto Sans KR. The license is in `Assets/ColorGrain/NotoSansKR-OFL.txt`. [Noto Sans KR OFL](https://github.com/google/fonts/blob/main/ofl/notosanskr/OFL.txt)
