"""Extract only T486 rows from one complete Editor or VRChat log, then summarize."""
import argparse
import csv
import math
import re
from collections import defaultdict
from pathlib import Path
from statistics import median

BEGIN = re.compile(r"\[T486:BEGIN\] frequency=(\d+) highResolution=(True|False)(?: windows=(\d+))?")
BLOCK = re.compile(r"\[T486:BLOCK\] ([0-9,;]+)")
END = re.compile(r"\[T486:END\] blocks=(\d+) rows=(\d+) failures=(\d+)")
COUNTS = (0, 1, 8, 32, 64, 128)
STRIDES = (17, 23, 31, 13, 29)
CASES = [(n, 0 if method == "baseline" else n, method, False)
         for n in (1, 32, 128, 512)
         for method in ("baseline", "direct", "manager_tick", "manager_array")]
CASES += [(128, n, method, False) for n in COUNTS
          for method in ("gated", "stopped", "registered")]
CASES += [(128, 8, method, True) for method in ("gated", "stopped", "registered")]
BASELINE = {placed: index for index, (placed, _, method, _) in enumerate(CASES)
            if method == "baseline"}
ROUNDS, SAMPLES, WARMUP = len(STRIDES), 96, 24


def require(condition, reason):
    if not condition:
        raise ValueError(reason)


def read_log(path):
    session = None
    complete = None
    with path.open(encoding="utf-8-sig", errors="replace") as stream:
        for line in stream:
            if header := BEGIN.search(line):
                session = (header.groups(), [], False)
            elif session is None:
                continue
            elif "[T486:ERROR]" in line:
                session = (session[0], session[1], True)
            elif block := BLOCK.search(line):
                session[1].append(block.group(1))
            elif end := END.search(line):
                complete = (*session, tuple(map(int, end.groups())))
                session = None
    require(complete is not None, "No complete T486 session")
    header, blocks, has_error, totals = complete
    require(not has_error, "A counter validation failed")
    require(totals == (len(CASES) * ROUNDS, len(CASES) * ROUNDS * SAMPLES, 0),
            "Unexpected completion totals")
    return header, blocks


def validate_and_decode(header, blocks):
    frequency = int(header[0])
    require(frequency > 0 and header[1] == "True", "High-resolution clock unavailable")
    require(header[2] in (None, "2"), "Unsupported timing window format")
    has_dispatch = header[2] == "2"
    require(len(blocks) == len(CASES) * ROUNDS, "Missing or extra blocks")
    frames = []
    validations = []
    first_tick = None
    previous_frame = -1
    previous_start = -1
    for number, block in enumerate(blocks):
        metadata, *samples = block.split(";")
        run, order, case, wrong, total, placed, active = map(int, metadata.split(","))
        expected_run, expected_order = divmod(number, len(CASES))
        expected_case = (7 + expected_run * 11 + expected_order * STRIDES[expected_run]) % len(CASES)
        require((run, order, case) == (expected_run, expected_order, expected_case),
                f"Wrong case order at block {number}")
        require((placed, active) == CASES[case][:2], f"Wrong population in case {case}")
        require(wrong == 0 and total == active * (WARMUP + SAMPLES),
                f"Counter validation failed in run {run}, case {case}")
        require(len(samples) == SAMPLES, f"Incomplete timing block {number}")
        validations.append((run, order, case, placed, active, wrong, total))
        for index, sample in enumerate(samples):
            fields = list(map(int, sample.split(",")))
            require(len(fields) == (4 if has_dispatch else 3), "Wrong number of timing values")
            frame, start, elapsed = fields[:3]
            dispatch = fields[3] if has_dispatch else None
            require(frame > previous_frame and start > previous_start and elapsed > 0,
                    f"Invalid clock or frame at block {number}, sample {index}")
            if has_dispatch:
                require(0 < dispatch <= elapsed, f"Invalid Update window at block {number}, sample {index}")
            if index:
                require(frame == previous_frame + 1, f"Missing frame within block {number}")
            elif first_tick is None:
                first_tick = start
            frames.append((run, order, case, index, frame, start - first_tick, elapsed, dispatch, frequency))
            previous_frame, previous_start = frame, start
    return frames, validations


