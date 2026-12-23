# WhaleHands

桌面双目手部追踪工具箱。每只手输出 21 个三维关节，位置以米表示。适合桌面交互、捏合实验、Unity 原型和自有检测器的回放验证。

**0.1.0 预览版 2**　·　Python 3.10+　·　[MITNC-1.0 · 源码可用](LICENSE)　·　默认只与本机通信

## 先试六秒

下载完整源码并解压，双击 [demo/index.html](demo/index.html)。可拖动画面旋转视角、暂停、逐帧拖动或慢放。右手捏起小球，随后松开，遮挡一段时间后重新进入画面。数据由 [合成脚本](whalehands/synthetic.py) 和实际输出管线生成，页面不访问摄像头。图中每格 5 厘米，右侧曲线表示指尖间距。

## 启动 Python

在包含此 README 与 `pyproject.toml` 的目录运行以下命令。下载整个仓库时，先执行 `cd handtracking`。下面是 Windows PowerShell 命令，其他平台请将 `.venv\Scripts\python` 改为 `.venv/bin/python`。

```powershell
python -m venv .venv
.\.venv\Scripts\python -m pip install .
.\.venv\Scripts\python -m whalehands demo --serve
```

浏览器打开 [本地监视器](http://127.0.0.1:19762/)。发送器每秒生成 60 个合成帧，通过回环 UDP 端口 19761 发送。Ctrl+C 结束。仅看网页可加 `--no-udp`。实时网页显示骨架与测量值，带球的交互在 Unity 示例与离线页面中。下文的 `python` 指上面的虚拟环境解释器。

已经有 NumPy 时，可直接在手捕目录运行 `python -m whalehands demo`。本地源码可直接导入，单独安装 wheel 也能使用命令行。命令参数见 `python -m whalehands --help`。

## 按用途进入

| 目标 | 操作 |
| --- | --- |
| 接入 Unity | 从磁盘安装 [unity/package.json](unity/package.json)，导入 Catch，按 [Unity 步骤](unity/README.md) 运行 |
| 已有三维关节点 | 接入 [HandFilter](docs/tracking.md) 或 [完整输出管线](docs/protocol.md)，无需图像依赖 |
| 已有左右眼二维检测 | 向 [StereoTracker](docs/protocol.md) 提供校正后的同一时刻关键点 |
| 接自己的双目摄像头 | 按下面的实机流程，依次完成 [镜头标定](docs/board.md) 和 [桌面与玩家校准](docs/calibration.md) |
| 检查抖动、丢手和耗时 | 运行 `python -m whalehands bench` 或导入 [本地 JSONL](docs/replay.md) |

## 接真实双目

需要左右横向拼接、同一时刻采集的双目图。安装视觉依赖后，按[镜头标定步骤](docs/board.md)准备 `stereo.json`，再按 [MediaPipe 官方说明](https://ai.google.dev/edge/mediapipe/solutions/vision/hand_landmarker/python) 获取 Hand Landmarker 模型。下面假设两个文件都在个人目录 `$HOME/.whalehands/`，模型文件名为 `hand_landmarker.task`。请将设备号 0 换成实际设备号。只有明确提供 `--camera` 才会访问相机。

```powershell
python -m pip install ".[vision]"
# 完成标定并放好模型后再执行下面两条命令
python -m whalehands track --camera 0 --stereo "$HOME/.whalehands/stereo.json" --model "$HOME/.whalehands/hand_landmarker.task" --probe --frames 120
python -m whalehands track --camera 0 --stereo "$HOME/.whalehands/stereo.json" --model "$HOME/.whalehands/hand_landmarker.task" --profile "$HOME/.whalehands/desk.json" --calibrate --serve
```

1. **看视野**。先看 `--probe` 的有效双目手数。测试平放、向两侧移动、抬起、交叉。两眼都要能看清手部。输入是右目在前时加 `--swap-eyes`。左右手身份相反时加 `--swap-labels`。请在后续命令中保留选定的参数。
2. **双手平放**。从启动第二条追踪命令开始，手心向下，手腕自然分开，两手中指指向屏幕。留出两秒准备，接着保持不动，直到显示保存成功。工具至少采集 1.5 秒和 20 帧。样本不足、移动过大或双手角度不一致时会拒绝保存。默认关节到桌面偏移 11 毫米，可通过 `--palm-offset-mm` 调整。
3. **复用与换人**。下次启动去掉 `--calibrate`。只换人或座位，用 `--new-player` 再平放一次，替换当前玩家的中心与掌宽，保留桌面。要保留多位玩家，可先复制档案再对副本执行此命令。摄像头整体挪动需重新 `--calibrate`。若两目关系、分辨率或焦距改变，重新测量镜头并选用新档案路径。
4. **复核方向**。沿桌面滑动和抬手，核对坐标轴与位移。平放估计依赖手部几何与关节偏移，桌面高度有系统误差的可能。校准后将 `--calibrate --serve` 改为 `--check-motion lift`、`--check-motion slide` 或 `--check-motion forward`。每次从双手平放开始，看到 Move now 后用一只手沿指定方向移动约 10 厘米，保持到输出距离。可对照尺子检查位移与串轴量。详见 [运动检查](docs/calibration.md)。

使用录像时将 `--camera 0` 换为 `--video "$HOME/.whalehands/pair.avi"`。建议先跑 `--probe`。只有录像中恰好包含规定的双手平放步骤，才适合使用它做校准。运行时必须加载对应档案。默认档案位于 `~/.whalehands/profile.json`，内容为桌面坐标系、玩家几何和镜头配置摘要，不含图像。

## 算法范围

- 预览版命令行使用可选的双目关键点检测、极线匹配、双手身份跟踪、三角测量、骨长学习与关节约束。可加 `--refine` 尝试 D1 双目重投影修正。D1 也可接外部三维先验。
- 输出管线在腕部坐标系内分指平滑，保留短时失联标记，根据每只手掌宽设定不同的捏合与松开阈值。桌面与玩家转换保持米制比例。长时间丢失会清空手。
- 稀疏光流、双目局部匹配及手腕锚定作为 [独立组件](docs/tracking.md) 提供。默认命令行没有启用这些额外组件，也不包含神经网络训练器或预训练权重。
- 两眼缺少对应点时，画面边缘、交叉遮挡和单眼可见仍会漏检。当前实现优先拒绝缺少立体证据的深度。只用本机合成数据演示成功，无法保证某个实机的精度和帧率。

## 开发与验证

```powershell
python -m unittest discover -s tests
python -m whalehands bench
python -m whalehands demo --no-udp --fast --frames 360
```

缺少 OpenCV 时图像测试会跳过，缺少 uv 时 Python 包构建测试会跳过。完整测试需要视觉依赖和 uv 0.11.x。修改页面或合成轨迹后，用 `python -m whalehands.viewer` 重新生成离线示例。构建与隐私检查见 [发行说明](docs/release.md)。

## 许可

自有代码和演示采用 [MIT + NO CLAUDE 1.0](LICENSE)（MITNC-1.0）。第 2 条排除 Anthropic、其关联方及为其利益运行的相关系统。独立用户为自己的非 Anthropic 用途仍可自行选择工具。分发副本或实质性部分时须保留声明和许可条款，衍生作品也须遵守第 2 条。详见 [许可与来源](NOTICE.md)。

请勿将录制、手部轨迹、个人档案、私有模型或游戏资源放进发行包。
