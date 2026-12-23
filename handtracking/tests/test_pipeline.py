# SPDX-License-Identifier: LicenseRef-MITNC-1.0
import json
from pathlib import Path
import socket
import tempfile
from unittest import TestCase
from unittest.mock import patch
import http.client

import numpy as np

from whalehands import synthetic as sim
from whalehands.__main__ import main
from whalehands.pipeline import Pipeline, Profile, encode
from whalehands.viewer import Dashboard, page


class PipelineTests(TestCase):
    def test_demo_protocol(self):
        p = Pipeline(sim.profile())
        grips, missing, held = [], [], []
        for i in range(360):
            t = i / 60
            frame = p.frame(t, sim.sample(t))
            buf = encode(frame)
            self.assertLess(len(buf), 16384)
            self.assertEqual(json.loads(buf), frame)
            self.assertEqual((frame["v"], frame["seq"], frame["t"]), (1, i, t))
            for h in frame["hands"]:
                self.assertEqual(len(h["joints"]), 63)
                if h["coast"]:
                    held.append(i)
                    self.assertFalse(h["pinch"])
                if h["pinch"]:
                    self.assertEqual(h["side"], "Right")
                    point = np.reshape(h["joints"], (21, 3))[[4, 8]].mean(axis=0)
                    grips.append(point)
            if len(frame["hands"]) < 2:
                missing.append(i)
        np.testing.assert_allclose(grips[0], (.09, .055, 0.), atol=.01)
        self.assertGreater(max(x[1] for x in grips), .16)
        self.assertTrue(held)
        self.assertTrue(missing and min(missing) > 270)

    def test_no_pinch_on_hold_or_expired_state(self):
        p = Pipeline(sim.profile())
        pose = sim.sample(1.3)["Right"]
        self.assertTrue(p.frame(0., {"Right":pose})["hands"][0]["pinch"])
        h = p.frame(.05, {})["hands"][0]
        self.assertTrue(h["coast"])
        self.assertFalse(h["pinch"])
        pose[8] = pose[4] + [.023, 0, 0]  # in the hysteresis band
        self.assertFalse(p.frame(.17, {"Right":pose})["hands"][0]["pinch"])
        p.forget("Right")
        self.assertEqual(p.frame(.19, {})["hands"], [])

    def test_change_player_and_failed_save(self):
        with tempfile.TemporaryDirectory() as tmp:
            file = Path(tmp) / "config.json"
            first = sim.profile()
            first.save(file)
            other = Profile.fit(sim.rest() + [.02, 0, 0], "synthetic", first)
            self.assertIs(other.desk, first.desk)
            self.assertAlmostEqual(other.player.center[0], -.02)
            with patch.object(Path, "replace", side_effect=OSError("aborted")):
                with self.assertRaises(OSError):
                    other.save(file)
            self.assertEqual(len(list(Path(tmp).iterdir())), 1)
            self.assertEqual(Profile.load(file).player.to_dict(), first.player.to_dict())
            other.save(file)
            self.assertEqual(Profile.load(file).player.to_dict(), other.player.to_dict())
            with self.assertRaises(ValueError):
                Profile.load(file, "changed")
            with self.assertRaises(ValueError):
                Profile.fit(sim.rest(), "changed", first)

    def test_local_udp(self):
        with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as listener:
            listener.bind(("127.0.0.1", 0))
            listener.settimeout(2)
            args = ["demo", "--frames", "3", "--fast", "--port", str(listener.getsockname()[1])]
            self.assertEqual(main(args), 0)
            for i in range(3):
                body, source = listener.recvfrom(16384)
                self.assertEqual(source[0], "127.0.0.1")
                self.assertEqual(json.loads(body)["seq"], i)

    def test_local_dashboard_and_closed_routes(self):
        with Dashboard(port=0) as view:
            view.update(encode(Pipeline(sim.profile()).frame(0, sim.sample(0))))
            host, port = view.server.server_address
            self.assertEqual(host, "127.0.0.1")
            def fetch(path, headers=None):
                c = http.client.HTTPConnection(host, port, timeout=3)
                try:
                    c.request("GET", path, headers=headers or {})
                    r = c.getresponse()
                    return r.status, r.read()
                finally:
                    c.close()
            self.assertEqual(fetch("/"), (200, page()))
            code, data = fetch("/frame.json")
            self.assertEqual(code, 200)
            self.assertEqual(len(json.loads(data)["hands"]), 2)
            self.assertEqual(fetch("/LICENSE")[0], 404)
            self.assertEqual(fetch("/frame.json", {"Host": "other.invalid"})[0], 403)
            self.assertEqual(fetch("/", {"Sec-Fetch-Site": "cross-site"})[0], 403)

    def test_offline_demo_is_reproducible(self):
        path = Path(__file__).resolve().parents[1] / "demo" / "index.html"
        self.assertEqual(path.read_bytes().replace(b"\r\n", b"\n"), page(True))
