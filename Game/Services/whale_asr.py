# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""Local 16 kHz speech recognition using a standalone SenseVoice model."""
import io
import os
from pathlib import Path
import re
import wave

import numpy as np

SAMPLE_RATE = 16000
MAX_SECONDS = 30


def read_audio(data):
    try:
        with wave.open(io.BytesIO(data), 'rb') as wav:
            count = wav.getnframes()
            if (wav.getnchannels(), wav.getsampwidth(), wav.getframerate(), wav.getcomptype()) != (1, 2, SAMPLE_RATE, "NONE"):
                raise ValueError("需要 16 kHz 单声道 PCM16 WAV")
            if count > MAX_SECONDS * SAMPLE_RATE:
                raise ValueError("录音最长 30 秒")
            samples = wav.readframes(count)
            if len(samples) != count * 2:
                raise ValueError("录音数据不完整")
            return np.frombuffer(samples, dtype="<i2").astype(np.float32)
    except (EOFError, wave.Error, OSError) as exc:
        raise ValueError("无法读取 WAV 文件") from exc


def model(path, threads):
    import onnxruntime as ort
    ort.disable_telemetry_events()
    opts = ort.SessionOptions()
    opts.intra_op_num_threads = threads
    opts.inter_op_num_threads = 1
    opts.add_session_config_entry('session.intra_op.allow_spinning', '0')
    return ort.InferenceSession(str(path), sess_options=opts, providers=["CPUExecutionProvider"])


def mel_filters():
    # Kaldi 80-band filterbank, 20 Hz through Nyquist, 512-point transform.
    def mel(hz):
        return 1127 * np.log1p(hz / 700)
    bounds = np.linspace(mel(20), mel(SAMPLE_RATE / 2), 82)
    bins = mel(np.fft.rfftfreq(512, 1 / SAMPLE_RATE))
    delta = (bins[:, None] - bounds[1:-1]) / (bounds[1] - bounds[0])
    return np.maximum(0, 1 - np.abs(delta)).astype(np.float32)


class SenseVoice:
    def __init__(self, root: Path):
        self.vad = model(root / "silero/silero_vad.onnx", 1)
        model_dir = root / "sensevoice-onnx"
        self.recognizer = model(model_dir / "model.int8.onnx", max(1, min(4, (os.cpu_count() or 4) // 3)))
        meta = self.recognizer.get_modelmeta().custom_metadata_map
        self.mean = np.fromstring(meta["neg_mean"], sep=",", dtype=np.float32)
        self.scale = np.fromstring(meta["inv_stddev"], sep=",", dtype=np.float32)
        self.shift = int(meta["lfr_window_shift"])
        self.window = int(meta["lfr_window_size"])
        self.language = np.array([int(meta["lang_zh"])], dtype=np.int32)
        self.norm = np.array([int(meta['with_itn'])], dtype=np.int32)
        self.tokens = {}
        for row in (model_dir / 'tokens.txt').read_text(encoding='utf-8').splitlines():
            token, key = row.rsplit(" ", 1)
            self.tokens[int(key)] = token
        self.filters = mel_filters()
        self.hamming = np.hamming(400).astype(np.float32)

    def speech(self, x):
        """Use Silero with fresh state for each lift. Retain quiet sounds surrounding a phrase."""
        if x.size < 3200 or np.abs(x).max() < 60:
            return None
        x = x - x.mean()
        peak = np.abs(x).max()
        if peak < 60:
            return None
        x *= min(12, 25000 / peak)
        normalized = np.pad(x / 32768, (0, (-len(x)) % 512))
        h = c = np.zeros((2, 1, 64), dtype=np.float32)
        sr = np.array(SAMPLE_RATE, dtype=np.int64)
        scores = []
        for block in normalized.reshape(-1, 512):
            output, h, c = self.vad.run(None, {"input": block[None], "sr": sr, "h": h, "c": c})
            scores.append(output.item())
        indices = np.flatnonzero(np.asarray(scores) > .46)
        if indices.size < 4:
            return None
        return x[max(0, (indices[0] - 9) * 512): (indices[-1] + 9) * 512]

    def features(self, samples):
        # 25 ms windows, 10 ms hops. The exported model expects 7 adjacent
        # filterbank vectors per step and the supplied mean/variance statistics.
        frames = np.lib.stride_tricks.sliding_window_view(samples, 400)[::160]
        frames = frames - frames.mean(axis=1, keepdims=True)
        frames[:, 1:] -= .97 * frames[:, :-1]
        frames[:, 0] *= .03
        energy = np.abs(np.fft.rfft(frames * self.hamming, n=512)) ** 2
        banks = np.log(np.maximum(energy.astype(np.float32) @ self.filters, np.finfo(np.float32).eps))
        indices = np.arange(0, len(banks), self.shift)[:, None] + np.arange(self.window) - self.window // 2
        stacked = banks[np.clip(indices, 0, len(banks) - 1)].reshape(len(indices), -1)
        return (stacked + self.mean) * self.scale

    def transcribe(self, samples):
        speech = self.speech(samples)
        if speech is None:
            return ""
        features = self.features(speech)
        logits, = self.recognizer.run(None, {
            "x": features[None], "x_length": np.array([len(features)], dtype=np.int32),
            "language": self.language, "text_norm": self.norm})
        ids = logits[0].argmax(axis=1)
        keep = (ids != 0) & np.r_[True, ids[1:] != ids[:-1]]
        tokens = [self.tokens[i] for i in ids[keep]]
        if '<|nospeech|>' in tokens or '<|Speech|>' not in tokens:
            return ""
        result = ''.join(t for t in tokens if not t.startswith('<')).replace('▁', ' ').strip()
        # Exclude isolated filler sounds and empty punctuation.
        if len(re.findall(r'\w', result)) < 2 or re.fullmatch(r'[啊嗯呃哦唉哎哇哈诶噢唔呀。，！？、…\s]+', result):
            return ""
        return result