def percentile95(values):
    return sorted(values)[math.ceil(0.95 * len(values)) - 1]


def formatted(value):
    return f"{value:.3f}"


def summarize(rows, use_dispatch):
    by_case = defaultdict(list)
    by_run_case = defaultdict(list)
    for run, _, case, _, _, _, wide, dispatch, frequency in rows:
        elapsed_us = (dispatch if use_dispatch else wide) * 1_000_000 / frequency
        by_case[case].append(elapsed_us)
        by_run_case[run, case].append(elapsed_us)
    round_medians = {key: median(values) for key, values in by_run_case.items()}
    summary = []
    for case, (placed, active, method, churn) in enumerate(CASES):
        values = by_case[case]
        block_medians = [round_medians[run, case] for run in range(ROUNDS)]
        deltas = [round_medians[run, case] - round_medians[run, BASELINE[placed]]
                  for run in range(ROUNDS)]
        summary.append((case, placed, active, method, int(churn), len(values),
                        *map(formatted, (median(values), percentile95(values), min(values),
                                         max(values), min(block_medians), max(block_medians),
                                         median(deltas)))))

    comparisons = []
    pairs = [("all", placed, placed, number + 2, number + 1)
             for placed, number in BASELINE.items()]
    for offset, active in enumerate(COUNTS):
        first = 16 + offset * 3
        pairs.extend([("fixed", 128, active, first + 2, first),
                      ("fixed", 128, active, first + 2, first + 1)])
    pairs.extend([("churn", 128, 8, 36, 34), ("churn", 128, 8, 36, 35)])
    pairs.extend(("churn_vs_fixed", 128, 8, 34 + i, 22 + i) for i in range(3))
    for group, placed, active, left, right in pairs:
        differences = [round_medians[run, left] - round_medians[run, right] for run in range(ROUNDS)]
        baseline_medians = [round_medians[run, BASELINE[placed]] for run in range(ROUNDS)]
        baseline_span = max(baseline_medians) - min(baseline_medians)
        result = "unresolved"
        if min(differences) > baseline_span:
            result = "right_lower"
        elif max(differences) < -baseline_span:
            result = "left_lower"
        comparisons.append((group, placed, active, left, right, result,
                            *map(formatted, (median(differences), min(differences),
                                             max(differences), baseline_span, *differences))))
    return summary, comparisons


def write_csv(path, names, rows):
    with path.open("w", encoding="utf-8", newline="") as stream:
        writer = csv.writer(stream, lineterminator="\n")
        writer.writerow(names.split(","))
        writer.writerows(rows)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("log", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("environment", choices=("editor", "client"))
    args = parser.parse_args()
    header, blocks = read_log(args.log)
    frames, validations = validate_and_decode(header, blocks)
    args.output.mkdir(parents=True, exist_ok=True)
    tag = args.environment
    write_csv(args.output / f"raw-{tag}.csv",
              "run,order,case,sample,frame,start_tick_relative,wide_ticks,dispatch_ticks,frequency", frames)
    write_csv(args.output / f"validation-{tag}.csv",
              "run,order,case,placed,active,wrong_slots,total_increments", validations)
    windows = ("wide", "dispatch") if header[2] == "2" else ("wide",)
    for window in windows:
        summary, pairs = summarize(frames, use_dispatch=window == "dispatch")
        write_csv(args.output / f"summary-{window}-{tag}.csv",
                  "case,placed,active,method,churn,n,p50_us,p95_us,min_us,max_us,"
                  "min_round_p50_us,max_round_p50_us,median_round_delta_from_baseline_us", summary)
        write_csv(args.output / f"comparisons-{window}-{tag}.csv",
                  "group,placed,active,left_case,right_case,result,median_left_minus_right_us,"
                  "min_delta_us,max_delta_us,baseline_round_span_us,delta0_us,delta1_us,delta2_us,delta3_us,delta4_us", pairs)
    print(f"{tag}: {len(validations)} blocks, {len(frames)} frames, all counters valid, "
          f"clock={header[0]} Hz")


if __name__ == "__main__":
    main()
