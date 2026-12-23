# 关键点与本机协议 v1

## 输入

三维输入采用校正后左相机坐标，X 向图像右，Y 向下，Z 向前，单位米。每只手的 21 个点按腕点 0、大拇指 1–4、食指 5–8、中指 9–12、无名指 13–16、小指 17–20 排列。手指关节从根部向指尖。Left 和 Right 指玩家自身的左右。时间戳以秒计，单一输入流中严格递增。没有手的帧也要提交。

```python
from whalehands import synthetic
from whalehands.pipeline import Pipeline, encode

out = Pipeline(synthetic.profile())
for i in range(360):
    t = i / 60
    packet = out.frame(t, synthetic.sample(t))
    payload = encode(packet)
```

已有二维检测时可调用 `whalehands.vision.solve.StereoTracker`，无需导入 MediaPipe。每眼传入 0 到 2 个带 `points`（21×2，校正后的像素）、`label` 和 `score` 的对象，可选 `world` 是米制手部局部先验。双目需已校正为同焦距、同主点、横向基线，左目像素横坐标减右目为正。相机内参应含 fx、fy、cx、cy、width。下列为逐帧调用顺序。

```python
from whalehands.vision.solve import StereoTracker
from whalehands.pipeline import Pipeline

def stream(intrinsics, baseline_m, profile, detections):
    tr = StereoTracker(intrinsics, baseline_m, profile.desk, refine=False)
    pipe = Pipeline(profile)
    for t, left, right in detections:
        joints, resets = tr.update(t, left, right)
        for side in resets:
            pipe.forget(side)
        yield pipe.frame(t, joints)
```

可选的 `whalehands.vision.d1.D1Refiner(fx, fy, cx, cy, baseline_m, width)` 每只手使用独立实例。调用 `refine(joints_cv, left, right)` 得到修正后的 21×3 相机坐标。右目可传 None，单目不能恢复丢失的深度。换人或输入源变化时重新建立所有有状态对象。

## 输出

默认 UDP 目标为 `127.0.0.1:19761`。每帧一个 UTF-8 JSON 数据报。以下是合法的空帧。

```json
{"v":1,"seq":42,"t":0.7,"hands":[]}
```

| 字段 | 含义 |
| --- | --- |
| v、seq、t | 版本 1、会话内从 0 递增的序号、采样秒数 |
| hands | 0–2 个手对象，按 side 取手，禁止依赖下标 |
| side | Left 或 Right |
| joints | 桌面空间的 63 个有限数，按 x0,y0,z0 到 x20,y20,z20 排列，单位米 |
| pinch | 拇指与食指已闭合，使用掌宽比例及松开滞回 |
| coast | 短时失联或异常点被拒绝，保留上次位置。此时 pinch 为 false，禁止触发新手势 |
| score | 新测量为 1，保留期间线性衰减至 0。仅反映新鲜程度，无法表示检测精度 |

桌面 X 向玩家右，Y 向上，Z 从玩家指向显示器，原点在校准时双掌中心下方的桌面。单位与 Unity 默认米制一致。手重新出现时，建议先等待松开再允许抓取。接收端超过时限没有数据，应主动清空状态。

`--serve` 可单独开启 127.0.0.1 的 HTTP 监视器。仅有根页面与最新骨架 `/frame.json`，不保存历史记录。使用 `--no-udp` 可以关闭 UDP。两者都仅用于受信任的本机环境，其他本机进程也可能访问这些端口。
