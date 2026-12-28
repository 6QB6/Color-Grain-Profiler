"""Analyze RGB or OKLCH adjustments and fit centered minimum-volume ellipsoids."""

import argparse
import itertools
import json
import math
import os
from pathlib import Path
import statistics
import tempfile

import numpy as np


AXES = ((1, 0, 0), (0, 1, 0), (0, 0, 1), (1, 1, 1),
        (1, 1, -1), (1, -1, 1), (-1, 1, 1))
OKLCH_AXES = (*AXES[:3], (1, 1, 0), (1, 0, 1), (0, 1, 1))
OKLCH_NAMES = ("Hue", "Chroma", "Lightness", "H+C", "H+L", "C+L")
COLORS = list(itertools.product((.2, .5, .8), repeat=3))
COLORS += list(itertools.product((.35, .65), repeat=3))
REPEATS = 5
CERTIFICATE_TOLERANCE = 1e-6


def require(condition, message):
    if not condition:
        raise ValueError(message)


def vector(value):
    return np.array([value["x"], value["y"], value["z"]], dtype=float)


def json_vector(values):
    return dict(zip(("x", "y", "z"), map(float, values)))


def read_json(path):
    return json.loads(path.read_text(encoding="utf-8"))


def write_json(path, result):
    with tempfile.NamedTemporaryFile(
        mode="w", encoding="utf-8", dir=path.parent, delete=False, suffix=".tmp"
    ) as temporary:
        temp_path = Path(temporary.name)
        try:
            json.dump(result, temporary, ensure_ascii=False, indent=2, allow_nan=False)
            temporary.write("\n")
            temporary.flush()
            os.fsync(temporary.fileno())
        except BaseException:
            temporary.close()
            temp_path.unlink()
            raise
    try:
        temp_path.replace(path)
    finally:
        temp_path.unlink(missing_ok=True)


def srgb_to_oklch(rgb):
    rgb = np.asarray(rgb)
    linear = np.where(rgb <= .04045, rgb / 12.92, ((rgb + .055) / 1.055) ** 2.4)
    if rgb[0] == rgb[1] == rgb[2]:
        return np.array([np.cbrt(linear[0]), 0, 0])
    lms = np.cbrt(np.array([
        [.4122214708, .5363325363, .0514459929],
        [.2119034982, .6806995451, .1073969566],
        [.0883024619, .2817188376, .6299787005],
    ]) @ linear)
    lightness, a, b = np.array([
        [.2104542553, .7936177850, -.0040720468],
        [1.9779984951, -2.4285922050, .4505937099],
        [.0259040371, .7827717662, -.8086757660],
    ]) @ lms
    return np.array([lightness, math.hypot(a, b), math.atan2(b, a)])


def oklch_to_srgb(lch):
    lightness, chroma, hue = lch
    lab = [lightness, chroma * math.cos(hue), chroma * math.sin(hue)]
    lms = (np.array([
        [1, .3963377774, .2158037573],
        [1, -.1055613458, -.0638541728],
        [1, -.0894841775, -1.2914855480],
    ]) @ lab) ** 3
    linear = np.array([
        [4.0767416621, -3.3077115913, .2309699292],
        [-1.2684380046, 2.6097574011, -.3413193965],
        [-.0041960863, -.7034186147, 1.7076147010],
    ]) @ lms
    return np.where(linear <= .0031308, 12.92 * linear,
                    1.055 * np.maximum(linear, 0) ** (1 / 2.4) - .055)


def hue_center(color_id):
    return np.array([.60, .10, srgb_to_oklch(COLORS[color_id - 1])[2]])


def expected_pairs(oklch, hue_only=False):
    for color_id, (r, g, b) in enumerate(COLORS, 1):
        if hue_only:
            if not r == g == b:
                yield color_id, 1
            continue
        axes = (3,) if oklch and r == g == b else range(1, (len(OKLCH_AXES) if oklch else len(AXES)) + 1)
        for axis in axes:
            yield color_id, axis


def comparison_srgb(trial, t, oklch):
    reference = vector(trial["referenceSrgb"])
    if t == 0:
        return reference
    if oklch:
        return oklch_to_srgb(vector(trial["referenceOklch"]) + t * vector(trial["oklchStep"]))
    return reference + t * vector(trial["unitAxis"])


