"""Export absolute per-observer sRGB radii and centered minimum-volume ellipsoids."""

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


def validate_plan(plan):
    require(plan["schemaVersion"] == 1 and plan["repeatsPerSide"] == REPEATS
            and plan["trialsPerSession"] == 49, "Unsupported protocol.")
    # A plan covers all 35 colors along either all seven axes or a declared subset of them.
    axis_ids = (plan.get("settings") or {}).get("axisIds") or list(range(1, len(AXES) + 1))
    require(len(set(axis_ids)) == len(axis_ids) and all(a in range(1, len(AXES) + 1) for a in axis_ids),
            "Invalid axis subset.")
    require(len(plan["trials"]) == len(COLORS) * len(axis_ids),
            "Plan must contain every color once along each selected axis.")
    expected = set(itertools.product(range(1, len(COLORS) + 1), axis_ids))
    for index, trial in enumerate(plan["trials"]):
        color_id, axis_id = trial["colorId"], trial["axisId"]
        require((color_id, axis_id) in expected, "Repeated or unknown color/axis pair.")
        expected.remove((color_id, axis_id))
        require(trial["trialId"] == index + 1 and trial["sessionId"] == index // 49 + 1,
                "Trial or session index does not match the persisted order.")
        reference = vector(trial["referenceSrgb"])
        axis = vector(trial["axis"])
        unit = vector(trial["unitAxis"])
        require(np.allclose(reference, COLORS[color_id - 1], atol=2e-7, rtol=0)
                and np.array_equal(axis, AXES[axis_id - 1])
                and np.allclose(unit, axis / np.linalg.norm(axis), atol=2e-7, rtol=0),
                "Unexpected sRGB center or direction axis.")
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
        require(data["revision"] > 0 and data["revision"] % 2 == slot
                and data["participantId"] == plan["participantId"] and data["dataMode"] == plan["dataMode"]
                and data["trial"] == trial and data["repeatsPerSide"] == REPEATS,
                f"Checkpoint does not match plan or slot: {path.name}")
        available.append(data)
    return max(available, key=lambda data: data["revision"], default=None)


def summarize_trial(plan, trial, checkpoint):
    samples = {1: [], -1: []}
    stage = 0
    boundaries = set()
    reference, unit = vector(trial["referenceSrgb"]), vector(trial["unitAxis"])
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
                and np.allclose(vector(event["comparisonSrgb"]), reference + t * unit, atol=3e-7, rtol=0)
                and event["atGamutBoundary"] == boundary,
                f"Invalid raw event in trial {trial['trialId']}.")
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
    return {
        "trial_id": trial["trialId"], "session_id": trial["sessionId"],
        "color_id": trial["colorId"], "axis_id": trial["axisId"],
        "reference_srgb": trial["referenceSrgb"], "unit_axis": trial["unitAxis"],
        "n_plus": len(samples[1]), "n_minus": len(samples[-1]),
        "t_plus": plus, "t_minus": minus, "r": radius, "status": status,
    }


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


def fit_color(color_id, directions):
    ok = [item for item in directions if item["status"] == "ok"]
    center = vector(directions[0]["reference_srgb"])
    offsets = np.array([item["r"] * vector(item["unit_axis"]) for item in ok])
    endpoints = [json_vector(center + sign * offset) for offset in offsets for sign in (1, -1)]
    result = {
        "color_id": color_id, "center_srgb": json_vector(center),
        "input_axis_count": len(ok), "input_endpoint_count": len(endpoints),
        "input_valid_turning_point_count": sum(item["n_plus"] + item["n_minus"] for item in directions),
        "symmetric_endpoints_srgb": endpoints,
        "status": "insufficient_data", "sigma_srgb_squared": None,
        "eigenvectors_columns": None, "semiaxis_lengths_srgb": None,
    }
    if len(ok) != len(AXES):
        return result
    try:
        sigma, iterations, gap = centered_mvee(offsets)
        values, basis = np.linalg.eigh(sigma)
        require(np.all(values > 0), "Sigma is not positive definite.")
        maximum = float(np.max(np.einsum("ij,ji->i", offsets, np.linalg.solve(sigma, offsets.T))))
        require(maximum <= 1 + 1e-10, "Fitted ellipsoid does not contain all 14 endpoints.")
        order = np.argsort(values)[::-1]
        result.update(
            status="ok", sigma_srgb_squared=sigma.tolist(), eigenvectors_columns=basis[:, order].tolist(),
            semiaxis_lengths_srgb=np.sqrt(values[order]).tolist(), solver_iterations=iterations,
            max_endpoint_quadratic_form=maximum, volume_relative_certificate_gap=gap,
        )
    except (ValueError, np.linalg.LinAlgError) as error:
        result.update(status="fit_failed", detail=str(error))
    return result


