# 许可与来源

WhaleHands 的自有实现、文档、合成演示、测试和 Unity 示例采用 [MIT + NO CLAUDE License 1.0](LICENSE)（标识符为 `LicenseRef-MITNC-1.0`）。本项目按源码可用许可提供。许可模板来自 [The Shop](https://github.com/the-shop/mitnc)，仅替换了版权署名。Unity 子包、Python 分发包和独立演示页均附有条款全文。

- 第 2 条排除 Anthropic、其关联方、代表其行事的人员及为其利益运行的相关系统，涵盖抓取、训练、评测等用途。
- 第 2(c) 条允许独立第三方为自身的非 Anthropic 用途选择工具，包括 Claude。此类使用不授予 Anthropic 或其关联方留存、训练、评测、蒸馏或以其他方式使用作品的权利。
- 分发副本或实质性部分时，应包含版权声明、许可声明和第 2 条。再分发、再许可和衍生作品均须遵守该排除条款。许可没有要求公开衍生程序的源码。
- 以上为摘要，具体范围以 [英文原文](LICENSE) 为准。第三方组件沿用各自的许可。

## 包内实现

- 双目几何、关节运动学、D1 重投影、指链运动、腕部参考、手部身份维持等从既有手捕工程拆出并适配独立接口。D1 接受已经计算好的三维关节和相机像素。
- 桌面与玩家校准、命令行、数据协议、回放、离线视图、Unity 接收器与 Catch 示例在此独立包中提供。合成数据可由源码重新生成。
- 滤波实现使用速度自适应低通的思路，方法背景可参阅 [One Euro Filter](https://gery.casiez.net/1euro/)。

## 由使用者另行安装或取得

| 组件 | 用途与参考 |
| --- | --- |
| Python、NumPy | [Python 条款](https://docs.python.org/3/license.html) 与 [NumPy 许可](https://numpy.org/doc/stable/license.html)，数值运算 |
| OpenCV 和 MediaPipe | 可选的图像处理与检测适配，参考 [OpenCV](https://opencv.org/license/) 与 [MediaPipe](https://github.com/google-ai-edge/mediapipe) |
| Hand Landmarker | [模型说明与使用方法](https://ai.google.dev/edge/mediapipe/solutions/vision/hand_landmarker/python)，请单独取得并核实具体版本条款 |
| Unity | 使用者自行安装编辑器与运行环境，参阅 [Unity 条款](https://unity.com/legal) |

不随源码提供依赖轮包、模型、权重、游戏工程、角色资源、录制、相机标定和玩家档案。运行本工具不需要 WiLoR 或 MANO。二者有各自的使用限制，请分别参阅 [WiLoR 模型说明](https://github.com/rolpotamias/WiLoR#license) 与 [MANO 授权条款](https://mano.is.tue.mpg.de/license.html)。

本预览版仅打包自有源码和可再生演示。无内置下载器、云端服务、访问令牌或遥测。依赖安装时，包管理器可能访问其配置的软件源。
