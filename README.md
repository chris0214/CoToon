# CoToon

面向 Unity 角色的卡通着色器，基于 NonToon 改编。可统一调节全身暗部，控制多灯下的高光，为眼睛保留环境光色和真实投影。

[下载 v1.6.0](https://github.com/chris0214/CoToon/releases/tag/v1.6.0) · Unity 2022.3 · 推荐内置渲染管线（BIRP）

## 安装

打开 **Window → Package Manager**，点左上角 **＋**。

1. **先装依赖**　解压 [Shader Core 0.3.0](https://github.com/lilxyzw/Shader-Core/releases/tag/0.3.0) 的 `jp.lilxyzw.shadercore-0.3.0.zip`，用 **Add package from disk…** 选择其中的 `package.json`。已有兼容的 0.3.x 可跳过。
2. **安装 CoToon**　用 **Add package from tarball…** 选择 `com.cotoon.shader-1.6.0.tgz`。使用源码 ZIP 时，解压后按第 1 步的方式安装。通过磁盘安装的目录请保留在工程外的固定位置。
3. **新建材质**　选择 `Cotoon` 或毛发版 `CotoonFur`，放入底色贴图。先选「部位」并应用预设，再微调。可在「全部参数」中搜索中文或属性名。

无需另装 NonToon。升级前备份材质，再替换原有的 `com.cotoon.shader`，只保留一份。

## 常用设置

| 效果 | 设置 |
| --- | --- |
| 光照和阴影 | 「场景光照」调暗部，「多灯与亮度限制」控制强光，「实时投影」调软硬和偏移。支持 VRCLightVolumes 与 LTCGI。 |
| 描边和逆光 | 普通版在「描边与边缘光」调线宽、颜色与屏幕空间边缘光。「仅屏幕深度」模式需要相机深度纹理。 |
| 眼睛 | 「面部与眼睛」使用关闭 sRGB 的遮罩，红通道标眼白，绿通道标虹膜和瞳孔，可隔开皮肤的阴影渐变。 |
| 动态刘海投影 | 在脸部材质的「模板测试」启用「接收刘海投影」。从头发材质创建投影材质，追加到刘海网格的材质列表末尾。刘海需独立或位于最后一个子网格。 |

桌面验证环境为 Unity 2022.3.22f1、Windows、D3D11。动态刘海投影和上述场景光照扩展使用内置管线。毛发版需要几何着色器支持。

## 致谢与许可

感谢 lilxyzw 的 [NonToon](https://github.com/lilxyzw/NonToon) 和 [Shader Core](https://github.com/lilxyzw/Shader-Core)。光影效果与面板设计也参考了 [NaToon](https://github.com/chris0214/NaToon) 和 [lilToon](https://github.com/lilxyzw/lilToon)。

新增代码采用 [MIT 许可](LICENSE)。上游代码、纹理、光照库及各自的许可见[第三方声明](THIRD_PARTY_NOTICES.md)。
