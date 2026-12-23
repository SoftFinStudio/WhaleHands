# 手部追踪接口

已经有两只手的三维关节点时，先用 `HandFilter`。如果还能提供成对的校正图像和二维检测，可以使用后面的光流、视差与 Hybrid 融合模块。两个入口都需要上游提供关键点。

## 直接过滤三维点

下面的例子只依赖 NumPy。请在项目根目录运行。

```python
import numpy as np
from whalehands.tracking import HandFilter

track = HandFilter(hold_s=0.10)
points = np.zeros((21, 3))
points[:, 2] = 0.54
points[1:, 0] = np.repeat(np.linspace(-0.04, 0.04, 5), 4)
points[1:, 1] = np.tile([-0.06, -0.09, -0.11, -0.13], 5)

initial = track.update(0.00, {"Right": points})["Right"]
held = track.update(0.04, {})["Right"]
assert held.coast and np.isclose(held.score, 0.6)
assert track.update(0.11, {}) == {}

back = track.update(0.13, {"Right": points + [0.20, 0, 0]})["Right"]
assert not back.coast
assert np.isclose(back.joints[0, 0], 0.20)
```

每帧调用一次 `update(t, hands)`。左右手共享同一个严格递增的采集时间，单位为秒。检测结果为空时也传入 `{}`，让旧手按时退场。

- `Left` 与 `Right` 指使用者自己的左右手。点阵是左目校正相机坐标系下的 `(21, 3)` 米制坐标，X 向右、Y 向下、Z 朝相机前方。先过滤再变换到桌面坐标。
- 第 0 点是手腕。后续每四点从指根排到指尖，依次为拇指、食指、中指、无名指、小指。输入身份应已确定，滤波器不会根据左右画面位置改名。
- 键名、形状或时间无效会引发 `ValueError`。任一点含非有限数值或深度小于等于零，整只手按当帧缺失处理。上游仍需检查姿态和测深是否合理。
- `TrackedHand.joints` 为单独分配的浮点数组。`coast=True` 表示仅短时保留最后一次有效姿态，此时应暂停触发新的抓取、投掷等手势。`score` 只表示数据新鲜度，有效观测为 1，短暂失联时线性衰减。默认满 100 毫秒即移除该键。`hold_s=0` 可关闭保留。
- `reset("Left")` 只清空左手。`reset()` 清空双手及时间基准，适合重播、更换使用者或改变相机配置。

腕部沿用带速度门限、突跳软限幅和急反向保护的 One Euro 滤波。新的轻量接口调整了参数，在腕部坐标系中按手指独立平滑，避免刚性位移把指尖拖长。偏离过大的单帧腕点需要下一次相近观测确认。快速真位移也可能多等一帧。该入口不做绝对测深或骨长约束，也不会调用图像模块。

## 处理双手交叉

`from whalehands.tracking import PairHistory` 后按左目图像宽度构造 `history = PairHistory(width)`。每帧调用 `slots, resets = history.resolve(t, hands, matches, proposal, evidence)`。由调用方先完成双目配对，四个列表按左目检测顺序对应，长度为 0、1 或 2。

| 参数 | 含义 |
| --- | --- |
| `hands` | 每项提供 `.points`（左目校正像素，形状为 21×2）、`.label` 和 `.score`（0 到 1） |
| `matches` | 同格式的右目检测，缺失时该项填 `None` |
| `proposal` | 当帧的初始身份分配。检测两只手时应各占一个身份 |
| `evidence` | 左右手分类的有符号支持度。右手为正，左手为负，可将两眼分别带符号的分数相加 |

`slots` 中的 `None` 表示暂时拒绝这一项。`resets` 是需要清除旧轨迹再接收新观测的身份集合，可逐个传入 `track.reset(side)`。不要用屏幕左右排序重新覆盖分配结果。长时间完全遮挡、两眼持续给出相同的错误身份或两人同时伸手时，关联可能失败。见 [交叉、遮挡与重入测试](../tests/test_tracking_association.py)。

## 进一步利用双目图像

[可运行的完整示例](../tests/test_tracking_stereo.py) 使用带纹理的合成平面，以 60 Hz 更新图像、20 Hz 输入关键点，验证了从像素位移到腕点再到指骨融合的路径。它依赖 OpenCV 和 NumPy。要换成自己的输入，可按以下顺序接入。

