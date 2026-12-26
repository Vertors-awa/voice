# ACGNAI TTS for ClassIsland

将 ACGNAI 提供的 OpenAI 兼容 TTS API 接入 ClassIsland 语音服务。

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
- 输出格式：`wav` 或 `mp3`，默认 `wav`。
- 扩展参数：填写 JSON 对象。直接 HTTP 请求会将扩展字段合并到请求体顶层，例如 `{"textLanguage":"zh"}`。

## 接口

- `GET /models`
- `POST /audio/speech`
- 鉴权：`Authorization: Bearer <API Key>`

语音文本单次最多 4096 字符。合成响应为音频二进制内容，插件直接写入本地语音缓存。

## 注意

API 请求和模型列表读取已按 ACGNAI 提供的示例实现。实际播放仍需在目标 ClassIsland 2.0.1.1 环境验证；尤其建议先使用 WAV 格式。