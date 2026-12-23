# 大肥鱼的书房 · Unity 交互源码

从双目追踪到指尖接触，这里保留了游戏运行时的核心逻辑、共享玩具代码、着色器和独立语音转写服务。可以在空场景中看手势、检查抓放，再把交互接到自己的角色上。

## 用空场景试手

1. 新建空的 Unity 6 URP 工程。参考环境为 Unity 6000.3.30f1、URP 17.3.0、Input System 1.20.1、Newtonsoft Json 3.2.2。缺少依赖时到 Package Manager 按名称安装 `com.unity.render-pipelines.universal`、`com.unity.inputsystem`、`com.unity.nuget.newtonsoft-json`，启用新版 Input System。
2. 在 Package Manager 的 **Install package from disk** 选择 [手捕包的 package.json](../handtracking/unity/package.json)。将这里 `Assets` 下的 `ArPet` 与 `Resources` 复制到新工程的 `Assets` 下。等待 Unity 自动生成元数据。
3. 在一个空场景中给 Main Camera 添加 [StudyHandPreview](Assets/ArPet/Whale/StudyHandPreview.cs)。进入 Play 模式后，预览会调整这台相机的机位并在本机 UDP 19761 接收关节数据。请只启动一个接收器，单独使用 Catch 示例时请停掉当前场景。
4. 在仓库的 `handtracking` 目录用装好 NumPy 的 Python 执行 `python -m whalehands demo`。右手合拢、抬高、松开时，观察状态从 `open` 到 `pinch` 再回到 `open`。用 Ctrl+C 结束发送。没有输入时界面显示 `off`。换成真手时遵循[镜头和桌面校准步骤](../handtracking/README.md)。

预览使用程序绘制的关节点和骨架线。接收器将桌面米制坐标交给游戏的手部映射、抓放判定与 `StudyPaw`。收不到新观测时会停用交互。这里用关节与指尖胶囊近似接触面，舍去原工程的私有手部蒙皮、相机参数、回放和旧进程管理。游戏完整场景接入此适配器时可使用命令行参数 `-whaleHands`。

## 读代码

| 操作 | 实现 |
| --- | --- |
| 手掌映射与捏合 | [WhaleHands](Assets/ArPet/Whale/WhaleHands.cs)、[FingerGrip](Assets/ArPet/Scripts/FingerGrip.cs)、[StudyPaw](Assets/ArPet/Whale/Study/StudyPaw.cs) |
| 拎起、悬空、松手、落地 | [WhaleStudy](Assets/ArPet/Whale/Study/WhaleStudy.cs)、[StudyCarry](Assets/ArPet/Whale/Study/StudyCarry.cs)、[手感参数](Assets/ArPet/Whale/Study/StudyHandFeel.cs) |
| 踢球或扔回、喂饭、倒扣饭盆 | [回球](Assets/ArPet/Whale/Study/StudyBallReturn.cs)、[喂饭](Assets/ArPet/Whale/Study/StudyRice.cs)、[铁盆](Assets/ArPet/Whale/Study/StudyRiceBasin.cs)、[饱食度](Assets/ArPet/Whale/Study/StudySatiety.cs) |
| 泡泡、蒲公英和蝴蝶 | [吹气](Assets/ArPet/Whale/Study/StudyBubbles.cs)、[花园](Assets/ArPet/Whale/Study/StudyGarden.cs)、[栖落](Assets/ArPet/Scripts/Journey/Swallowtail.cs) |
| 表情、动作、长对白 | [表情](Assets/ArPet/Whale/Study/StudyExpressions.cs)、[动作](Assets/ArPet/Whale/Study/StudyMotion.cs)、[分页](Assets/ArPet/Whale/Study/StudyReplyPages.cs) |

## 完整场景需要自己提供素材

此目录不含原角色、骨骼数据、贴图、场景、动捕、音乐、声音库、图集、角色卡或第三方模型。`WhaleStudy` 是完整场景控制器，需要绑定并准备资源。空项目请先用上面的手部预览。重建场景所需的命名约定、资源键和替代方式见[素材替换指南](RESOURCES.md)。唱片机从 `WhaleStudy/Record` 读取自备音频，节拍由 `recordBeatsPerMinute` 设置。

## 数据流

- 空场景手势预览不启动聊天、相机或麦克风。完整游戏的泡泡棒和蒲公英交互可以开启麦克风，在 Unity 内测量吹气强度。
- 完整场景里可选的 [DeepSeek 客户端](Assets/ArPet/Whale/Study/StudyDeepSeek.cs) 需要使用者自行配置密钥。发送消息时会把文字、角色指令、对话历史及选择带入的房间状态发送到服务商。默认关闭联网工具，模型和搜索工具是否可用取决于使用者账号和服务端。公开版保留协议适配代码，未附账号或额度。
- [本机转写](Services/README.md) 可选。启用后，抓起角色可能开始录音，松手提交音频到本机服务。随后识别文字可进入上述对话请求。请在知晓该行为后启用。`Game/Services` 内的单元测试不依赖真实声音。
- 桌面版的密钥存储使用独立的 Windows 凭据项，角色卡和校准保存在使用者的本机环境。不要在仓库、问题反馈或日志中附上密钥、提示词、玩家输入或个人标定。
