# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""Public replay contracts, old format conversion, and reproducible metrics."""
from contextlib import redirect_stdout
from io import StringIO
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest

import numpy as np

from whalehands import synthetic
from whalehands.replay import benchmark, read_frames


class ReplayTests(unittest.TestCase):
    def setUp(self):
        temp = TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.p = synthetic.sample(0.)["Left"].tolist()

    def save(self, *values, name="secret.jsonl"):
        path = self.root / name
        path.write_text("\n" + "\n".join(json.dumps(v) for v in values),
                        encoding="utf-8-sig")
        return path

    def test_compact_empty_and_normalized(self):
        path = self.save({"t": 139.1, "hands": {"Left": self.p}},
                         {"t": 139.12, "hands": {}},
                         {"t": 139.13, "hands": {"Right": self.p}})
        items = list(read_frames(path))
        np.testing.assert_allclose([t for t, _ in items], [0., .02, .03])
        np.testing.assert_array_equal(items[0][1]["Left"], self.p)
        self.assertEqual(items[1][1], {})
        self.assertEqual(list(items[2][1]), ["Right"])

    def test_nested_deduplication_and_coast(self):
        observed = {"slot": "Left", "pts3d": self.p, "coast": False}
        old = {"slot": "Right", "pts3d": self.p, "coast": True}

        def packet(i, t, hands):
            return {"ts": 99, "output": {"i": i, "t": t, "hands": hands}}

        path = self.save({"output": None}, packet(7, 2., [observed, old]),
                         packet(7, 2., [observed, old]), packet(8, 2.02, [old]),
                         packet(7, 2., [observed, old]), packet(10, 2.08, [observed]))
        items = list(read_frames(path))
        np.testing.assert_allclose([t for t, _ in items], [0., .02, .08])
        self.assertEqual([list(h) for _, h in items], [["Left"], [], ["Left"]])

    def test_malformed_input_never_echoes_data(self):
        for packet in (
                {"hands": {}}, {"t": 1., "hands": {}}, {"t": .9, "hands": {}},
                {"t": np.nan, "hands": {}}, {"t": 2., "hands": {"secret": self.p}},
                {"t": 2., "hands": {"Left": self.p[1:]}},
                {"t": 2., "hands": {"Left": [[1, 2, -1]] * 21}},
                {"output": {"i": 1, "t": 2., "hands": [None]}}):
            with self.subTest(packet_type=type(packet)):
                path = self.save({"t": 1., "hands": {}}, packet)
                with self.assertRaisesRegex(ValueError, "line 3") as caught:
                    list(read_frames(path))
                self.assertNotIn("secret", str(caught.exception))

    def report(self, files):
        output = StringIO()
        with redirect_stdout(output):
            result = benchmark(files)
        self.assertEqual(json.loads(output.getvalue()), result)
        self.assertNotIn("secret", output.getvalue())
        self.assertNotIn("pts3d", output.getvalue())
        self.assertLessEqual(0., result["filter_ms"]["p50"])
        self.assertGreaterEqual(result["filter_ms"]["p95"], result["filter_ms"]["p50"])
        return result

    def test_counts_do_not_join_recordings(self):
        both = {"Left": self.p, "Right": self.p}
        path = self.save({"t": 0., "hands": both},
                         {"t": .02, "hands": {"Left": self.p}},
                         {"t": .04, "hands": both},
                         {"t": .06, "hands": {}},
                         {"t": .16, "hands": both},
                         {"t": .18, "hands": {}})
        result = self.report([path, path])
        self.assertEqual(result["sessions"], 2)
        self.assertEqual(result["input_frames"], 12)
        self.assertEqual(result["both_observed_ratio"], .5)
        self.assertEqual(result["both_output_ratio"], 1.)
        self.assertEqual(result["coast_frames"], 6)
        self.assertEqual(result["short_gaps"], 2)
        self.assertEqual(result["bridged_short_gaps"], 2)
        self.assertEqual(result["long_gaps"], 4)
        self.assertNotIn("static_wrist_rmse_mm", result)

    def test_empty_file_is_not_synthetic(self):
        with self.assertRaisesRegex(ValueError, "no frames"):
            benchmark([self.save()])

    def test_static_accuracy_and_gap_statistics_are_repeatable(self):
        a, b = self.report([]), self.report([])
        a.pop("filter_ms")
        b.pop("filter_ms")
        self.assertEqual(a, b)
        self.assertEqual(a["input_frames"], 540)
        self.assertEqual(a["short_gaps"], 1)
        self.assertEqual(a["bridged_short_gaps"], 1)
        self.assertEqual(a["long_gaps"], 1)
        rmse = a["static_wrist_rmse_mm"]
        self.assertGreater(rmse["before"], 0.)
        self.assertLess(rmse["after"], .65 * rmse["before"])
