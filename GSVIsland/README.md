# ACGNAI TTS for ClassIsland

将 ACGNAI 提供的 OpenAI 兼容 TTS API 接入 ClassIsland 原生语音服务，用于朗读 ClassIsland 已触发的上课提醒、下课提醒、日程提醒及其他提醒内容。

本插件是 **语音服务提供方（Speech Provider）**，不是提醒提供方。提醒触发、提醒内容和朗读文本仍由 ClassIsland 管理；插件负责将 ClassIsland 交付的文本发送至 ACGNAI 合成音频，并通过 ClassIsland 音频服务播放。

## 使用方式

1. 在 ClassIsland 的提醒设置中启用提醒内容朗读。
2. 在语音引擎/语音服务设置中选择 **ACGNAI TTS**。
3. 填写 API Base URL、API Key、模型 ID 和音色。
4. 保存设置后，可使用 ClassIsland 提供的测试语音功能验证合成与播放。

## 运行环境

- ClassIsland 2.0.x（插件 API 声明为 2.0.0.0）
- .NET 8
- 使用 ClassIsland.PluginSdk 2.0.0.* 编译；SDK 运行时资产由宿主提供，不随插件重复打包。

## API 设置

默认 Base URL：

`https://www.acgnai.top/tts/v1`

也可以填写服务前缀 `https://www.acgnai.top/tts`，插件会自动补充 `/v1`。

- API Key：在 ACGNAI「APIKEY管理」创建，格式通常以 `aih_` 开头。
- 模型 ID：点击「获取并填充模型」读取 `GET /models)，再从列表选择；也可手动填写。
- 音色：格式为 `角色名#声音ID`，例如 `芙宁娜#42`。
- 输出格式：`wav` 或 `mp3`，默认 `wav`；首次使用建议先选择 WAV。
- 扩展参数：填写 JSON 对象。直接 HTTP 请求会将扩展字段合并到请求体顶层，例如 `{"textLanguage":"zh"}`。

## API 接口

- `GET /models`
- `POST /audio/speech`
- 鉴权：`Authorization: Bearer <API Key>`

语音文本单次最多 4096 字符。合成响应为音频二进制内容，插件会写入本地语音缓存。播放由 ClassIsland 的 `IAudioService` 负责，队列支持顺序播放和清空/取消。

## 验证状态

API 请求和模型列表读取按 ACGNAI 提供的接口格式实现。实际播放仍需在目标 ClassIsland 2.0.1.1 环境验证；尤其是不同音频格式的解码兼容性。当前版本优先建议使用 WAV。