def validate_plan(plan):
    space = plan.get("axisSpace", 0)
    oklch = space == 1
    bcc = plan["schemaVersion"] == 4
    hue_only = bcc or plan["schemaVersion"] == 3
    if bcc:
        require(plan.get("searchMultiplier") == 1 and plan.get("searchGamutFraction") == .95,
                "Unexpected pilot search settings.")
    size = 10 if hue_only else 49
    require(space in (0, 1) and plan["schemaVersion"] in ((2, 3, 4) if oklch else (1,))
            and plan["repeatsPerSide"] == REPEATS
            and plan["trialsPerSession"] == size, "Unsupported protocol.")
    expected = set(expected_pairs(oklch, hue_only))
    require(len(plan["trials"]) == len(expected), f"Plan must contain exactly {len(expected)} trials.")
    for index, trial in enumerate(plan["trials"]):
        color_id, axis_id = trial["colorId"], trial["axisId"]
        require((color_id, axis_id) in expected, "Repeated or unknown color/axis pair.")
        expected.remove((color_id, axis_id))
        require(trial["trialId"] == index + 1 and trial["sessionId"] == index // size + 1,
                "Trial or session index does not match the persisted order.")
        reference = vector(trial["referenceSrgb"])
        axis = vector(trial["axis"])
        unit = vector(trial["unitAxis"])
        target = oklch_to_srgb(hue_center(color_id)) if hue_only and not bcc else COLORS[color_id - 1]
        require(np.allclose(reference, target, atol=1e-6 if hue_only else 2e-7, rtol=0)
                and trial.get("axisSpace", 0) == space
                and np.array_equal(axis, (OKLCH_AXES if oklch else AXES)[axis_id - 1])
                and np.allclose(unit, axis / np.linalg.norm(axis), atol=2e-7, rtol=0),
                "Unexpected reference center or direction axis.")
        if oklch:
            center = vector(trial["referenceOklch"])
            step = vector(trial["oklchStep"])
            require(trial["axisName"] == OKLCH_NAMES[axis_id - 1]
                    and np.allclose(center, hue_center(color_id) if hue_only and not bcc else srgb_to_oklch(reference), atol=1e-6, rtol=0)
                    and np.allclose([step[2] * center[1], step[1], step[0]], unit, atol=3e-7, rtol=0)
                    and (center[1] > 0 or step[2] == 0),
                    "Unexpected OKLCH center or tangent scaling.")
            require(trial["tMin"] < 0 < trial["tMax"], "Expected two-sided OKLCH adjustment.")
            if bcc:
                require(np.allclose([trial["tMin"], trial["tMax"]],
                                    [hue_limit(center, side) for side in (-1, 1)], atol=1e-5, rtol=0),
                        "Unexpected BCC hue limits.")
            if hue_only and not bcc:
                require(np.allclose([trial["tMin"], trial["tMax"]], np.array([-1, 1]) * math.pi * .1,
                                    atol=1e-6, rtol=0), "Expected a full hue circle.")
            for t in (trial["tMin"], trial["tMax"]):
                rgb = comparison_srgb(trial, t, True)
                require(np.all((rgb >= -1e-5) & (rgb <= 1 + 1e-5))
                        and (center + t * step)[1] >= -1e-7 and abs(t * step[2]) <= math.pi + 1e-6,
                        "Invalid OKLCH adjustment limit.")
            continue
        nonzero = axis != 0
        ends = np.stack((-reference[nonzero] / unit[nonzero], (1 - reference[nonzero]) / unit[nonzero]))
        require(np.allclose([trial["tMin"], trial["tMax"]],
                            [ends.min(axis=0).max(), ends.max(axis=0).min()], atol=5e-7, rtol=0),
                "Invalid scalar gamut interval.")


