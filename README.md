# WhaleHands · 桌面三维手捕

**用一台双目摄像头，隔空拎起游戏里的大肥鱼。** 松手前，记得把她放低一点。

[![点开观看《我把手伸进了游戏里》。真人手势与屏幕同步，21 个三维关键点驱动 Unity 抓取，角色从两个高度松手时的落地反应不同。](https://raw.githubusercontent.com/SoftFinStudio/WhaleHands/c2f89184cc2db58fbbf93293ff8010023dec9067/whalehands.webp)](https://softfinstudio.github.io/WhaleHands/)

**[▶ 看正片《我把手伸进了游戏里》](https://softfinstudio.github.io/WhaleHands/)**　2 分 35 秒 · 作者解说 · 1080p60

[下载正片 · 50 MB](https://raw.githubusercontent.com/SoftFinStudio/WhaleHands/0a744c4e2d5daba4354871ec21f441ae4ab5999e/whalehands-film.mp4)　·　[下载 25 秒无声版](https://raw.githubusercontent.com/SoftFinStudio/WhaleHands/c2f89184cc2db58fbbf93293ff8010023dec9067/whalehands-demo.mp4)　·　[手捕实现](handtracking/README.md)　·　[Unity 抓放代码](Game/Assets/ArPet/Whale/Study/StudyCarry.cs)

*Stereo hand tracking for Unity. Reach out, pick her up and watch how the landing changes with release height.*

WhaleHands 从双目画面中还原每只手的 **21 个三维关键点**。Python 将它们映射到以桌面为基准的米制坐标系，再通过 UDP 发送给 Unity。这样，向前伸手可以够到她，向上抬手就能把她拎起来。

动图开头把同一镜头里的手和屏幕并排慢放。接着是另一段抓取的骨架与游戏同步回放。最后两次松手时，她的脚底分别离地 **1.4 厘米**和 **18.2 厘米**。在正片里可以直接跳到三维手捕这一章，看捏合、抬手和松开怎样改变她的动作。

画面来自《大肥鱼的书房》完整工程。这里提供手捕预览版和游戏交互源码，角色、场景与模型权重需自备。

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