1. 用自己的相机标定构建 `whalehands.vision.stereo.StereoRig(path)`。追踪器使用 `rect_intrinsics` 中的 `fx, fy, cx, cy`（像素）、`baseline_mm`（毫米）、`size`（宽、高）和 `v_offset`（像素）。双目曝光应同步，左右顺序和分辨率必须与标定匹配。
2. 对已经校正的图像直接调用 `palms = RigidStereoPalmTracker(rig)` 的 `palms.step_frame(left_bgr, right, t)`，每帧只调用一次。左图必须提供 BGR，右图可为 BGR 或灰度。若图像尚未校正，可用 `StereoImages(rig).prepare(left_bgr, right_bgr)`，返回顺序是 **左彩色、右灰度、左灰度**。第三项传到 `step_frame` 的 `left_gray` 参数。复用同一实例，结束时调用 `close()`。
3. 检测到某只手时，调用 `palms.fuse_left_scout(side, left_uv, left_bgr, right, t, pts_r_rect=right_uv, scout_ts=captured)`。二维点阵均为校正后的像素坐标。图像和 `t` 对应当前帧，`captured` 是检测图像的真实曝光时间。首次成功初始化后，在下次 `step_frame` 获取活动腕点。失联期间可用 `freeze_slots` 暂停指定手，超时调用 `palms.deactivate(side)`。这个底层模块没有自动退场计时器。
4. 每只手各用一个 `FingerMotion(rig)`。有观测时调用 `observe(captured, left_uv, right_uv, relative_z, wrist_at_capture, prior_joints)`。`relative_z` 是以图像宽度归一化的相对深度向量，长度为 21。缺失时跳过这次观测。`prior_joints` 是已对齐相机方向的米制三维骨架，可减去第 0 点转为腕部相对坐标。异步检测可从 `palms.slots[side].lookup_wrist3d_at(captured)` 查询采集时刻的腕点。
5. 将相对骨架移到本帧腕点，调用 `FingerMotion.apply` 修正指骨方向。新方向沿用输入骨长。只有连续可靠的位移允许短程预测，最多 9 毫米，可在构造时传入 `prediction_ms=0` 关闭。若提供桌面原点和朝向手部的单位法向量，接近桌面时会减弱沿法向的预测。
6. 每只手各用一个 `StereoWristAnchor(fx, rig=rig)`，把 `palms.gray_pair`、腕部像素和视差、三维位姿及最近的双目关键点传给 `adjust`。用返回腕点减去当前骨架第 0 点，再将同一个差值加到所有关节，保持捏合间距。换人或重建身份时一并重置指骨和腕点历史。

相机倾斜角由后续桌面坐标变换处理。跟踪仍要求手在左右相机的共同视野内。腕掌追踪的深度范围约 0.16 至 1.15 米，另有限定像素视差的条件。部分阈值按像素或帧数设置，低帧率、小分辨率或不同基线下需要重新验证。肤色掩膜、低纹理、强背光、袖口遮挡和桌面反光都可能降低匹配质量。图像融合用时间对齐与独立观测来抑制漂移，无法保证所有场景都消除漂移。

## 来源和验证

| 模块 | 保留的算法 |
| --- | --- |
| `hand_association.py` | 短时身份历史、轨迹预测、交叉和遮挡处理 |
| `rigid_palm.py`、`_one_euro.py` | 原腕掌模块中的 Lucas–Kanade 光流、归一化互相关视差、延迟观测纠偏和腕部滤波 |
| `hybrid_motion.py` | 指骨方向融合、掌部小角度配准、位移预测 |
| `wrist_anchor.py`、`wrist_reference.py` | 局部双目运动核验、转腕保护、独立腕点参考和时间对齐 |
| `stereo_images.py` | 从原双目图像预处理模块提取的并行重映射和灰度转换 |
| `filter.py` | 新增的米制三维点接口、逐指平滑和短时丢失处理 |

在项目根目录运行 `python -m unittest discover -s tests -p "test_tracking*.py"`。缺少 OpenCV 时会跳过图像相关测试。所有样本由测试生成，测试结果不代表真实用户和相机的精度。
