# 关键点回放与离线基准

在项目根目录执行 `python -m whalehands bench` 即可完成合成基准。它不读摄像头，不写文件，也不发送网络数据。安装命令行入口后也可直接使用 `whalehands bench`。

## 生成一个可回放的样本

以下脚本在新建的临时目录生成约六秒的合成轨迹和相匹配的合成桌面档案，末尾打印目录。真实记录需要对应相机和用户的档案。

```python
import json
from pathlib import Path
import tempfile

from whalehands import synthetic

folder = Path(tempfile.mkdtemp(prefix="whalehands-"))
synthetic.profile().save(folder / "profile.json")
with (folder / "hands.jsonl").open("w", encoding="utf-8") as stream:
    for i in range(360):
        t = i / 60
        hands = {side: p.tolist() for side, p in synthetic.sample(t).items()}
        print(json.dumps({"t": t, "hands": hands}, allow_nan=False), file=stream)
print(folder)
```

将下面的 `<folder>` 替换为刚才打印的目录。第一条命令测过滤耗时。第二条命令还会应用桌面变换、个人档案和捏合判断，跳过等待并关闭 UDP。

```sh
python -m whalehands bench "<folder>/hands.jsonl"
python -m whalehands replay "<folder>/hands.jsonl" --profile "<folder>/profile.json" --fast --no-udp
```

按原时间播放时去掉 `--fast`。要同时观看本机面板，加 `--serve`，然后打开命令打印的本机地址。保留 `--no-udp` 可避免向其他应用发送关节坐标。

## 输入协议

每行一个 UTF-8 JSON 对象，可带 BOM。用 `{"t": 1.3, "hands": {}}` 表示本帧完全失去检测。有关节时，`hands` 内填入 `Left`、`Right` 或两者，每个值为 21 行 3 列数字。使用校正后的左目相机坐标，单位米。轴向和关节顺序见[追踪接口](tracking.md)。不要将已经变换到桌面坐标的 UDP 消息直接送入此入口。

- `t` 是严格递增的秒数。文件内自动减去第一帧时间，保留帧间隔。每个文件独立计时并重置滤波器。
- `from whalehands.replay import read_frames` 后迭代 `read_frames(path)` 能逐帧读取 `(t, hands)`。空行跳过，无效输入按行号报错。
- 兼容旧版嵌套记录。以 `output.t` 为准，遇到重复的整数 `output.i` 只取第一条。依次读取 `output.hands` 列表中每项的 `slot` 和 `pts3d`。标记为 `coast` 的手会移除，避免把之前的保留值算成新测量。该帧无有效手时仍保留时间。如果旧日志已经保存过平滑后的三维点，再过滤的结果仅能评价这个输入上的后处理。
- 一行都没有的文件会导致基准报错。不给文件参数才使用合成序列。

## 读懂基准摘要

`python -m whalehands bench first.jsonl second.jsonl` 会输出一行汇总 JSON。摘要不含路径、原时间戳、图像或关节坐标。建议把个人录制文件、相机标定及用户档案保留在项目目录之外。

| 字段 | 统计口径 |
| --- | --- |
| `sessions` 与 `input_frames` | 独立序列数量和去重后的总输入帧数，包含没有手的帧 |
| `both_observed_ratio` | 实际输入有双手的帧占比 |
| `both_output_ratio` | 过滤后包含双手的帧占比，计入短时保留的手 |
| `coast_frames` | 至少一只手处于保留状态的帧数，包括过滤器暂时拒绝突跳的帧 |
| `short_gaps` 与 `long_gaps` | 每只手分别统计，在两次观测之间至少缺一帧的完整区间。前后观测相距小于 100 毫秒计为短缺口。开头、结尾不完整的区间不计 |
| `bridged_short_gaps` | 所有缺失帧均保留了该手且恢复帧接受了新观测的短缺口数 |
| `filter_ms` | 仅计每次 `HandFilter.update` 的毫秒数，中位数和第 95 百分位。不含读取、解析、图像检测、渲染、网络或人为等待 |
| `static_wrist_rmse_mm` | 仅在合成序列上计算。双腕相对于固定真值的三维欧氏误差均方根，单位毫米 |

合成基准以 60 Hz 生成 540 帧。前 180 帧固定姿势，两手各自叠加每轴标准差 2 毫米的高斯平移扰动，随机种子固定为 42。舍弃开头 12 帧后计算静态误差。其余 360 帧包含捏合、抬手、移动、短暂遮挡和较长遮挡。耗时随硬件与负载变化。实录若没有外部真值，双手输出占比与短缺口接续都不能衡量三维精度。
