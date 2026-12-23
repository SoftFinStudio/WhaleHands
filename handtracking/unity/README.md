# WhaleHands for Unity

用本机 UDP 接收手部关节和捏合状态。可以先用合成双手试跑 Catch，整个过程无需打开摄像头。包只包含运行时接收器和可选示例，不包含 Python 后端或模型。

## 三步运行 Catch

1. 打开空白 3D 工程。在 Package Manager 选择 **Install package from disk…** 或 **Add package from disk…**，选中本目录的 `package.json`。在 WhaleHands 的 **Samples** 页签导入 **Catch**，保留其 `Resources` 目录。
2. 在空白场景新建空对象，保持默认变换，添加 **WhaleHands Playground**，然后进入 Play。接收器会自动添加。示例在运行时创建观察相机、桌面和球。看到 `Waiting for UDP` 后再启动发送端。
3. 按手捕目录的 README 准备 Python 环境，在其 `pyproject.toml` 所在目录运行以下命令。保持 Unity 游戏窗口运行。按 Ctrl+C 结束循环。

```sh
python -m whalehands demo
```

绿手代表左手，蓝手代表右手，橙色标记拇指与食指指尖。每格 5 厘米。合成右手会在圆圈附近捏住球、向左上方移动、松开。球落下弹跳，停稳后滚回圆圈，可连续抓取。右下角 **Reset ball** 可立即复位。

用实时数据时，先张开手指，把拇指与食指的中点移到距球心 5.6 厘米以内，再捏合。保持捏合可移动球，松开时球保留手的速度。进入画面时已经捏住、信号暂时丢失或切换发送端，都需要先张开再捏合。这样恢复信号时不会误抓。

## 在自己的场景里接入

只需安装包，无需导入 Catch。直接添加 `WhaleHandsReceiver` 即可。使用自定义程序集时添加对 `WhaleHands.Runtime` 的引用。以下脚本放在 `FingerMarker.cs`，挂到桌面原点的空对象上，把子物体拖到 `marker` 字段。运行时子物体会跟随右手食指尖。

```csharp
using UnityEngine;
using WhaleHands;

[RequireComponent(typeof(WhaleHandsReceiver))]
public class FingerMarker : MonoBehaviour
{
    public Transform marker;
    WhaleHandsReceiver input;

    void Awake() => input = GetComponent<WhaleHandsReceiver>();

    void LateUpdate()
    {
        var hand = input.Right;
        marker.gameObject.SetActive(hand.CanInteract);
        if (hand.CanInteract)
            marker.localPosition = hand[TrackedHand.IndexTip];
    }
}
```

坐标以米为单位，桌面为 Y = 0。X 正方向指向玩家右侧，Y 向上，Z 向显示器。按每个 Unity 单位一米使用即可。关节顺序从手腕 0 开始，拇指 1–4、食指 5–8、中指 9–12、无名指 13–16、小指 17–20，各指从掌侧到指尖。

| 接口 | 用法 |
| --- | --- |
| `Left`、`Right` | 两个持续复用的 `TrackedHand` 对象。需要保存上一帧时，复制所需坐标或布尔值。 |
| `Present`、`Score` | 当前帧是否包含这只手，及其 0–1 置信度。手缺失时立即清空旧关节和状态。 |
| `Coasting`、`CanInteract` | 短暂失跟时，发送端可能仍给出关节。此时可绘制骨架，交互应暂停。只有当前手存在、未失跟且分数大于零时才能交互。 |
| `Pinching`、`PinchPoint` | 是否有效捏合，以及拇指尖和食指尖的中点。 |
| `Listening`、`Connected` | 前者表示成功绑定端口，后者表示近期收到了有效帧。即使双手离开画面，空帧也能保持连接。 |
| `Sequence`、`SampleTime`、`Rejected` | 发送端序号、会话秒数和接收器累计拒包数。 |
| `FrameReceived` | 主线程每接收一份有效帧触发一次，含空帧。需要识别短暂捏合时用此事件，每次渲染可收到多帧。 |
| `StreamLost` | 超时、禁用或确认切换来源时，清空手状态后触发。用于松开物体和清除速度。 |

## 连接与排查

- 默认监听 `127.0.0.1:19761`，只接受本机 IPv4 UDP。每端口只运行一个接收器和一个发送端。改端口时，在进入 Play 前设置接收器的 `Port`，并给发送命令附加相同的 `--port` 参数。
- `UDP unavailable` 表示接收器未能监听，请检查控制台和端口占用。`Waiting for UDP` 表示尚未收到有效帧，或距上帧已经超过 `Timeout`，默认 0.25 秒。`HOLD` 表示当前只显示手，禁止抓取。
- 每个数据报承载一个 UTF-8 JSON v1 帧，最多 16 KiB、两只手。每手 21 组 XYZ 平铺为 63 个数，单坐标绝对值不超过 10 米。同一会话丢弃重复序号、旧帧与倒退的时间戳。发送端换端口立即视为新来源。同端口重启通过起始序号和时间回退识别，无法判定时等待超时后恢复。回环端口没有身份认证，仅搭配可信的本机发送端使用。
- 包清单最低版本为 Unity 2021.3。已在 Windows 的 Unity 6000.3.30f1、内置渲染管线和独立播放器上验证。其他版本与渲染管线尚未实测。WebGL 不支持本机 UDP。

## 许可

包与示例采用源码可用许可 [MITNC-1.0](LICENSE.md)。第 2 条排除 Anthropic 及有关主体，保留独立用户为自身非 Anthropic 用途选择工具的权利。分发时请一并保留许可全文，衍生作品也须遵守第 2 条。