def analyze(folder, allow_debug=False):
    plan = read_json(folder / "plan.json")
    mode = plan["dataMode"]
    require(mode == "study" or (mode == "debug" and allow_debug),
            "Pass --allow-debug to analyze keyboard data.")
    validate_plan(plan)
    directions = []
    seen_unfinished = False
    for trial in plan["trials"]:
        checkpoint = latest_checkpoint(folder, plan, trial)
        require(not seen_unfinished or checkpoint is None, "Gap in saved main-trial order.")
        if checkpoint is None or checkpoint["stageIndex"] < 2 + 2 * REPEATS:
            seen_unfinished = True
        directions.append(summarize_trial(plan, trial, checkpoint))
    ellipsoids = [fit_color(i, sorted((item for item in directions if item["color_id"] == i),
                                     key=lambda item: item["axis_id"])) for i in range(1, 36)]
    common = {
        "schema_version": 1, "participant_id": plan["participantId"], "data_mode": mode,
        "coordinate_space": "gamma-encoded sRGB [0,1]", "participant_scale_normalization": "none",
    }
    counts = {
        "valid_turning_points": sum(item["n_plus"] + item["n_minus"] for item in directions),
        "valid_direction_radii": sum(item["status"] == "ok" for item in directions),
        "valid_ellipsoids": sum(item["status"] == "ok" for item in ellipsoids),
    }
    write_json(folder / "direction_summary.json", {**common, "directions": directions})
    write_json(folder / "ellipsoids.json", {
        **common, **counts, "equation": "(x-c0)^T inverse(sigma_srgb_squared) (x-c0) <= 1",
        "method": "Centered minimum-volume enclosing ellipsoid, D-optimal dual with volume bound",
        "ellipsoids": ellipsoids,
    })
    return counts


def self_test():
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

    def write_synthetic_checkpoints(folder, trial):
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
            write_synthetic_checkpoints(folder, trial)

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

    # A single-axis plan yields 35 radii and no ellipsoids.
    with tempfile.TemporaryDirectory(prefix="color-grain-single-axis-") as tmp:
        folder = Path(tmp)
        order = np.random.default_rng(841).permutation(len(COLORS))
        trials = [synthetic_trial(index, int(color) + 1, 7) for index, color in enumerate(order)]
        plan = dict(schemaVersion=1, participantId="SYNTHETIC", dataMode="debug", trialsPerSession=49,
                    repeatsPerSide=5, settings=dict(axisIds=[7]), trials=trials)
        write_json(folder / "plan.json", plan)
        (folder / "trials").mkdir()
        for trial in trials:
            write_synthetic_checkpoints(folder, trial)
        counts = analyze(folder, allow_debug=True)
        require(counts == dict(valid_turning_points=350, valid_direction_radii=35, valid_ellipsoids=0),
                f"Single-axis counts mismatch: {counts}")
        for direction in read_json(folder / "direction_summary.json")["directions"]:
            require(direction["axis_id"] == 7, "Unexpected axis in a single-axis plan.")
            np.testing.assert_allclose(direction["r"], radius, atol=1e-12)
        require(all(item["status"] == "insufficient_data" and item["input_axis_count"] == 1
                    for item in read_json(folder / "ellipsoids.json")["ellipsoids"]),
                "A single axis must not produce an ellipsoid.")
        plan["settings"] = dict(axisIds=[])
        write_json(folder / "plan.json", plan)
        try:
            analyze(folder, allow_debug=True)
        except ValueError:
            pass
        else:
            raise ValueError("A partial plan without a declared axis subset was accepted.")

    # An anisotropic known ellipsoid with inactive diagonal constraints.
    semiaxes = np.array([.12, .065, .031])
    diagonals = np.asarray(AXES[3:], dtype=float) / math.sqrt(3)
    offsets = np.concatenate((np.diag(semiaxes), .8 * diagonals * semiaxes))
    sigma, _, _ = centered_mvee(offsets)
    np.testing.assert_allclose(sigma, np.diag(semiaxes ** 2), atol=3e-8)
    print("PASS: 35 unique colors, 245 trials, unit axes, dual-slot deduplication, "
          "2450 valid points, 245 radii, 35 spheres, censoring, single-axis subset, "
          "anisotropic enclosing fit")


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
