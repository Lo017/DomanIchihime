# 多玛一姬的源码与第三方许可

[多玛一姬](https://github.com/Lo017/DomanIchihime) 的原创代码按 [GNU AGPL 第 3 版或更高版本](LICENSE) 发布。各项依赖和模型权重沿用各自的许可。

## 牌局编码

[原生编码器](Native/src/lib.rs) 使用 [Mortal 的 libriichi](https://github.com/Equim-chan/Mortal/tree/0cff2b52982be5b1163aa9a62fb01f03ce91e0d2/libriichi) 读取 MJAI 事件、生成模型输入、判断可选操作和计算向听数。[Cargo.lock](Native/Cargo.lock) 固定上游版本。libriichi 采用 [AGPL-3.0-or-later](Native/Mortal-LICENSE.txt) 许可。安装包中的 `Mortal-LICENSE.txt` 保留了许可全文。

编码器还使用 [PyO3](https://github.com/PyO3/pyo3/tree/v0.25.1) 和 [serde_json](https://github.com/serde-rs/json/tree/v1.0.157)。两者均提供 MIT 和 Apache-2.0 许可选项。

## 模型权重

[Mortal-S42](https://huggingface.co/haor/Mortal-S42) 提供原始权重。[models/Mortal-S42](models/Mortal-S42) 收录[上游 ONNX 转换版本](https://huggingface.co/xzhe121/Mortal-S42-onnx/tree/2f7ad48bc29dadd9805b1897f3c5b97b76c0d41a) 的原始模型文件及其 [Apache-2.0 许可](models/Mortal-S42/LICENSE) 和 [NOTICE](models/Mortal-S42/NOTICE)。权重文件未经修改，大小为 43,673,425 字节，SHA-256 为 `30381bf21389e2d25d3edf48fed11bf772336ef3daeee67d1bdae7fb9dd30cb4`。模型与插件安装包分开分发。

上游 NOTICE 中的 AGPL-3.0-or-later 适用于 Mortal 运行时代码。模型权重使用 Apache-2.0。

## 运行环境

| 组件 | 用途 | 随包文件或来源 |
| --- | --- | --- |
| [ONNX Runtime 1.32.0](https://www.nuget.org/packages/Microsoft.ML.OnnxRuntime/1.32.0) | 在 CPU 上执行推理 | `ONNXRuntime-LICENSE.txt`、`ONNXRuntime-ThirdPartyNotices.txt` |
| [Python 3.13.17](https://www.nuget.org/packages/python/3.13.17) | 提供原生编码器所需的 Python 运行库 | `Python-LICENSE.txt` |
| [Dalamud](https://github.com/goatcorp/Dalamud) 和 [FFXIVClientStructs](https://github.com/aers/FFXIVClientStructs) | 提供插件接口、牌桌数据结构和界面节点 | 由国服 Dalamud 提供 |

## 致谢

感谢 AutoSolver 的开发者。多玛一姬在设计牌局读取和出牌提示时参考了该项目的实现思路。
