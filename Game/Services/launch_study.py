# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""Start the Unity study with an optional, local speech recognizer."""
from contextlib import contextmanager
import argparse
import os
from pathlib import Path
import queue
import secrets
import subprocess
import sys
import threading


ROOT = Path(__file__).resolve().parent


def _ready(child):
    # Wait for our own child's private pipe. Never offer the session token to
    # an unidentified listener already bound to port 17866.
    result = queue.Queue(maxsize=1)

    def read():
        try:
            result.put(child.stdout.readline(80))
        except (OSError, ValueError):
            result.put(b"")

    threading.Thread(target=read, daemon=True).start()
    try:
        return result.get(timeout=12) == b"WHALE_ASR_READY\n" and child.poll() is None
    except queue.Empty:
        return False


def _stop(child):
    # Closing our pipe works through a Windows virtualenv redirector as well
    # as with a normal interpreter. A hard terminate alone can orphan Python.
    child.stdin.close()
    if child.poll() is None:
        try:
            child.wait(timeout=8)
        except subprocess.TimeoutExpired:
            child.kill()
            child.wait()
    child.stdout.close()


@contextmanager
def voice(model_dir):
    env = os.environ.copy()
    env.pop("WHALE_VOICE_TOKEN", None)
    env.pop("WHALE_ASR_DIR", None)
    worker = None
    try:
        token = secrets.token_hex(32)
        try:
            worker = subprocess.Popen(
                [sys.executable, "-B", "-m", "whale_transcribe", "--parent-pipe"],
                cwd=ROOT, env=dict(env, WHALE_VOICE_TOKEN=token, WHALE_ASR_DIR=str(model_dir.resolve())),
                stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL,
                creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
        except OSError:
            pass
        if worker is not None and _ready(worker):
            env["WHALE_VOICE_TOKEN"] = token
        else:
            if worker is not None:
                _stop(worker)
                worker = None
            print("本机语音暂不可用，仍可按 T 打字聊天。", flush=True)
        yield env
    finally:
        if worker is not None:
            _stop(worker)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--player", type=Path, required=True,
                        help="Your trusted Windows Unity game executable")
    parser.add_argument("--models", type=Path, required=True,
                        help="Local directory containing Silero and SenseVoice")
    args = parser.parse_args()
    player = args.player.resolve()
    if not player.is_file() or player.suffix.lower() != ".exe":
        parser.error("Specify a locally built Unity .exe with --player")
    with voice(args.models) as env:
        return subprocess.call([str(player)], env=env, cwd=player.parent)


if __name__ == "__main__":
    sys.exit(main())
