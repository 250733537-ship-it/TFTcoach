# 弈册 · TFTCoach

云顶之弈（Teamfight Tactics）Windows 桌面助手：赛前查阵容与站位、实时对局分析、强化符文（海克斯）推荐、对局录像与回放标注，并提供 MCP / 命令行接口供其他 AI 调用。当前版本 **3.7.0**。

![界面预览](界面预览.png)

## 功能

- **阵容榜单 / 英雄图鉴 / 装备合成**：按前四率、登顶率、平均名次、场次排序；含前中后三阶段站位、目标星级与出装参考。
- **实时教学**：只采集游戏窗口（不采集桌面、不写截图），用 Windows OCR + 本机 CPU 识别（YOLOv8 血条定位 + 外观特征）读取棋子、羁绊、商店、金币、等级与装备，给出上场、留牌、利息与节奏建议；可选 DSH 或本地模型做文字推演。
- **海克斯教学**：按阵容与局势对比三选一强化符文并说明理由。
- **对局录像与回放标注**：H.264 录制、时间点标记、回放取帧标名，确认的外观特征可只在本机跨局保存。
- **MCP / 命令行**：`TFTBridge.exe` 提供 `tft_version`、`tft_teams`、`tft_heroes`、`tft_items`，只读本地缓存。

![实时教学预览](实时教学预览.png)

完整说明（界面、识别边界、隐私与显存策略）见 [使用指南.md](使用指南.md)。

## 运行环境

- Windows 10 / 11 x64
- .NET Framework 4.x（系统自带）
- Windows 中文 OCR 语言功能（识别商店、海克斯与羁绊）
- 可选：支持 CUDA 的 NVIDIA 显卡（启用内置 Qwen3-VL 2B 视觉模型时）

## 下载与安装

发布文件见本仓库的 **Releases**：

- **便携版** `弈册-便携版.zip`：解压后运行 `TFTCoach.exe`，保留同级 `detector` 目录。便携版不含 Qwen3-VL 视觉模型与 CUDA 运行库，未安装视觉组件时用 OCR 与 CPU 定位照常工作。
- **安装版** `TFTCoach-3.7.0-Windows-x64-Setup.exe`：可选「推荐安装」（不含视觉模型）或「完整安装」（含 Qwen3-VL 2B 与 llama.cpp CUDA 12.4 运行库，约 2.2 GB）。

内置视觉模型（Qwen3-VL 2B + llama.cpp）体积约 2.9 GB，不随源码仓库分发；来源、版本与 SHA-256 见 [docs/vision-components.md](docs/vision-components.md)。

## 从源码构建

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

需要系统自带的 .NET Framework 4.x `csc.exe`；缺少 Windows SDK 元数据时脚本会从 NuGet 下载并校验 SHA-256。构建产物为 `TFTCoach.exe`、`TFTBridge.exe` 与 `mcp.json`。安装包由 `installer\Build.ps1` 生成（会校验 `vision` 组件清单，仅完整安装需要）。

仓库已包含构建所需的资源文件：`seed.json`、`icons.zip`、`trait-minima.json`、`augment-seed.json`、`Style.xaml`、`detector\bars.onnx`、`detector\features.bin`、`detector\onnxruntime.dll`。

## MCP / 命令行

```powershell
.\TFTBridge.exe tft_version
.\TFTBridge.exe tft_teams "艾希" top4
.\TFTBridge.exe tft_items "大剑 拳套"
.\TFTBridge.exe --sync
```

MCP 服务器使用 stdio 传输：命令为 `TFTBridge.exe` 的绝对路径，参数 `--mcp`。四个工具均只读本地缓存，不启动主窗口、不联网、不调用模型。

## 发布新版本

```powershell
.\release.ps1 3.8.0      # 更新版本号 → 构建 → 测试 → 提交 → 打 tag → 推送
.\release.ps1 3.8.0 -NoPush    # 只在本地提交和打 tag，不推送
.\release.ps1 3.8.0 -SkipTests # 跳过单元测试
```

脚本会同步更新 `UI.cs`、`README.md`、`使用指南.md`、`installer\TFTCoach.iss`、`installer\安装说明.txt` 中的版本号，并在推送 `v3.8.0` tag 后由 GitHub Actions 自动构建、打包便携版 zip 并创建 Release。完整安装包（含 Qwen3-VL 模型，约 2.2 GB）超过 GitHub 单附件 2 GB 上限，需要另行拆分或精简后手动上传。推送前本机需能访问 GitHub（仓库配置了 `http.proxy=127.0.0.1:7890`）。

## 数据来源与许可

- 阵容统计来自 [OP.GG](https://op.gg/zh-cn/tft/meta-trends/comps)，英雄、装备、羁绊与强化符文资料来自腾讯国服 CDN（见 `使用指南.md`）。
- 内置定位模型使用 [Ultralytics YOLOv8](https://github.com/ultralytics/ultralytics) 结构并以 Ultralytics 8.3.221 训练（见 `detector/README.md`，其许可见 `detector/YOLO-LICENSE.txt`）；ONNX Runtime、llama.cpp、Qwen3-VL 2B 等第三方组件与许可见 `detector/`、`installer/assets/`。
- 本项目以 **AGPL-3.0** 许可发布，详见 [LICENSE](LICENSE)。由于分发了由 Ultralytics 训练的权重，这是与 YOLOv8 许可兼容的选择。

## 免责声明

本项目为个人非官方工具，未经 Riot Games 认证或背书。Riot 的 [TFT 开发者规则](https://developer.riotgames.com/docs/tft)限制依据当前对局实时状态动态给出操作建议，**实时教学相关功能可能违反该规则**；使用与公开发布风险自负，建议主要用于赛前查询与赛后复盘。游戏内美术与数据版权归腾讯 / Riot Games 所有，如权利人提出异议将移除相关内容。
