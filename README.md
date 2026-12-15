# 多玛一姬 DomanIchihime

面向国服多玛方城战的卫月插件，模拟雀魂使用体验。使用 Mortal-S42 在本机分析牌局，用前三选替换原生提示。

![多玛一姬实机预览，手牌高亮和右下角的出牌建议、向听数及进张数](images/preview_main.png)

首次使用时，在插件内从[本仓库](models/Mortal-S42)单独下载 Mortal-S42 模型（43.67 MB）。安装和更新插件时不会自动下载模型。

## 安装

通过第三方插件库安装：

```text
https://raw.githubusercontent.com/Lo017/DalamudPlugin/main/repo.json
```

1. 打开 Dalamud 设置，在自定义插件仓库中添加本项目的库地址并保存。
2. 打开插件安装器，搜索“多玛一姬”或 `DomanIchihime` 并安装。
3. 在游戏中输入 `/ichihime`，打开主窗口。
4. 点击 **下载 Mortal-S42（43.67 MB）**。

模型保存在插件配置目录中，下载完成后即可离线分析。安装包已包含 ONNX Runtime 和 Python 运行库。

## AI 辅助

替换原生出牌提示（和开关），展现模型前三选及首选向听/进张。同时高亮手牌，一选为绿色，其余次选为黄色。

## 类雀魂界面

以原生风格复现了部分雀魂界面：
- 宝牌高亮（含赤）
- 场损提示（手牌/牌河/副露）
- 振听提示
- 无役提示
- 听牌提示及进张悬浮窗（远离王座间）

## 查看牌谱

点击 **复制本局 MJAI 牌谱** 复制自己视角的牌局记录。

## 模型与依赖

- [Mortal-S42](https://huggingface.co/haor/Mortal-S42) 提供模型权重。插件从本仓库下载[固定版本的 ONNX 模型](https://github.com/Lo017/DomanIchihime/tree/957e7a4dde6bd12cd1d64a29c7925d9750c7f939/models/Mortal-S42)，校验文件大小和 SHA-256 后，通过 ONNX Runtime 1.32.0 在本机 CPU 上推理。
- 原生编码器使用 [Mortal 的 libriichi](https://github.com/Equim-chan/Mortal/tree/0cff2b52982be5b1163aa9a62fb01f03ce91e0d2/libriichi)，该库采用 [AGPL-3.0-or-later](Native/Mortal-LICENSE.txt) 许可。安装包包含 PyO3 所需的 Python 3.13.17 运行库以及相关许可证。

## 授权与致谢

多玛一姬采用 [AGPL-3.0-or-later](LICENSE) 许可。模型权重采用 [Apache-2.0](models/Mortal-S42/LICENSE) 许可。依赖来源及致谢见[第三方声明](THIRD_PARTY_NOTICES.md)。
