# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""Check the loopback protocol with silence and a stub, without using a device."""
from http.client import HTTPConnection
import io
import json
import os
from pathlib import Path
import secrets
import tempfile
import threading
import unittest
from unittest.mock import patch
import wave

import launch_study
from whale_asr import SenseVoice, mel_filters, read_audio
from whale_transcribe import VoiceServer, MAX_WAV


def silence(frames=16000, rate=16000):
    data = io.BytesIO()
    with wave.open(data, "wb") as stream:
        stream.setparams((1, 2, rate, 0, "NONE", ""))
        stream.writeframes(bytes(2 * frames))
    return data.getvalue()


class VoiceTests(unittest.TestCase):
    def setUp(self):
        self.token = secrets.token_hex(32)
        self.calls = []

        def stub(data):
            samples = read_audio(data)
            self.calls.append(len(samples))
            return "测试" if len(samples) == 16000 else ""

        self.server = VoiceServer(self.token, stub, port=0)
        self.thread = threading.Thread(target=self.server.serve_forever, args=(0.01,), daemon=True)
        self.thread.start()

    def tearDown(self):
        self.server.shutdown()
        self.thread.join(timeout=2)
        self.server.server_close()

    def request(self, path, data=None, **custom):
        conn = HTTPConnection("127.0.0.1", self.server.server_port, timeout=3)
        headers = {"X-Whale-Token": self.token}
        if data is not None:
            headers["Content-Type"] = "audio/wav"
        headers.update(custom)
        try:
            conn.request("GET" if data is None else "POST", path, data, headers)
            response = conn.getresponse()
            self.assertEqual(response.getheader("Cache-Control"), "no-store")
            return response.status, json.loads(response.read())
        finally:
            conn.close()

    def test_health_and_voice(self):
        self.assertEqual(self.request("/health"), (200, dict(state="ready", asr=True, error="")))
        self.assertEqual(self.request("/voice", silence(), Expect="100-continue"),
                         (200, dict(state="done", text="测试", error="")))
        self.assertEqual(self.request("/voice", silence(480000))[1]["state"], "empty")
        self.assertEqual(self.calls, [16000, 480000])

    def test_invalid_requests_do_not_reach_recognizer(self):
        for headers in ({"Origin": "null"}, {"Host": "example.invalid"},
                        {"X-Whale-Token": ""}, {"X-Whale-Token": "invalid"}):
            self.assertEqual(self.request("/voice", b"data", **headers)[0], 403)
        self.assertEqual(self.request("/voice", b"x", **{"Content-Length": str(MAX_WAV+1)})[0], 413)
        self.assertEqual(self.request("/voice", b"x", **{"Content-Type": "application/json"})[0], 415)
        self.assertEqual(self.request("/voice?query", b"x")[0], 404)
        self.assertEqual(self.request("/text", b"x")[0], 404)
        self.assertEqual(self.request("/voice")[0], 404)
        self.assertEqual(self.calls, [])

    def test_form_and_duration(self):
        for data in (b"invalid", silence(rate=8000), silence(480001), silence()[:-2]):
            self.assertEqual(self.request("/voice", data)[0], 400)
        self.assertEqual(self.calls, [])

    def test_silence_never_reaches_model(self):
        self.assertEqual(mel_filters().shape, (257, 80))
        engine = SenseVoice.__new__(SenseVoice)
        self.assertEqual(engine.transcribe(read_audio(silence())), "")

    def test_missing_model_falls_back_to_text(self):
        with tempfile.TemporaryDirectory() as empty, \
                patch.dict(os.environ, {"WHALE_VOICE_TOKEN": self.token, "WHALE_ASR_DIR": empty}), \
                launch_study.voice(Path(empty)) as env:
            self.assertNotIn("WHALE_VOICE_TOKEN", env)
            self.assertNotIn("WHALE_ASR_DIR", env)


if __name__ == "__main__":
    unittest.main()
