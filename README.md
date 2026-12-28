# 弈册 · TFTCoach

云顶之弈（Teamfight Tactics）Windows 桌面助手：赛前查阵容与站位、实时对局分析、强化符文（海克斯）推荐、对局录像与回放标注，并提供 MCP / 命令行接口供其他 AI 调用。当前版本 **3.9.7**。

![界面预览](界面预览.png)

## 使用入口

主导航包含「阵容榜单」「实时教学」「分析与复盘」「英雄与装备」。点右上角「设置」可以调整教学识别、录像保存路径与帧率、模型连接、数据与更新，以及本机接口。按 Ctrl + 逗号打开设置，按 Esc 返回。

## 功能

- **阵容榜单 / 英雄图鉴 / 装备合成**：按前四率、登顶率、平均名次、场次排序；含前中后三阶段站位、目标星级与出装参考。
- **实时教学**：只采集游戏窗口（不采集桌面、不写截图），用 Windows OCR + 本机 CPU 识别（YOLOv8 血条定位 + 外观特征）读取棋子、羁绊、商店、金币、等级与装备，给出上场、留牌、利息与节奏建议；可选 DSH 或本地模型做文字推演。
- **实时选阵**　从场上棋子和激活羁绊筛选候选阵容，再结合已选海克斯、穿戴装备及库存配方排序。三选一后核对新图标，也可手动补选。
- **教学小窗**　固定显示运营、上场、装备三行，优先动作高亮。普通建议默认停留 5 秒，可改成 3 或 8 秒，采集频率独立设置。
- **棋盘记忆**　3.9.0 用轻量分类器、外观和羁绊交叉核对棋子。连续采集会跟踪换位、上场和短暂遮挡，显示经过核对的星级与棋盘变化。商店和备战席不参与选阵。
- **本轮操作**　先算升级花费和搜牌预算，再给出买牌目标与停手条件。右侧自己的大号血量牌可随排名自动定位。已配置本机 Jev 时，还能比较运营、上场和装备的优先顺序。
- **装备分配**　区分装备栏和穿戴图标。按件数列出合成顺序、可临时带装的棋子、最终归属及缺少的散件。
- **海克斯教学**　标明左中右、选择理由和最近备战信息。读全三项后可由 Jev 再比较一次。缺项时点「核对选项」手动补齐。
- **对局录像与回放标注**：H.264 录制、时间点标记、回放取帧标名，确认的外观特征可只在本机跨局保存。
- **MCP / 命令行**：`TFTBridge.exe` 提供 `tft_version`、`tft_teams`、`tft_heroes`、`tft_items`，只读本地缓存。

![实时教学预览](实时教学预览.png)

完整说明（界面、识别边界、隐私与显存策略）见 [使用指南.md](使用指南.md)。

## 运行环境

- Windows 10 / 11 x64
- .NET Framework 4.8
- Windows 中文 OCR 语言功能（识别商店、海克斯与羁绊）
- 「Jev 实时决策」可使用原目录的 `jev-local` CPU 组件或已配置的本机兼容服务。便携包不分发 Jev 权重，单独解压也能使用本地规则建议。
- 可选：支持 CUDA 的 NVIDIA 显卡（启用内置 Qwen3-VL 2B 视觉模型时）

## 下载与安装

[下载 Windows x64 便携版](https://github.com/250733537-ship-it/TFTcoach/releases/latest/download/TFTCoach-Windows-x64.zip) · [查看发布说明](https://github.com/250733537-ship-it/TFTcoach/releases/latest)

- **初次使用**　把压缩包完整解压到可写目录，保留 `detector` 子文件夹，运行 `TFTCoach.exe`。YOLO 和 CPU 运行库已随包提供。
- **从 3.7.0 升级**　退出弈册并断开占用 TFTBridge 的 MCP 连接。把新版文件解压到原程序目录，覆盖同名文件即可。请保留原目录及其中的设置、样本、录像与 `vision`。
- **从 3.8.0 起**　打开「设置 → 数据与更新」，查看变更后选择「下载并重启」。启动检查可单独关闭。程序更新使用系统网络设置，也可单独勾选本机 7890 代理。榜单同步独立运行。
- **校验与恢复**　程序按发布清单核对大小、SHA-256、压缩包内容和程序版本，只替换指定文件。替换失败或新版无法完成首次显示时，尝试恢复旧文件并重新打开。若文件仍被占用而无法恢复，请保留提示中的备份目录。更新依赖 GitHub 官方 HTTPS 连接和本仓库的发布权限，未另附数字签名。

内置视觉模型（Qwen3-VL 2B + llama.cpp）体积约 2.9 GB，不随源码仓库分发；来源、版本与 SHA-256 见 [docs/vision-components.md](docs/vision-components.md)。

## 从源码构建

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
powershell -ExecutionPolicy Bypass -File .\build.ps1 -TestLearning -OutDir work\board-tests
powershell -ExecutionPolicy Bypass -File .\test-jev.ps1
```

第一条命令构建主程序、桥接程序和 MCP 配置。第二条验证识别、棋盘记忆、自动学习、经济、装备、海克斯确认、选阵依据、建议停留时间和设置保存。第三条验证 Jev 的候选选择、变更检测与过期结果处理。默认测试不需要录像或模型服务。

需要系统自带的 .NET Framework 4.x `csc.exe`。缺少 Windows SDK 元数据时脚本会从 NuGet 下载并校验 SHA-256。可依次运行 `package.ps1` 和 `test-release.ps1` 生成并验证公开便携包。本地完整安装包由 `installer\Build.ps1` 另行生成，需准备完整视觉组件和本地数据文件。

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
powershell -NoProfile -ExecutionPolicy Bypass -File .\release.ps1 3.8.1
```

先在 main 提交开发改动和 `docs/releases/版本号.md` 中文说明，保持工作区干净。将命令中的版本换成更高的版本号。脚本同步版本、构建、测试并提交，然后推送 main 和版本标签。加 `-NoPush` 仍会在本地提交并打标签。GitHub Actions 只在推送 v 开头的版本标签时自动发布测试通过的 `TFTCoach-Windows-x64.zip` 和 `TFTCoach-update.json`。两个文件需成对发布，不能只替换 ZIP。

## 数据来源与许可

- 阵容统计来自 [OP.GG](https://op.gg/zh-cn/tft/meta-trends/comps)，英雄、装备、羁绊与强化符文资料来自腾讯国服 CDN（见 `使用指南.md`）。
- 内置定位模型使用 [Ultralytics YOLOv8](https://github.com/ultralytics/ultralytics) 结构并以 Ultralytics 8.3.221 训练（见 `detector/README.md`，其许可见 `detector/YOLO-LICENSE.txt`）；ONNX Runtime、llama.cpp、Qwen3-VL 2B 等第三方组件与许可见 `detector/`、`installer/assets/`。
- 本项目以 **AGPL-3.0** 许可发布，详见 [LICENSE](LICENSE)。由于分发了由 Ultralytics 训练的权重，这是与 YOLOv8 许可兼容的选择。

## 免责声明

本项目为个人非官方工具，未经 Riot Games 认证或背书。Riot 的 [TFT 开发者规则](https://developer.riotgames.com/docs/tft)限制依据当前对局实时状态动态给出操作建议，**实时教学相关功能可能违反该规则**；使用与公开发布风险自负，建议主要用于赛前查询与赛后复盘。游戏内美术与数据版权归腾讯 / Riot Games 所有，如权利人提出异议将移除相关内容。
