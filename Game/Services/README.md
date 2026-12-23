<!-- SPDX-License-Identifier: LicenseRef-MITNC-1.0 -->
# Unity 的可选本机语音转写

打字聊天可直接使用 Unity 客户端。需要用语音时，启动器为这一局游戏开一个本机语音服务。它只做 WAV 到文字的转写，模型在 CPU 上运行。游戏中的聊天和联网搜索由 Unity 的 `StudyDeepSeek` 单独处理。提交语音后，客户端可能把转写文字连同聊天上下文发给所配置的服务商。

## 无模型自测

在本目录使用 Python 3.10 及以上版本，建议配合独立虚拟环境。测试使用全零样本、替身识别器和随机分配的本机端口，不需要玩家录音、摄像头、麦克风、API 密钥或模型。

```sh
python -m pip install "numpy>=1.24"
python -B -m unittest -v test_voice
```

## 接入自己构建的 Windows 游戏

1. 安装 CPU 推理依赖 `python -m pip install onnxruntime`。
2. 在仓库外准备可合法使用、来源可信的 ONNX 文件和词表。对应目录结构如下。
3. 将命令里的占位路径换成你自己构建的 Unity 玩家程序路径和模型目录。只运行可信的本地程序。

```text
speech-models/
  silero/
    silero_vad.onnx
  sensevoice-onnx/
    model.int8.onnx
    tokens.txt
```

```powershell
python launch_study.py --player "..\..\Build\Game.exe" --models "..\..\speech-models"
```

`whale_asr.py` 适配 16 kHz Silero 模型的 `input`、`sr`、`h`、`c` 输入，状态张量形状为 `(2, 1, 64)`。SenseVoice 使用 `x`、`x_length`、`language`、`text_norm` 四个输入，需包含 `neg_mean`、`inv_stddev`、`lfr_window_shift`、`lfr_window_size`、`lang_zh`、`with_itn` 元数据，词表每行最后一列是数字 ID。其他导出格式可能需要调整适配器。模型缺失、依赖缺失、端口被占用或识别器启动超时，启动器会关闭子进程并以打字模式启动游戏。

## 接口与数据

- `launch_study.py` 在每次启动时生成新令牌。仅收到本次子进程的就绪消息后，才通过 `WHALE_VOICE_TOKEN` 环境变量交给游戏。关掉游戏后，启动器关闭语音服务。
- `whale_transcribe.py` 只监听 `127.0.0.1:17866`，由 `StudyVoice` 携带 `X-Whale-Token` 请求。禁止浏览器跨站调用，不要将端口转发到公网。
- `GET /health` 返回 `state=ready` 和 `asr=true`。`POST /voice` 要求 `Content-Type: audio/wav`、明确的 `Content-Length` 和最多 30 秒的 16 kHz 单声道 PCM16 WAV。正常响应为 `state=done` 和 `text`，无有效语音时返回 `state=empty`。
- 转写代码不保存音频、转写结果或请求日志，也不需要聊天密钥。当前仓库不提供游戏可执行文件、模型、录音、角色卡、个人配置、桌面助手或文件管理工具。NumPy、ONNX Runtime 和自备模型分别适用各自的条款。
