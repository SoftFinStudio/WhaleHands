# 本地构建与发行检查

Python 版本 `0.1.0a2` 与 Unity 版本 `0.1.0-preview.2` 对应同一批预览代码。本目录发布源码。下列命令只在本地生成归档，不上传。

## 运行测试

在包含 `pyproject.toml` 的手捕目录执行。下载整个仓库时先进入 `handtracking/`。使用 Python 3.10 或更高版本以及 NumPy。安装可选视觉依赖可运行图像测试。Python 包的离线构建使用与 `pyproject.toml` 中 `uv_build` 范围匹配的 uv 0.11.x。没有 uv 时，对应的构建测试会跳过。

```sh
python -m unittest discover -s tests
python -m whalehands bench
python -m whalehands demo --no-udp --fast --frames 360
```

修改合成动作或显示页面后，先运行 `python -m whalehands.viewer` 重新生成 `demo/index.html`，再进行检查。

## 按清单构建

只需要完整手捕源码 ZIP 和 Unity 的 TGZ 时运行

```sh
python tools/release.py
```

还需要 Python wheel 和源码分发包时，确认 PATH 中有 uv 0.11.x，改用

```sh
python tools/release.py --python
```

脚本读取 [tools/files.txt](../tools/files.txt) 中列出的 UTF-8 文件，审核相对路径、扩展名、版本、许可和常见私有路径。ZIP 与 Unity TGZ 的文件顺序和时间字段固定。同样源码在相同构建环境下重复打包，应当得到相同的 SHA-256 校验值。

`--python` 把清单核准的内容写入临时目录，再在该目录运行离线的 `uv build`。构建后检查 wheel 和源码分发包的文件列表、许可及版本，并比较打包文件与清单原文。缺少兼容工具或核对失败时会停止。成功后，所选成品放在本目录的 `dist/` 中，控制台会打印每个成品的 SHA-256。相同文件名会被替换，旧版本或上次生成的其他文件可能仍存在。只使用本次成功列出的文件。

`.gitignore` 只能帮助减少误提交。直接在工作目录运行 `uv build` 可能收录未列入清单的文件。请把录制、模型和个人标定留在仓库外，修改清单时逐项检查内容和来源。清单只约束这个打包脚本，无法过滤 Git 已跟踪的文件或平台自动生成的整个仓库归档。

## 许可检查

本版使用 [MITNC-1.0](../LICENSE)。只对权属明确且有权适用该许可的代码使用本声明。核对源码、Unity 和 Python 的许可及版本，检查 wheel 的 METADATA 和 sdist 的 PKG-INFO 中的 License-Expression 为 LicenseRef-MITNC-1.0。保留各包的许可全文，独立 HTML 的页脚也应能打开相同条款。遵守第 2 条的排除范围，详见 [NOTICE](../NOTICE.md)。

## 检查

- 在不同的空目录解压源码，重跑测试与离线示例。单独检验 wheel 可安装、能运行 `demo` 和 `bench`，且包含实时监视页面。
- 在空 Unity 3D 工程导入包和 Catch，校验捏合、松开、短时丢失、断流、乱序、重复数据和重启。当前已在 Windows 上用 Unity 6000.3.30f1 与 Python 合成发送端联调。其他编辑器版本与渲染管线需要单独验证。
- 在自有设备复核双目方向、遮挡、实际抬高手感和换人。记录观察到的失效情形，区分合成真值、单环节耗时和端到端表现。
- 逐项核对提交历史、代码权属、第三方条款、示例数据来源和最终压缩包内容。发布前确认 Git 里只有审核过的文件。不要把含个人信息或第三方资源的工作目录整体推送。
