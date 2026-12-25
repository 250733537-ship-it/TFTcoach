# 弈册本机视觉组件

本机安装用于 Windows x64 与 NVIDIA 显卡。所有组件留在当前目录，不修改系统 PATH，不设置常驻服务。模型来源为 [Qwen 官方仓库](https://modelscope.cn/models/Qwen/Qwen3-VL-2B-Instruct-GGUF/files)，运行库来自 [llama.cpp b13171](https://github.com/ggml-org/llama.cpp/releases/tag/b13171)，构建提交为 88405c1af。下面记录本次下载时核验的 SHA-256。

| 本机文件或来源压缩包 | 原始文件名 | SHA-256 |
| --- | --- | --- |
| model.gguf | Qwen3VL-2B-Instruct-Q4_K_M.gguf | `089d75c52f4b7ffc56ba998ffc50aae89fcafc755f9e7208aacca281dca6c2ae` |
| mmproj.gguf | mmproj-Qwen3VL-2B-Instruct-Q8_0.gguf | `f9a68fabba69c3b81e153367b2c7521030b0fa8bb0de400c9599c8e6725f9c82` |
| 推理程序与库 | llama-b13171-bin-win-cuda-12.4-x64.zip | `eeb76673d161f9711eccc069628d922ed2e21447f9204908a8b51c48bf07207b` |
| CUDA 依赖 | cudart-llama-bin-win-cuda-12.4-x64.zip | `8c79a9b226de4b3cacfd1f83d24f962d0773be79f1e7b75c6af4ded7e32ae1d6` |

程序读取 `bin` 下的运行文件和本目录中的两个模型文件。可用同目录的 `SHA256.txt` 检查本地文件是否变化。阵容数据自动更新不会更换视觉模型。要取消本机视觉功能，选择「仅 Windows OCR」。