def latest_checkpoint(folder, plan, trial):
    available = []
    for slot in range(2):
        path = folder / "trials" / f"trial-{trial['trialId']:03d}.{slot}.json"
        if not path.is_file():
            continue
        data = read_json(path)
        recorded = data["trial"]
        # Legacy RGB checkpoints predate the extra axis fields.
        rgb_fields = ("trialId", "sessionId", "colorId", "axisId", "referenceSrgb", "axis", "unitAxis", "tMin", "tMax")
        matches = recorded == trial if plan.get("axisSpace", 0) == 1 else (
            recorded.get("axisSpace", 0) == 0 and all(recorded[key] == trial[key] for key in rgb_fields))
        require(data["revision"] > 0 and data["revision"] % 2 == slot
                and data["participantId"] == plan["participantId"] and data["dataMode"] == plan["dataMode"]
                and matches and data["repeatsPerSide"] == REPEATS,
                f"Checkpoint does not match plan or slot: {path.name}")
        available.append(data)
    return max(available, key=lambda data: data["revision"], default=None)


def summarize_trial(plan, trial, checkpoint):
    samples = {1: [], -1: []}
    stage = 0
    boundaries = set()
    oklch = plan.get("axisSpace", 0) == 1
    if oklch:
        center, step = vector(trial["referenceOklch"]), vector(trial["oklchStep"])
    for event in checkpoint["events"] if checkpoint else ():
        t, side, kind = event["t"], event["side"], event["eventType"]
        preflight = stage < 2
        expected_side = 1 if stage % 2 == 0 else -1
        boundary = t == trial["tMax"] or t == trial["tMin"]
        require(stage < 2 + 2 * REPEATS and event["stageIndex"] == stage
                and event["repetition"] == (0 if preflight else (stage - 2) // 2 + 1)
                and side in (-1, 1)
                and event["participantId"] == plan["participantId"] and event["dataMode"] == plan["dataMode"]
                and all(event[field] == trial[field] for field in (
                    "sessionId", "trialId", "colorId", "axisId", "axis", "unitAxis", "referenceSrgb"))
                and trial["tMin"] <= t <= trial["tMax"]
                and np.allclose(vector(event["comparisonSrgb"]), comparison_srgb(trial, t, oklch),
                                atol=1e-5 if oklch else 3e-7, rtol=0)
                and event["atGamutBoundary"] == boundary,
                f"Invalid raw event in trial {trial['trialId']}.")
        if oklch:
            require(event.get("axisSpace") == 1 and event["axisName"] == trial["axisName"]
                    and np.allclose(vector(event["comparisonOklch"]), center + t * step, atol=2e-6, rtol=0),
                    "OKLCH response does not match its stimulus trajectory.")
        if kind == "gamut_boundary":
            require(boundary and side * t > 0 and not event["valid"] and side not in boundaries,
                    "Repeated or invalid gamut contact.")
            boundaries.add(side)
        else:
            allowed = ("preflight_confirmed", "preflight_unbracketed") if preflight else (
                "turning_point", "gamut_censored")
            require(kind in allowed and side == expected_side and side * t > 0,
                    "Unexpected response type or side.")
            require(event["valid"] == (kind == "turning_point"),
                    "Invalid turning-point validity flag.")
            if kind == "turning_point":
                require(not boundary, "A gamut endpoint is not a valid turning point.")
                samples[side].append(t)
            if kind in ("preflight_unbracketed", "gamut_censored"):
                require(boundary, "Censored response must be at the gamut boundary.")
            stage += 1
        require(event["gamutBoundaryReached"] == (side in boundaries),
                "Gamut contact flag does not match the raw events.")
        if kind != "gamut_boundary":
            boundaries.clear()

    require(checkpoint is None or stage == checkpoint["stageIndex"],
            "Checkpoint phase and response log disagree.")
    plus = statistics.median(samples[1]) if len(samples[1]) == REPEATS else None
    minus = statistics.median(samples[-1]) if len(samples[-1]) == REPEATS else None
    radius = (plus - minus) / 2 if plus is not None and minus is not None else None
    status = "unstarted" if checkpoint is None else "incomplete"
    if stage == 2 + 2 * REPEATS:
        status = "ok" if radius is not None else "insufficient_valid_turning_points"
    result = {
        "trial_id": trial["trialId"], "session_id": trial["sessionId"],
        "color_id": trial["colorId"], "axis_id": trial["axisId"],
        "reference_srgb": trial["referenceSrgb"], "unit_axis": trial["unitAxis"],
        "n_plus": len(samples[1]), "n_minus": len(samples[-1]),
        "t_plus": plus, "t_minus": minus, "r": radius, "status": status,
    }
    if oklch:
        result.update(axis_name=trial["axisName"], reference_oklch=trial["referenceOklch"],
                      oklch_step=trial["oklchStep"])
    return result


def centered_mvee(offsets):
    """D-optimal dual for centrally symmetric endpoints, with a volume certificate.

    A maximizes det(A) over A = sum_i w_i v_i v_i^T, w on the simplex.
    An optimum has max_i v_i^T A^-1 v_i = 3 and Sigma = 3 A.
    Any positive definite A supplies a lower bound on optimum volume from 3 A,
    and scaling A by its maximum quadratic form supplies an enclosing upper bound.
    """
    _, dimension = offsets.shape
    scale = np.max(np.abs(offsets), axis=0)
    require(np.all(np.isfinite(offsets)) and np.all(scale > 0), "Degenerate endpoints.")
    x = offsets / scale
    require(np.linalg.matrix_rank(x) == dimension, "Endpoint offsets do not span 3D.")
    weights = np.full(len(x), 1 / len(x))
    for iteration in range(1, 20001):
        moment = (x.T * weights) @ x
        projected = x @ np.linalg.solve(moment, x.T)
        leverage = np.diag(projected)
        hi = int(np.argmax(leverage))
        maximum = leverage[hi]
        if maximum <= dimension * (1 + CERTIFICATE_TOLERANCE):
            sigma = scale[:, None] * (maximum * moment) * scale[None, :]
            sigma = (sigma + sigma.T) / 2
            # Small upward guard for final unscaled roundoff. Recheck all endpoints.
            mahal = np.einsum("ij,ji->i", offsets, np.linalg.solve(sigma, offsets.T))
            correction = max(1.0, float(mahal.max())) * (1 + 1e-12)
            sigma *= correction
            gap = float((maximum * correction / dimension) ** (dimension / 2) - 1)
            if gap > 2 * CERTIFICATE_TOLERANCE:
                raise ValueError("Volume certificate failed numerical recheck.")
            return sigma, iteration, gap

        lo = int(np.argmin(np.where(weights > 0, leverage, np.inf)))
        curvature = leverage[hi] * leverage[lo] - projected[hi, lo] ** 2
        increase = leverage[hi] - leverage[lo]
        if increase <= 0 or hi == lo:
            break
        # Exact determinant maximization along this exchange, bounded by available weight.
        transfer = weights[lo] if curvature <= 0 else min(weights[lo], increase / (2 * curvature))
        weights[hi] += transfer
        weights[lo] -= transfer
    raise ValueError("Centered minimum-volume solver did not meet its volume certificate.")


def fit_color(color_id, directions, oklch=False):
    ok = [item for item in directions if item["status"] == "ok"]
    reference_srgb = directions[0]["reference_srgb"]
    center = vector(reference_srgb)
    matrix_key, lengths_key = "sigma_srgb_squared", "semiaxis_lengths_srgb"
    center_key, endpoints_key = "center_srgb", "symmetric_endpoints_srgb"
    offsets = np.array([item["r"] * vector(item["unit_axis"]) for item in ok])
    if oklch:
        lightness, chroma, hue = vector(directions[0]["reference_oklch"])
        cosine, sine = math.cos(hue), math.sin(hue)
        center = np.array([lightness, chroma * cosine, chroma * sine])
        # Transform local (hue tangent, chroma, lightness) offsets to Cartesian (L, a, b).
        basis = np.array([[0, 0, 1], [-sine, cosine, 0], [cosine, sine, 0]])
        offsets = offsets.reshape(-1, 3) @ basis.T
        matrix_key, lengths_key = "sigma_oklab_squared", "semiaxis_lengths_oklab"
        center_key, endpoints_key = "center_oklab", "symmetric_tangent_endpoints_oklab"
    endpoints = [json_vector(center + sign * offset) for offset in offsets for sign in (1, -1)]
    result = {
        "color_id": color_id, center_key: json_vector(center),
        "input_axis_count": len(ok), "input_endpoint_count": len(endpoints),
        "input_valid_turning_point_count": sum(item["n_plus"] + item["n_minus"] for item in directions),
        endpoints_key: endpoints,
        "status": "insufficient_data", matrix_key: None,
        "eigenvectors_columns": None, lengths_key: None,
    }
    if oklch:
        result["reference_srgb"] = reference_srgb
        if chroma == 0:
            result["lightness_interval"] = None
            if ok:
                item = ok[0]
                result.update(status="lightness_only", lightness_interval={
                    "L_minus": lightness + item["t_minus"], "L_plus": lightness + item["t_plus"], "radius": item["r"],
                })
            return result
    if len(ok) != len(OKLCH_AXES if oklch else AXES):
        return result
    try:
        sigma, iterations, gap = centered_mvee(offsets)
        values, basis = np.linalg.eigh(sigma)
        require(np.all(values > 0), "Sigma is not positive definite.")
        maximum = float(np.max(np.einsum("ij,ji->i", offsets, np.linalg.solve(sigma, offsets.T))))
        require(maximum <= 1 + 1e-10, "Fitted ellipsoid does not contain all endpoints.")
        order = np.argsort(values)[::-1]
        result.update(
            status="ok", eigenvectors_columns=basis[:, order].tolist(), solver_iterations=iterations,
            max_endpoint_quadratic_form=maximum, volume_relative_certificate_gap=gap,
        )
        result[matrix_key] = sigma.tolist()
        result[lengths_key] = np.sqrt(values[order]).tolist()
    except (ValueError, np.linalg.LinAlgError) as error:
        result.update(status="fit_failed", detail=str(error))
    return result


def analyze(folder, allow_debug=False):
    plan = read_json(folder / "plan.json")
    mode = plan["dataMode"]
    require(mode == "study" or (mode == "debug" and allow_debug),
            "Pass --allow-debug to analyze keyboard data.")
    validate_plan(plan)
    oklch = plan.get("axisSpace", 0) == 1
    directions = []
    seen_unfinished = False
    for trial in plan["trials"]:
        checkpoint = latest_checkpoint(folder, plan, trial)
        require(not seen_unfinished or checkpoint is None, "Gap in saved main-trial order.")
        if checkpoint is None or checkpoint["stageIndex"] < 2 + 2 * REPEATS:
            seen_unfinished = True
        directions.append(summarize_trial(plan, trial, checkpoint))
    if plan["schemaVersion"] in (3, 4):
        bcc = plan["schemaVersion"] == 4
        radii = [0 if r == g == b else None for r, g, b in COLORS]
        for item, trial in zip(directions, plan["trials"]):
            factor = vector(item["oklch_step"])[2]
            for key in ("t_plus", "t_minus", "r"):
                value = item[key]
                item[key + "_degrees"] = None if value is None else math.degrees(value * factor)
            if bcc:
                radius = item["r"]
                radii[item["color_id"] - 1] = radius
                item["search"] = None
                if radius is not None:
                    distance = plan["searchMultiplier"] * radius
                    margin = plan["searchGamutFraction"]
                    item["search"] = dict(delta_h_radians=distance * factor,
                                          plus_allowed=distance <= margin * trial["tMax"],
                                          minus_allowed=distance <= -margin * trial["tMin"])
        if bcc:
            write_json(folder / "reference_radii.json", radii)
        counts = dict(valid_turning_points=sum(d["n_plus"] + d["n_minus"] for d in directions),
                      valid_direction_radii=sum(d["status"] == "ok" for d in directions),
                      valid_ellipsoids=0)
        write_json(folder / "direction_summary.json", {
            "schema_version": plan["schemaVersion"], "participant_id": plan["participantId"], "data_mode": mode,
            **({"search_multiplier": plan["searchMultiplier"], "search_gamut_fraction": plan["searchGamutFraction"]}
               if bcc else {}),
            "axis_space": "OKLCH Hue", "direction_units": "Oklab arc length",
            "ellipsoid_status": "not_applicable_single_axis", **counts, "directions": directions})
        return counts
    ellipsoids = [fit_color(i, sorted((item for item in directions if item["color_id"] == i),
                                     key=lambda item: item["axis_id"]), oklch) for i in range(1, len(COLORS) + 1)]
    common = {
        "schema_version": 1, "participant_id": plan["participantId"], "data_mode": mode,
        "coordinate_space": "gamma-encoded sRGB [0,1]", "participant_scale_normalization": "none",
    }
    if oklch:
        common.update(schema_version=2, axis_space="OKLCH", coordinate_space="Oklab (L, a, b)",
                      direction_units="Local Oklab distance at the reference",
                      endpoint_model="Symmetric tangent offsets at the reference")
    counts = {
        "valid_turning_points": sum(item["n_plus"] + item["n_minus"] for item in directions),
        "valid_direction_radii": sum(item["status"] == "ok" for item in directions),
        "valid_ellipsoids": sum(item["status"] == "ok" for item in ellipsoids),
    }
    if oklch:
        counts["valid_lightness_intervals"] = sum(item["status"] == "lightness_only" for item in ellipsoids)
    write_json(folder / "direction_summary.json", {**common, "directions": directions})
    write_json(folder / "ellipsoids.json", {
        **common, **counts,
        "equation": "(x-c0)^T inverse(" + ("sigma_oklab_squared" if oklch else "sigma_srgb_squared") + ") (x-c0) <= 1",
        "method": "Centered minimum-volume enclosing ellipsoid, D-optimal dual with volume bound",
        "ellipsoids": ellipsoids,
    })
    return counts


def hue_limit(center, side):
    def inside(t):
        rgb = oklch_to_srgb(center + [0, 0, side * t / center[1]])
        return bool(np.all((rgb >= 0) & (rgb <= 1)))
    limit = math.pi * center[1]
    low = 0.
    for high in np.linspace(0, limit, math.ceil(limit / .0005) + 1)[1:]:
        if inside(high):
            low = high
            continue
        for _ in range(24):
            mid = (low + high) / 2
            if inside(mid):
                low = mid
            else:
                high = mid
        break
    return side * low


def test_hue(version=3):
    trials = []
    with tempfile.TemporaryDirectory(prefix="hue-test-") as tmp:
        folder = Path(tmp)
        (folder / "trials").mkdir()
        metadata = dict(participantId="HUE", dataMode="debug", repeatsPerSide=5)
        for i, (color, axis) in enumerate(expected_pairs(True, True)):
            center = hue_center(color) if version == 3 else srgb_to_oklch(COLORS[color-1])
            step = np.array([0., 0., 1 / center[1]])
            lo, hi = (hue_limit(center, sign) for sign in (-1, 1))
            direction = json_vector(AXES[0])
            trial = dict(trialId=i+1, sessionId=i//10+1, colorId=color, axisId=axis,
                         axisSpace=1, axisName="Hue", axis=direction, unitAxis=direction,
                         referenceOklch=json_vector(center), referenceSrgb=json_vector(oklch_to_srgb(center)),
                         oklchStep=json_vector(step), tMin=lo, tMax=hi)
            trials.append(trial)
            events = []
            for stage in range(12):
                side = (-1)**stage
                t = side * min(.02, .8 * min(-lo, hi))
                events.append(dict(**trial, **metadata, stageIndex=stage, side=side, t=t,
                                   valid=stage >= 2, repetition=stage//2, atGamutBoundary=False,
                                   gamutBoundaryReached=False, comparisonOklch=json_vector(center+t*step),
                                   comparisonSrgb=json_vector(comparison_srgb(trial, t, True)),
                                   eventType="turning_point" if stage >= 2 else "preflight_confirmed"))
            write_json(folder / "trials" / f"trial-{i+1:03d}.0.json",
                       dict(**metadata, trial=trial, revision=12, stageIndex=12, events=events))
        write_json(folder / "plan.json", dict(**metadata, trials=trials, trialsPerSession=10,
                                              schemaVersion=version, axisSpace=1, searchMultiplier=1, searchGamutFraction=.95))
        require(analyze(folder, True) == dict(valid_turning_points=300, valid_direction_radii=30,
                                              valid_ellipsoids=0), "Hue counts")
        results = read_json(folder / "direction_summary.json")["directions"]
        expected = [min(.02, .8 * min(-t["tMin"], t["tMax"])) for t in trials]
        np.testing.assert_allclose([d["r_degrees"] for d in results],
                                   [math.degrees(r * vector(t["oklchStep"])[2]) for r, t in zip(expected, trials)])
        if version == 4:
            combinations = sum(.025 * m <= .95 * abs(t[key]) for t in trials
                               for key in ("tMin", "tMax") for m in (.3, .5, .75, 1, 1.5, 2))
            require(combinations == 333, "Pilot search gamut count")
            radii = read_json(folder / "reference_radii.json")
            assert len(radii) == 35 and radii.count(0) == 5
            np.testing.assert_allclose([radii[t["colorId"]-1] for t in trials], expected)
            assert all(d["search"]["plus_allowed"] and d["search"]["minus_allowed"] for d in results)
        print("PASS: 3 Hue sessions, 300 responses, 30 angular radii")


def self_test():
    test_hue()
    test_hue(4)
    def synthetic_trial(index, color, axis):
        reference = np.asarray(COLORS[color - 1])
        vector_axis = np.asarray(AXES[axis - 1])
        unit = vector_axis / np.linalg.norm(vector_axis)
        nonzero = vector_axis != 0
        bounds = np.stack((-reference[nonzero] / unit[nonzero], (1 - reference[nonzero]) / unit[nonzero]))
        return dict(trialId=index + 1, sessionId=index // 49 + 1, colorId=color, axisId=axis,
                    referenceSrgb=json_vector(reference), axis=json_vector(vector_axis), unitAxis=json_vector(unit),
                    tMin=bounds.min(axis=0).max(), tMax=bounds.max(axis=0).min())

    # Deliberately asymmetric signed medians yield an exact known radius.
    radius = .072
    pairs = list(itertools.product(range(1, 36), range(1, 8)))
    pairs = [pairs[index] for index in np.random.default_rng(840).permutation(len(pairs))]
    trials = [synthetic_trial(index, *pair) for index, pair in enumerate(pairs)]
    with tempfile.TemporaryDirectory(prefix="color-grain-synthetic-") as tmp:
        folder = Path(tmp)
        plan = dict(schemaVersion=1, participantId="SYNTHETIC", dataMode="debug",
                    trialsPerSession=49, repeatsPerSide=5, trials=trials)
        write_json(folder / "plan.json", plan)
        (folder / "trials").mkdir()
        for trial in trials:
            reference, unit = vector(trial["referenceSrgb"]), vector(trial["unitAxis"])
            np.testing.assert_allclose(np.linalg.norm(reference + .1 * unit - reference), .1, atol=1e-12)
            events = []
            for stage in range(12):
                side = 1 if stage % 2 == 0 else -1
                repeat = 0 if stage < 2 else (stage - 2) // 2 + 1
                t = side * (radius + (repeat - 3) * .002) + .009
                events.append({
                    **{key: value for key, value in trial.items() if key not in ("tMin", "tMax")},
                    "participantId": "SYNTHETIC", "dataMode": "debug", "stageIndex": stage, "side": side,
                    "repetition": repeat, "t": t, "valid": stage >= 2, "gamutBoundaryReached": False,
                    "atGamutBoundary": False, "eventType": "turning_point" if stage >= 2 else "preflight_confirmed",
                    "comparisonSrgb": json_vector(reference + t * unit),
                })
            base = dict(trial=trial, participantId="SYNTHETIC", dataMode="debug", repeatsPerSide=5)
            prefix = folder / "trials" / f"trial-{trial['trialId']:03d}"
            write_json(prefix.with_suffix(".1.json"), dict(base, revision=11, stageIndex=11, events=events[:-1]))
            write_json(prefix.with_suffix(".0.json"), dict(base, revision=12, stageIndex=12, events=events))

        counts = analyze(folder, allow_debug=True)
        require(counts == dict(valid_turning_points=2450, valid_direction_radii=245, valid_ellipsoids=35),
                f"Synthetic counts mismatch: {counts}")
        require(analyze(folder, allow_debug=True) == counts, "Repeated analysis duplicated responses.")
        for direction in read_json(folder / "direction_summary.json")["directions"]:
            np.testing.assert_allclose(
                [direction["t_plus"], direction["t_minus"], direction["r"]], [.081, -.063, radius], atol=1e-12)
        for item in read_json(folder / "ellipsoids.json")["ellipsoids"]:
            np.testing.assert_allclose(item["sigma_srgb_squared"], radius ** 2 * np.eye(3), atol=1e-8)
            np.testing.assert_allclose(item["semiaxis_lengths_srgb"], [radius] * 3, atol=1e-7)
            require(item["input_endpoint_count"] == 14, "Wrong endpoint count.")

        # Replace the last response in the last trial with a right-censored endpoint.
        trial = trials[-1]
        path = folder / "trials" / "trial-245.0.json"
        checkpoint = read_json(path)
        event = checkpoint["events"][-1]
        t = trial["tMin"]
        event.update(t=t, valid=False, gamutBoundaryReached=True, atGamutBoundary=True,
                     eventType="gamut_censored",
                     comparisonSrgb=json_vector(vector(trial["referenceSrgb"]) + t * vector(trial["unitAxis"])))
        checkpoint["events"].insert(-1, dict(event, eventType="gamut_boundary"))
        write_json(path, checkpoint)
        counts = analyze(folder, allow_debug=True)
        require(counts == dict(valid_turning_points=2449, valid_direction_radii=244, valid_ellipsoids=34),
                "Censored endpoint was treated as ground truth.")
        failed = read_json(folder / "ellipsoids.json")["ellipsoids"][trial["colorId"] - 1]
        require(failed["status"] == "insufficient_data" and failed["sigma_srgb_squared"] is None,
                "An incomplete color produced a ground truth matrix.")

    # An anisotropic known ellipsoid with inactive diagonal constraints.
    semiaxes = np.array([.12, .065, .031])
    diagonals = np.asarray(AXES[3:], dtype=float) / math.sqrt(3)
    offsets = np.concatenate((np.diag(semiaxes), .8 * diagonals * semiaxes))
    sigma, _, _ = centered_mvee(offsets)
    np.testing.assert_allclose(sigma, np.diag(semiaxes ** 2), atol=3e-8)
    print("PASS: 35 unique colors, 245 trials, unit axes, dual-slot deduplication, "
          "2450 valid points, 245 radii, 35 spheres, censoring, anisotropic enclosing fit")

    require(len(list(expected_pairs(True))) == 185, "Unexpected OKLCH trial count.")
    for rgb in COLORS:
        np.testing.assert_allclose(oklch_to_srgb(srgb_to_oklch(rgb)), rgb, atol=3e-7, rtol=0)

    def oklch_direction(rgb, axis):
        return dict(reference_srgb=json_vector(rgb), reference_oklch=json_vector(srgb_to_oklch(rgb)),
                    unit_axis=json_vector(axis / np.linalg.norm(axis)), status="ok",
                    n_plus=5, n_minus=5, r=.002, t_plus=.002, t_minus=-.002)

    chromatic = fit_color(1, [oklch_direction((.2, .5, .8), np.array(axis)) for axis in OKLCH_AXES], True)
    require(chromatic["status"] == "ok", "OKLCH tangent sphere fit failed.")
    np.testing.assert_allclose(chromatic["sigma_oklab_squared"], .002 ** 2 * np.eye(3), atol=1e-10)
    gray = fit_color(2, [oklch_direction((.5, .5, .5), np.array(OKLCH_AXES[2]))], True)
    require(gray["status"] == "lightness_only" and gray["lightness_interval"]["radius"] == .002
            and gray["sigma_oklab_squared"] is None, "Incorrect gray reference result.")
    print("PASS: OKLCH sRGB round trips, 185 planned trials, local Oklab fitting, and gray Lightness interval.")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    action = parser.add_mutually_exclusive_group(required=True)
    action.add_argument("--participant-dir", type=Path)
    action.add_argument("--self-test", action="store_true")
    parser.add_argument("--allow-debug", action="store_true")
    args = parser.parse_args()
    if args.self_test:
        self_test()
    else:
        try:
            print(json.dumps(analyze(args.participant_dir, args.allow_debug)))
        except (OSError, ValueError, KeyError, TypeError) as error:
            parser.exit(1, f"Analysis failed: {error}\n")


if __name__ == "__main__":
    main()
