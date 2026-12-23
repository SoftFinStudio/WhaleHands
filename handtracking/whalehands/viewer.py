# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""Two fixed loopback routes, no file browser, logs, cross-origin access or uploads."""
from __future__ import annotations

import base64
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from threading import Thread

import numpy as np
from . import synthetic
from .pipeline import SIDES, Pipeline


def page(offline=False):
    html = Path(__file__).with_name("viewer.html").read_text(encoding="utf-8")
    data = ""
    if offline:
        pipe = Pipeline(synthetic.profile())
        samples = np.zeros((int(60 * synthetic.PERIOD), 2, 64), dtype="<i2")
        for i in range(len(samples)):
            for h in pipe.frame(i / 60, synthetic.sample(i / 60))["hands"]:
                row = samples[i, SIDES.index(h["side"])]
                row[0] = 3 if h["coast"] else 2 if h["pinch"] else 1
                row[1:] = np.rint(np.array(h["joints"]) * 10000)
        data = base64.b64encode(samples.tobytes()).decode("ascii")
    return html.replace("{{SAMPLES}}", data).encode("utf-8")


class Dashboard:
    def __init__(self, port=19762):
        self.packet = b'{"v":1,"seq":-1,"t":0,"hands":[]}'
        html, view = page(), self

        class Routes(BaseHTTPRequestHandler):
            def log_message(self, *_):
                pass

            def do_GET(self):
                host = f"127.0.0.1:{self.server.server_port}"
                if self.headers.get("Host") != host or self.headers.get("Sec-Fetch-Site") == "cross-site":
                    self.send_error(403)
                    return
                if self.path == "/":
                    body, mime = html, "text/html"
                elif self.path == "/frame.json":
                    body, mime = view.packet, "application/json"
                else:
                    self.send_error(404)
                    return
                self.send_response(200)
                self.send_header("Content-Type", mime + "; charset=utf-8")
                self.send_header("Content-Length", str(len(body)))
                self.send_header("Cache-Control", "no-store")
                self.send_header("X-Frame-Options", "DENY")
                self.send_header("Cross-Origin-Resource-Policy", "same-origin")
                self.send_header("X-Content-Type-Options", "nosniff")
                self.end_headers()
                self.wfile.write(body)

        self.server = ThreadingHTTPServer(("127.0.0.1", port), Routes)
        self.thread = Thread(target=self.server.serve_forever, daemon=True)

    def update(self, packet):
        self.packet = packet

    def __enter__(self):
        self.thread.start()
        return self

    def __exit__(self, *_):
        self.server.shutdown()
        self.server.server_close()
        self.thread.join()


if __name__ == "__main__":
    target = Path(__file__).resolve().parents[1] / "demo" / "index.html"
    if not (target.parent.parent / "pyproject.toml").is_file():
        raise SystemExit("Generate from a source checkout")
    target.parent.mkdir(exist_ok=True)
    target.write_bytes(page(offline=True))
    print("Generated demo/index.html")
