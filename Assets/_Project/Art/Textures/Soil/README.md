# 地表贴图选型表

来源：`TerrainDemoScene_HDRP` 资源包（HDRI Haven / Unity HDRP Terrain Demo），
已抽取、降采样并转换为 URP 可用格式。原包 3.98 GB，此处仅保留 22 张可用贴图，共约 10 MB。

- **albedo**：1024×1024，JPG q88，sRGB
- **normal**：512×512，PNG 无损，Linear（导入时务必把 Texture Type 设为 **Normal map**）

## 用于三层土的建议

| 地层 | albedo | normal | 说明 |
|---|---|---|---|
| 表土层（现代扰土） | `grass_soil` | `grass_soil_normal` | 带枯草的褐土，最像地表 |
| 文化层（含陶片） | `sand_rocks` | `sand_rocks_normal` | 碎石多的黄褐土，颗粒感强 |
| 烧土层（红烧土） | `cliff_mossy` | `cliff_mossy_normal` | 灰褐带裂隙，配红棕顶点色可当烧土 |
| 生土（未扰动） | `rock_jagged` | `rock_jagged_normal` | 浅灰岩石感，干净发亮 |
| 灰坑 H1 内壁 | `black_sand` | `black_sand_normal` | 深色细砂，符合含炭屑 |
| 散落石子 / 小道具 | `pebbles` | `pebbles_normal` | 卵石，可贴在装饰面上 |

## 其余备选

| albedo | 特点 | 可用场景 |
|---|---|---|
| `grass_a` | 密草、偏绿 | 探方外的草地 |
| `grass_b` | 绿草，色更冷 | 远景地面 |
| `grass_moss` | 苔草混生 | 遗址周边植被 |
| `heather` | 灌丛地被 | 远景装饰 |
| `tidal_pools` | 湿泥滩 | 水边、坑底积水处 |

## 顶点色染色说明

这套贴图整体偏冷灰，直接用会显"水泥"。**用顶点色乘一个暖色调**即可变成考古地层色：

```csharp
// SoilLayer 里已经实现：layerColor 会乘以贴图
layerColor = new Color(0.42f, 0.34f, 0.24f);   // 表土：灰褐
layerColor = new Color(0.55f, 0.44f, 0.30f);   // 文化层：黄褐
layerColor = new Color(0.62f, 0.30f, 0.18f);   // 烧土：砖红
layerColor = new Color(0.70f, 0.60f, 0.45f);   // 生土：浅黄
```

## 导入设置（Unity 里逐张设）

| 项 | albedo | normal |
|---|---|---|
| Texture Type | Default | **Normal map** |
| sRGB (Color Texture) | ✅ 勾选 | ❌ 取消 |
| Wrap Mode | Repeat | Repeat |
| Filter Mode | Trilinear | Trilinear |
| Max Size | 1024 | 512 |
| Compression | Normal Quality | Normal Quality |
| Generate Mip Maps | ✅ | ✅ |
| Aniso Level | 4 | 4 |

## 版权说明

这套资源来自 Unity 官方发布的 HDRP Terrain Demo 场景，随 Unity 分发的示例资源，
可用于教学与商业项目。**论文中建议写明**「地表纹理取自 Unity HDRP Terrain Demo 示例资源」，
避免答辩时被质疑素材来源。

如果后续要发表或商用，建议替换为 CC0 图库（Poly Haven / ambientCG）的自拍或扫描贴图。
