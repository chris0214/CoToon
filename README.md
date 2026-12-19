# CoToon

面向 Unity 角色的卡通着色器，基于 NonToon魔改。可统一调节全身暗部，控制多灯下的高光，为眼睛保留环境光色和真实投影。

[预览版 v1.7.0-preview.1](https://github.com/chris0214/CoToon/releases/tag/v1.7.0-preview.1) · [正式版 v1.6.0](https://github.com/chris0214/CoToon/releases/tag/v1.6.0) · Unity 2022.3 · 内置渲染管线（BIRP）

## 安装

打开 **Window → Package Manager**，点左上角 **＋**。

1. **先装依赖**　解压 [Shader Core 0.3.0](https://github.com/lilxyzw/Shader-Core/releases/tag/0.3.0) 的 `jp.lilxyzw.shadercore-0.3.0.zip`，用 **Add package from disk…** 选择其中的 `package.json`。已有兼容的 0.3.x 可跳过。
2. **安装 CoToon**　用 **Add package from tarball…** 选择 `com.cotoon.shader-1.7.0-preview.1.tgz`。使用源码 ZIP 时，解压后按第 1 步的方式安装。通过磁盘安装的目录请保留在工程外的固定位置。
3. **新建材质**　选择 `Cotoon` 或毛发版 `CotoonFur`，放入底色贴图。先选「部位」并应用预设，再微调。可在「全部参数」中搜索中文或属性名。

新建 CoToon 材质无需另装 NonToon。升级前备份材质，再替换原有的 `com.cotoon.shader`，只保留一份。

## 从 NonToon 转换（预览版）

在已保存的场景中选中角色根物体，打开 **Cotoon → 从 NonToon 转换**。支持 NonToon 和 NonToonFur，已验证 NonToon 0.3.0。

- **一键转换** 会为材质创建副本，包含隐藏的衣服和头发。按名称识别部位，默认保留原参数，可选「按部位精调」。
- 换装后点 **只转换新增**，已调好的副本会保留。用 **一键还原** 和 **切回 CoToon** 对比效果，Ctrl+Z 可撤销切换。
- 请保留原材质、NonToon 和 `Assets/CotoonConversions` 下的副本及记录。保存场景后，重启 Unity 仍可在同一场景对原角色还原。

仅替换场景中的材质引用，原材质、预制体资源和动画换装关键帧保持不变。材质变体会按当前参数生成独立副本。

## 致谢与许可

感谢 GPT6.3 Astra 协助进行DEBUG
感谢 lilxyzw 的 [NonToon](https://github.com/lilxyzw/NonToon) 和 [Shader Core](https://github.com/lilxyzw/Shader-Core)。光影效果与面板设计也参考了 [NaToon](https://github.com/chris0214/NaToon) 和 [lilToon](https://github.com/lilxyzw/lilToon)。

新增代码采用 [MIT 许可](LICENSE)。上游代码、纹理、光照库及各自的许可见[第三方声明](THIRD_PARTY_NOTICES.md)。
