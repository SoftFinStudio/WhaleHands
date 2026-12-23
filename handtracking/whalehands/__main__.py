# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""Local CLI. Cameras and network listeners are always opt-in."""
from __future__ import annotations

import argparse
from contextlib import ExitStack
from pathlib import Path
import socket
import sys
import time

from . import __version__, synthetic
from .pipeline import Pipeline, Profile, encode


def positive(value):
    n = int(value)
    if n < 1:
        raise argparse.ArgumentTypeError("Expected a positive integer")
    return n


def port(value):
    n = positive(value)
    if n > 65535:
        raise argparse.ArgumentTypeError("Expected a port in 1..65535")
    return n


def parser():
    p = argparse.ArgumentParser(prog="whalehands", description=__doc__)
    p.add_argument("--version", action="version", version=__version__)
    sub = p.add_subparsers(dest="command", required=True)
    demo = sub.add_parser("demo", help="Loop procedural tracking, no camera required")
    demo.add_argument("--fps", default=60, type=positive)
    replay = sub.add_parser("replay", help="Replay raw camera-space JSONL with a desk profile")
    replay.add_argument("file", type=Path)
    replay.add_argument("--profile", type=Path, required=True)
    bench = sub.add_parser("bench", help="Benchmark the filter offline, no UDP")
    bench.add_argument("files", type=Path, nargs="*")
    track = sub.add_parser("track", help="Run a local stereo pair or side-by-side recording")
    sources = track.add_mutually_exclusive_group(required=True)
    sources.add_argument("--video", type=Path)
    sources.add_argument("--camera", type=int)
    track.add_argument("--model", type=Path, required=True)
    track.add_argument("--stereo", type=Path, required=True)
    track.add_argument("--profile", type=Path, default=Path.home()/".whalehands"/"profile.json")
    options = track.add_mutually_exclusive_group()
    options.add_argument("--calibrate", action="store_true", help="Fit desk and player after 2 s")
    options.add_argument("--new-player", action="store_true", help="Keep desk, replace player")
    options.add_argument("--probe", action="store_true", help="Detection statistics only, no profile or UDP")
    options.add_argument("--check-motion", choices=("lift", "slide", "forward"),
                         help="Measure a single directed gesture after calibration, no UDP")
    track.add_argument("--palm-offset-mm", type=float, default=11.)
    track.add_argument("--swap-labels", action="store_true", help="Reverse anatomical side labels")
    track.add_argument("--swap-eyes", action="store_true")
    track.add_argument("--refine", action="store_true", help="Apply experimental D1 reprojection")
    for action in (demo, replay, track):
        action.add_argument("--port", type=port, default=19761, help="Loopback UDP port")
        action.add_argument("--no-udp", action="store_true")
        action.add_argument("--frames", type=positive, help="Maximum input frames")
        action.add_argument("--serve", nargs="?", const=19762, type=port,
                            help="Local dashboard on 127.0.0.1, optional HTTP port")
        action.add_argument("--fast", action="store_true", help="Offline mode, skip playback pacing")
    return p


def samples(opts):
    if opts.command == "demo":
        pipe = Pipeline(synthetic.profile())
        i = 0
        while True:
            t = i / opts.fps
            yield pipe.frame(t, synthetic.sample(t))
            i += 1
    elif opts.command == "replay":
        from .replay import read_frames
        pipe = Pipeline(Profile.load(opts.profile))
        for t, hands in read_frames(opts.file):
            yield pipe.frame(t, hands)
    else:
        from .vision.stream import packets
        yield from packets(opts)


def main(argv=None):
    args = parser().parse_args(argv)
    if args.command == "bench":
        from .replay import benchmark
        benchmark(args.files)
        return 0
    probe = getattr(args, "probe", False) or getattr(args, "check_motion", None)
    if probe and args.serve:
        raise ValueError("Offline checks do not serve landmarks, remove --serve")
    with ExitStack() as stack:
        udp = None
        if not args.no_udp and not probe:
            udp = stack.enter_context(socket.socket(socket.AF_INET, socket.SOCK_DGRAM))
            print(f"UDP 127.0.0.1:{args.port}", flush=True)
        view = None
        if args.serve:
            from .viewer import Dashboard
            view = stack.enter_context(Dashboard(args.serve))
            print(f"http://127.0.0.1:{args.serve}/", flush=True)
        stream = samples(args)
        stack.callback(stream.close)
        start, count, both = None, 0, 0
        for frame in stream:
            if start is None:
                start = time.perf_counter() - frame["t"]
            if not args.fast and getattr(args, "camera", None) is None:
                time.sleep(max(0., frame["t"] + start - time.perf_counter()))
            data = encode(frame)
            if udp:
                udp.sendto(data, ("127.0.0.1", args.port))
            if view:
                view.update(data)
            count += 1
            both += len(frame["hands"]) == 2
            if args.frames and count >= args.frames:
                break
        if not probe:
            print(f"Sent to output stage: {count} frames, {both} with both hands (including holds)")
        if args.command == "replay" and not count:
            raise ValueError("No samples")
    return 0


def cli():
    try:
        return main()
    except KeyboardInterrupt:
        return 0
    except (ValueError, OSError, RuntimeError, ImportError, KeyError, TypeError) as e:
        print(f"WhaleHands: {e}", file=sys.stderr)
        return 2


if __name__ == "__main__":
    sys.exit(cli())
