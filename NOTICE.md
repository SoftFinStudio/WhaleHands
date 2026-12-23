# 来源与分发范围

自有实现、合成数据生成器与示例按仓库根目录的 [LICENSE](LICENSE) 提供。独立手捕包内的同一份条款和[手捕依赖说明](handtracking/NOTICE.md)随包保留。MITNC-1.0 使用 [The Shop 的许可模板](https://github.com/the-shop/mitnc)。第 2 条载有特定排除范围，项目使用“源码可用”描述许可。

## 手捕

手捕部分由双目几何、关节约束、身份维持、滤波、桌面校准、命令行工具和 Unity 接收器组成。`handtracking/demo/index.html` 内的帧由 `whalehands.synthetic` 和 `whalehands.viewer` 生成，可以在源码目录重建。公开的示例不包含实拍或实测轨迹。

## 游戏

`Game` 下的书房运行时代码源自项目的 Unity 客户端和可选本机语音服务。公开副本为桌面手势换用本仓库的接收器，使用独立的配置名称、通用节拍和示例角色指令。程序化光影、材质和表情代码随源码提供。

自行安装 Unity 编辑器、Universal RP、Input System、Newtonsoft Json 和需要的 Python 依赖。语音模块可按自己的模型接口配置 ONNX Runtime、语音活动检测和语音识别模型。服务商、模型、素材与第三方依赖各有使用条件。本仓库不授予对外部模型、第三方内容、游戏美术、角色形象、音频、商标或在线服务的使用权。

构建说明、依赖版本和网络行为见 [Unity 说明](Game/README.md)与[本机转写说明](Game/Services/README.md)。
