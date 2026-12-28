# 弈册本机决策组件

这份本地扩展使用 [EdgeJev](https://github.com/yzfly/edgejev) 和 [Laya 多语言 INT8](https://huggingface.co/Perfica-Dev/laya-multilingual-base-onnx)。它通过 Jev 兼容的选择题接口在候选项之间打分。模型由 Convai Innovations 开发，Perfica 转换为 ONNX。未使用 TypeSafe 的专有权重或云端服务。

## 使用

1. 打开「设置 → 模型连接 → Jev 本机决策」，选择「内置 CPU」，点「测试接口」。首次运行需要加载模型。内置模式只使用 CPU，不要求 API 密钥，不开启网络端口，空闲 60 秒会释放工作进程。
2. 在「设置 → 教学与识别」选「YOLOv8 · CPU 低占用」，回到「实时教学」勾选「Jev 实时决策」并开始采集。建议每秒采一帧，游戏卡顿时可改为每 2 秒。先显示规则建议，再让 Jev 按当前人数、羁绊、已选海克斯、目标备战牌、经济和装备比较本轮操作。商店不参与选阵。主界面和小窗只显示简短的复核结果，展开「AI 解读」可以查看完整文字。三张海克斯读全后会自动比较，缺项时点「核对选项」。同一局面复用结果，重掷后只显示新候选的结果。结束采集会清空本轮缓存，空闲约一分钟后释放内置模型。
   在「分析与复盘 → Jev 阵容复盘」输入曾经上场的英雄，也可以停止采集后导入备战截图或录像帧，点「Jev 棋盘复盘」查看详细对照。
3. 在「阵容榜单 → 适配海克斯 → 三选一」选择两到三项，点「Jev 对比海克斯」。只比较已选选项和榜单阵容。模型分值为候选之间的相对偏好，不是胜率或收益预测。
4. 自行运行兼容服务时，可切换至本机 HTTP，先测试再保存。EdgeJev 默认使用 `http://127.0.0.1:8009/v1/systemone`，[NanoJev](https://github.com/LeanFly/NanoJev) 使用 `http://127.0.0.1:8765/api/evaluate`。两者都发送 `state`、`model` 和 `questions.fit`，读取 `answers.fit.choice` 及可选的 `probabilities`。仅支持不要求鉴权的回环服务。切换此选项不会启动第三方服务器。
5. Jev 和 Riot 独立运行。连接游戏窗口后每 25 秒检查一次本机 2999 端口，也可在「设置 → 接口与隐私」手动检测。应用目录中 `riot-status.txt` 只保留最近一次自动检查的时间、客户端类型和脱敏结果，手动检测不会覆盖它。未监听、证书错误、请求超时和字段不足会分别显示。接口返回的英雄联盟字段不会直接用作云顶数据。即使接口不可用，识别仍从游戏窗口读取。参阅 [Riot 客户端接口](https://developer.riotgames.com/docs/lol#game-client-api_live-client-data-api) 与 [TFT 开发者规则](https://developer.riotgames.com/docs/tft)。

## 部署文件

- `python/` 是独立的 Windows x64 Python 3.14.11 嵌入式运行库。第三方依赖安装在 `python/packages` 下，已在 `python314._pth` 增加 `packages` 一行。主要依赖为 edgejev 0.3.2、onnxruntime 1.32.0、tokenizers 0.22.2、numpy 2.5.5。
- `model/` 中的模型和分词器来自 [固定版本](https://huggingface.co/Perfica-Dev/laya-multilingual-base-onnx/tree/128871e7d3167d4d091af0cbfa7ed62e17433d0a)。保留模型的 LICENSE、NOTICE 与配置文件。如需恢复配置，复制 `edgejev.example.json` 到 `model/edgejev.json`。
- `laya-multilingual.int8.onnx` 的 SHA-256 为 `e02282f97e5dd4fe41376af6c0afb2a317fc444a25fec2db1fdbcece346d5c27`。
- `tokenizer.json` 的 SHA-256 为 `609d8f4c067cd3950f88594c5a802616cea245823836ef5848ee4fc40aab5b6f`。
- 此扩展仅在这台电脑上安装。运行库和模型未进入 Git 仓库或 3.8.0 公开下载包。手动升级前请保留整个 `jev-local` 文件夹。
