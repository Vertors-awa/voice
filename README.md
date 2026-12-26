# ACGNAI TTS for ClassIsland
aih_iTySbRnXlbfRZf0FrJqYQW4Muqq0__xwMzNeHuYMseg

这是 GSVIsland 的 ACGNAI 适配版本，将 ClassIsland 语音服务接入 ACGNAI 提供的 OpenAI 兼容 TTS API。

- 目标运行版本：ClassIsland 2.0.x（插件清单 API 版本 2.0.0.0）
- 编译目标：.NET 8 / ClassIsland.PluginSdk 2.0.0.*
- API：`GET /tts/v1/models`、`POST /tts/v1/audio/speech`
- 鉴权：`Authorization: Bearer <API Key>`

具体配置方式、扩展参数格式和注意事项请查看 [插件说明](GSVIsland/README.md)。

当前改动仍需在 ClassIsland 2.0.1.1 环境完成加载、模型列表和音频播放验收。

源码快照迁移自 [tbtb20110110/gsvisland](https://github.com/tbtb20110110/gsvisland)，原仓库保留。
