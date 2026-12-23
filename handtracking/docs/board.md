# 双目相机标定

用打印的 ChArUco 棋盘测量左右镜头的内参、畸变与相对位置。工具离线读取本地图片，不访问摄像头，也不会自动替换当前配置。需要安装带有 `cv2.aruco.CharucoDetector` 的 OpenCV。

## 1. 打印棋盘

在包含 `pyproject.toml` 的手捕目录执行。使用[已安装视觉依赖的 Python](../README.md)。示例把棋盘、原始图与标定结果放在仓库之外的个人目录。

```sh
python -c "from pathlib import Path; (Path.home()/'.whalehands'/'pairs').mkdir(parents=True, exist_ok=True)"
python -m whalehands.board generate --output "$HOME/.whalehands/board.svg"
```

将 SVG 以 A4 横向、实际大小或 100% 打印。关闭页眉、页脚、强制边距和自动适应纸张。粘在平整硬板上，避免翘曲、反光和折痕。

默认棋盘为 7 × 5 格，每格边长 30 毫米，黑白区域总尺寸 210 × 150 毫米，标记字典为 `DICT_5X5_100`。先量底部 100 毫米的尺条，再量完整棋盘的宽度除以 7、高度除以 5。若横纵比例一致但打印有整体缩放，在标定时填入实测的单格边长。若横纵比例不同，请重新打印。生成工具支持用 `--square-mm` 选择 10 至 32 毫米的格子，标记按比例缩放。

## 2. 采集同步图

1. 固定好左右镜头。使用与运行时相同的原始分辨率、焦距、裁切和对焦设置，保留未经校正、未镜像的同步画面。
2. 每张图片横向等宽拼接左目和右目。每目为 1280 × 960 时，整张图应是 2560 × 960。将同一次采集的图片放入刚才创建的 `$HOME/.whalehands/pairs/` 目录中。工具读取该目录第一层的 PNG、JPG、JPEG 和 BMP。
3. 拍摄时让棋盘覆盖视野中心和四角，改变距离、左右偏转与俯仰角，每次停稳再拍。不要用同一姿势连拍来凑数。两眼要看见足够多的相同角点。
4. 至少提供 12 张不同的双目拼图，建议 25 张以上。底层求解至少需要 8 组可用图，每组左右眼共同识别出至少 8 个角点。

## 3. 求解并复核

```sh
python -m whalehands.board calibrate --input "$HOME/.whalehands/pairs" --output "$HOME/.whalehands/stereo.json" --square-mm 30
```

若图片左半边保存的是右目，追加 `--swap`。工具针对左右水平排列的双目摄像头，不会自动推断镜头顺序。输出路径必须是新文件。若已有设置，先写到 `$HOME/.whalehands/stereo-candidate.json` 再比较，切勿直接替换仍在使用的配置。

查看 `image_size` 是否与每只眼的原始分辨率相同，`baseline_mm` 是否接近两个镜头光心的实际间距。平移向量 `T` 的单位是米。重投影均方根误差 `rms_stereo` 以像素计，超过 1 像素会提示检查同步、图像清晰度和棋盘覆盖。较小的误差无法弥补错误的格子尺寸。请另拍一组图，核对已知物体的实际长度。

双目标定通过后，继续[桌面和玩家校准](calibration.md)。只改变整套相机的安装高度或倾角时，通常只需重新标定桌面与玩家。更换双目设备或改变两目相对位置时，应重新采集棋盘图。

## 无相机验证

```sh
python -B -m unittest discover -s tests -p test_board.py -v
```

测试从 SVG 矩形还原棋盘，合成 18 对不同视角的同步图，按 65 毫米基线检查求解。合成图只在测试临时目录内生成。请勿用合成标定文件驱动实际摄像头。
