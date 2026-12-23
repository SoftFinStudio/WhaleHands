# 桌面与玩家校准

让双目摄像头同时看清两只手、桌面和抬手后的活动区域。固定在显示器上方向下拍是一种可行的安装方式。把手从桌上抬到平时拿东西的高度，再向两侧移动。若其中一个镜头看不到指尖或手腕，先调整机位。校准无法补回视野外的观测。

| 发生了什么 | 需要更新的内容 |
| --- | --- |
| 初次使用 | 先准备双目标定，再拟合桌面和玩家 |
| 整套双目一起挪动，改变俯拍角度，或换了桌面 | 在左右镜头相对位置与成像规格保持不变时，重新拟合桌面和玩家 |
| 换人、换座位，机位和桌面不动 | 保留桌面，采集新玩家的双手位置和掌宽 |
| 更换镜头、改变两目间距、裁切或分辨率 | 先检查双目标定与新图像是否匹配，再拟合桌面和玩家 |

## 一次平放，两组参数

1. 把双手放在平常操作的位置，手心向下，手指自然伸直，中指朝屏幕，两手掌心左右相隔至少 7.5 厘米。手臂不要压在厚垫子或键盘上。
2. 保持静止，采集约 30 到 60 帧真实双目观测。排除预测补帧、短时保留的旧姿态和重复包。缺手时将该手的 21 个点全部标为 `NaN`，保留另一只手原来的槽位。
3. 同一批观测先拟合桌面，再拟合玩家。成功后再替换旧设置。重新拟合桌面时也要更新玩家，因为旧的掌心中心保存在旧桌面坐标系里。
4. 让玩家沿桌面左右滑动、朝屏幕平移，再竖直抬手。每次从自然手位单独出发，在终点停一下。一只手操作时，另一只手仍需留在画面内。

输入形状为 `(帧数, 2, 21, 3)`，顺序为玩家本人左手、右手。坐标来自校正后的左目相机，单位为米，X 向图像右方，Y 向下，Z 从相机指向场景。不要传屏幕像素、归一化关键点、单独以腕为原点的骨架或已经转换到桌面的点。关键点顺序采用腕点 0，拇指尖 4，食指尖 8，中指尖 12，食指到小指的掌指关节依次为 5、9、13、17。

```python
from whalehands.calibration import (
    CalibrationError, DeskFrame, PlayerProfile, fit_desk, fit_player,
    validate_motion,
)


def calibrate(flat_frames, strokes):
    desk = fit_desk(flat_frames)
    player = fit_player(desk, flat_frames)
    # strokes 可以为空字典，或分别给出 slide、forward、lift 三组观测
    checks = {
        kind: validate_motion(desk, player, samples, kind)
        for kind, samples in strokes.items()
    }
    return {"desk": desk.to_dict(), "player": player.to_dict()}, checks


def project(record, hand_cv, side):
    desk = DeskFrame.from_dict(record["desk"])
    player = PlayerProfile.from_dict(record["player"])
    hand = player.transform(desk.transform(hand_cv))
    close_m, release_m = player.pinch_thresholds(side)
    return hand, close_m, release_m
```

实时程序只需在校准成功或读入配置时创建一次对象，后续每帧重用。拟合、验证或反序列化失败会抛出 `CalibrationError`，调用者应继续使用上一次有效设置。库不启动相机，也不写入磁盘。

### 只换玩家

```python
def switch_player(record, new_flat_frames):
    desk = DeskFrame.from_dict(record["desk"])
    candidate = fit_player(desk, new_flat_frames)
    return {**record, "player": candidate.to_dict()}
```

换人时先松开已抓取的物件，清空上一个玩家的捏合状态、运动滤波和检测器保留的个体尺度。重新采样后再启用交互。可将不同机位和玩家配置分别保存在本地。导出项目时请排除个人配置与手部录像。

## 看懂结果

- `desk.transform(points)` 支持任意以三维坐标结尾的数组。输出与 Unity 桌面一致，X 向玩家右侧，Y 向上，Z 朝向屏幕。保留负高度便于检查穿桌偏差。
- `player.transform(desk_points)` 只在 X、Z 方向减去玩家的自然手位，保留实际高度和位移比例。双手自然中心位于桌面正上方，掌骨关节正常略高于桌面。
- `player.width_m("Left")` 和 `player.width_m("Right")` 分别取每手第 5 到 17 号关节的直线距离。`palm_width_m` 是两手均值。每手闭合阈值采用掌宽的 30%，限制在 12 到 30 毫米之间。张开阈值为闭合阈值的 1.5 倍。按拇指尖和食指尖之间的距离做有状态的开合判断。
- `validate_motion` 选择沿指定轴位移较大的手。每组都从低手位开始，建议移动 8 到 12 厘米。返回的 `distance_m` 是首尾有效区段的位移，`cross_m` 是偏离主轴距离的第 90 百分位，`frames` 是有效双手帧数。左右滑动允许任一方向，向前和抬高手势需要正向移动。这一步不会改变灵敏度。

## 误差与限制

拟合至少需要 12 对有效观测，有效双手帧占比至少 70%。先按时间取各关节的中位数，再用截尾平面拟合减弱离群点的影响。算法根据掌骨与桌面的估计距离向下偏移，默认 `palm_offset_m=0.011`。这项估计会受到手掌厚度、手指弯曲和检测器偏差影响。

`desk.rms_m` 反映保留关节点与拟合平面的距离均方根，无法衡量桌面绝对高度误差。即使两手同时悬空、一起偏向同一方向，也可能得到较小的残差。请结合滑动和抬手检查。当前库使用双手的三维点，未叠加桌垫纹理或深度图。拟合成功只说明这批样本通过了几何检查，实际可用范围仍取决于两目重叠视野、遮挡与检测稳定性。

在仓库根目录运行合成几何测试，无需硬件。

```sh
python -B -m unittest discover -s tests -p test_calibration.py -v
```
