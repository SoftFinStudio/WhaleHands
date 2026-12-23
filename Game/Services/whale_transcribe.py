# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""One private loopback endpoint for offline SenseVoice transcription.

Start through launch_study.py. Only in-memory PCM arrives here. The player
owns the chat session, character card and provider settings.
"""
import hmac
from http.server import BaseHTTPRequestHandler, HTTPServer
import json
import os
import socket
from pathlib import Path
import threading


PORT = 17866
MAX_WAV = 30 * 16000 * 2 + 4096
READY = b"WHALE_ASR_READY\n"


def recognizer():
    from whale_asr import SenseVoice, read_audio

    model_dir = Path(os.environ["WHALE_ASR_DIR"])
    if not model_dir.is_absolute():
        raise ValueError("Specify the offline model directory explicitly")

    for name in ("silero/silero_vad.onnx", "sensevoice-onnx/model.int8.onnx",
                 "sensevoice-onnx/tokens.txt"):
        if not (model_dir / name).is_file():
            raise FileNotFoundError("Offline speech model unavailable")

    engine = SenseVoice(model_dir)

    def recognize(data):
        return engine.transcribe(read_audio(data))

    return recognize


class Handler(BaseHTTPRequestHandler):
    # HttpWebRequest can wait for 100 Continue before sending a large WAV.
    protocol_version = "HTTP/1.1"

    def setup(self):
        self.request.settimeout(5)
        super().setup()

    def log_message(self, *args):
        pass

    def reply(self, status, state="error", **fields):
        data = json.dumps(dict(state=state, **fields), ensure_ascii=False).encode("utf-8")
        self.close_connection = True
        self.send_response(status)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Cache-Control", "no-store")
        self.send_header("Content-Length", str(len(data)))
        self.send_header("Connection", "close")
        self.end_headers()
        self.wfile.write(data)

    def authorized(self):
        headers = self.headers
        tokens = headers.get_all("X-Whale-Token", [])
        return ("Origin" not in headers
                and headers.get_all("Host", []) == [f"127.0.0.1:{self.server.server_port}"]
                and len(tokens) == 1
                and hmac.compare_digest(tokens[0].encode("utf-8"), self.server.token))

    def handle_expect_100(self):
        if not self.authorized():
            self.reply(403, error="语音连接无效。")
            return False
        return super().handle_expect_100()

    def route(self):
        if not self.authorized():
            return self.reply(403, error="语音连接无效。")
        if self.command == "GET" and self.path == "/health":
            return self.reply(200, "ready", asr=True, error="")
        if self.command != "POST" or self.path != "/voice":
            return self.reply(404, error="此接口不可用。")
        if (self.headers.get_content_type() != "audio/wav"
                or len(self.headers.get_all("Content-Type", [])) != 1):
            return self.reply(415, error="需要 WAV 录音。")
        lengths = self.headers.get_all("Content-Length", [])
        if ("Transfer-Encoding" in self.headers or len(lengths) != 1
                or not lengths[0].isascii() or not lengths[0].isdecimal()
                or len(lengths[0]) > 7 or not 0 < int(lengths[0]) <= MAX_WAV):
            return self.reply(413, error="录音最长 30 秒。")
        n = int(lengths[0])
        data = self.rfile.read(n)
        if len(data) != n:
            return self.reply(400, error="录音不完整。")
        try:
            text = self.server.recognize(data).strip()
        except ValueError:
            return self.reply(400, error="请使用 16 kHz 单声道 PCM16 WAV。")
        except Exception:
            return self.reply(500, error="没能听清，可以按 T 打字。")
        self.reply(200, "done" if text else "empty", text=text, error="")

    do_GET = do_POST = route


class VoiceServer(HTTPServer):
    # One player and one recognition request at a time, with no audio queue.
    allow_reuse_address = False

    def server_bind(self):
        if hasattr(socket, "SO_EXCLUSIVEADDRUSE"):
            self.socket.setsockopt(socket.SOL_SOCKET, socket.SO_EXCLUSIVEADDRUSE, 1)
        super().server_bind()

    def __init__(self, token, recognize, port=PORT):
        self.token = token.encode("utf-8")
        if len(self.token) < 32:
            raise ValueError("A fresh per-launch voice token is required")
        self.recognize = recognize
        super().__init__(("127.0.0.1", port), Handler)

    def handle_error(self, request, client_address):
        # Cancelling a lift or closing the game may close the socket mid-reply.
        # Never write the user's audio or transcript to a diagnostic log.
        pass


def main():
    import sys
    token = os.environ.pop("WHALE_VOICE_TOKEN", "")
    if len(token) < 32:
        return 1
    try:
        with VoiceServer(token, recognizer()) as server:
            if "--parent-pipe" in sys.argv:
                # EOF follows even an unexpected launcher exit. Do not leave
                # a stale recognizer or its listening port behind.
                def watch_launcher():
                    try:
                        sys.stdin.buffer.read(1)
                    finally:
                        server.shutdown()
                threading.Thread(target=watch_launcher, daemon=True).start()
            sys.stdout.buffer.write(READY)
            sys.stdout.buffer.flush()
            server.serve_forever(poll_interval=.1)
    except KeyboardInterrupt:
        return 0
    except Exception:
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
