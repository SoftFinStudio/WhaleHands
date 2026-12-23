# WhaleHands

**把手伸向屏幕，再往上抬。** 对屏幕上的光标来说，这两下可能很像。放到桌面的三维坐标里，一下改变前后距离，一下改变高度。于是松开手指时，角色能知道自己离地还有多高。

WhaleHands 是一套桌面双目手部追踪工具。它把左右眼关键点转换成每只手 21 个三维关节，用米表示位置，再把关节状态交给 Unity。仓库还公开了《大肥鱼的书房》的自有运行时代码。

*Stereo hand tracking for desktop interaction. Python tracking, a Unity receiver and the interaction code from Whale Study. Bring your own art, audio and models.*

## 先试六秒

下载并解压源码，双击 [handtracking/demo/index.html](handtracking/demo/index.html)。拖动旋转视角，看右手捏起小球、抬高、松开。暂停后从侧面观察，比较手指往前伸和往上抬时的位置。每格代表 5 厘米。

这个离线示例使用[程序生成的双手](handtracking/whalehands/synthetic.py)，不打开摄像头。它用于检查交互流程，不能衡量你的设备精度。

## 从哪里开始

| 想做的事 | 从这里开始 |
| --- | --- |
| 只使用手捕 | [Python 安装、实时监视器和输入接口](handtracking/README.md) |
| 接双目摄像头 | [双目标定](handtracking/docs/board.md) → [桌面校准、换人和位移复核](handtracking/docs/calibration.md) |
| 自己接检测器或引擎 | [滤波与跟踪](handtracking/docs/tracking.md) · [坐标和 UDP 协议](handtracking/docs/protocol.md) |
| 空 Unity 工程试抓取 | [独立 Catch 示例](handtracking/unity/README.md) · [书房手势预览](Game/README.md) |
| 看游戏里怎么接住手势 | [抓放、落地、回球、喂饭、动作与对白](Game/README.md) · [素材接口](Game/RESOURCES.md) |

### 在本机发送合成手势

在仓库根目录运行以下命令，要求 Python 3.10 或更高版本。

```sh
cd handtracking
python -m venv .venv
```

Windows PowerShell 继续运行

```powershell
.\.venv\Scripts\python -m pip install .
.\.venv\Scripts\python -m whalehands demo --serve
```

macOS 或 Linux 使用 `.venv/bin/python`。打开 [本机监视器](http://127.0.0.1:19762/) 看实时关节。Unity 接收器使用本机 UDP 19761。只看网页可在最后加 `--no-udp`。

## 公开范围

- `handtracking/` 是手捕预览版。可选的相机检测需要使用者另行安装依赖和准备模型。这里的公共管线不包含 WiLoR、MANO、模型权重或内部训练流程。遮挡、视野边缘和校准质量会影响实机效果。
- `Game/` 包含 Unity C#、ShaderLab、HLSL 和可选的本机语音转写代码。移除了原角色、场景、动画、音频、专用资源包和个人配置。空场景可运行手势预览。要重建完整游戏，请接入自己的素材。
- 两套演示都可独立于云端聊天使用。完整游戏的可选聊天会向 DeepSeek 发送文字和相关上下文，详见[数据流说明](Game/README.md)。请勿提交录像、原始手势、标定、凭据、模型或个人档案。

## 许可与贡献

本仓库的自有代码以 [MIT + NO CLAUDE 1.0](LICENSE) 公开源码，许可标识为 `LicenseRef-MITNC-1.0`。请阅读第 2 条关于排除对象、适用范围和独立用户的条款。第三方依赖沿用各自许可。参见[来源与分发范围](NOTICE.md)和[本机验证指南](CONTRIBUTING.md)。
