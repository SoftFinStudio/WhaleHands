# 在本机验证改动

从一个新的源码副本开始。手捕与游戏分别维护文件清单。请只提交代码和说明，使用程序生成的数据复现问题。相机录像、语音、标定、真实手势轨迹、模型、API 密钥和凭据应留在仓库之外。

## 手捕

在 `handtracking` 里安装 NumPy 和需要的视觉依赖。用同一解释器执行

```sh
python -B -m unittest discover -s tests
python -B -m whalehands demo --no-udp --fast --frames 360
python -B -m whalehands bench
```

图像相关测试需要 OpenCV。发行包请按[构建说明](handtracking/docs/release.md)从白名单生成。添加文件时同步检查 `handtracking/tools/files.txt`。

## 游戏

按[空场景步骤](Game/README.md)进入 Play 模式，观察合成右手的捏合、抬起和松开。停止发送时，手部应停止产生交互。语音服务有单独的无设备测试，在 `Game/Services` 中运行

```sh
python -B -m unittest -v test_voice
```

## 提交前

在仓库根目录检查 `git diff --cached --stat` 和 `git diff --cached`。新增游戏文件时人工核对来源并更新 `Game/FILES.txt`。执行 `python -B tools/check_release.py` 比较提交清单、检查本地着色器引用和许可，并用 NumPy 重建离线演示。脚本读取当前 Git 索引中的文件，无法代替人工审查代码、授权或历史。

报告问题请写明工具版本、操作步骤、期望结果和实际现象。涉及硬件时可给出双目图像尺寸、安装角度范围和误差统计，无需上传个人素材。
