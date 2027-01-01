# Black Templars V1.0 | GLB 外部挂件

挂件按角色分配。大元帅和牧师无论是首发、第二位还是第三位，都使用各自的同一目录。四个槽位默认不附带模型，缺少文件时保留原有装备。编队卡插画与三维装备相互独立。

根目录：`BepInEx/plugins/BlackTemplars/Assets/Regalia/`。每个子目录都已有 `part.json`；将自有的静态模型导出为相应子目录中的 **`part.glb`**。文件为空槽时只用原版。实装坐标需要在游戏里对位，以下是制作建议，不是已经量过的游戏尺寸。

| 文件（相对根目录） | 部位及建议原点 | 建议成品尺寸 | 建议面数 / 硬上限 |
| --- | --- | --- | --- |
| `emperors_champion_helm/part.glb` | 冠军骑士盔，头部骨骼枢轴，面朝前 | 高 0.34–0.42 m | 12k / 24k |
| `emperors_champion_black_sword/part.glb` | 黑剑，主手握柄中心，剑尖向上 | 长 1.75–2.05 m | 10k / 20k |
| `helbrecht_sword/part.glb` | 大元帅之剑，主手握柄中心 | 长 1.60–1.95 m | 12k / 24k |
| `grimaldus_relic_backpack/part.glb` | 圣物，背部固定点，装饰面朝后 | 高 0.65–1.10 m | 16k / 32k |

### Blender 导出

- 单位米，应用旋转、缩放，校准原点，再导出 glTF Binary 2.0，启用 +Y Up、法线、切线和 UV0。Blender 中 +Z 向上、-Y 为正面；导出后 GLB 的 +Y 向上、+Z 向前。加载器自动镜像 X、转换绕序与 UV。不要再手动镜像。坐标约定见 [Khronos glTF 2.0](https://registry.khronos.org/glTF/specs/2.0/glTF-2.0.html#coordinate-system-and-units)。
- 单场景、静态三角网格；支持多节点、负缩放。不要导出骨架、动画、形态键、外部 URI、压缩几何、必需扩展或透明材质。每槽 GLB ≤32 MiB，全部文件 ≤56 MiB，≤16 个图元、8 个材质、120k 顶点，单图元 ≤65k 顶点。整体包围盒对角线上限依次 0.70 / 2.70 / 2.70 / 1.90 m。
- 可在 GLB 内嵌 PNG/JPEG。也可把下列 PNG 放在同一槽位，覆盖内嵌对应通道，作用于该槽所有材质。推荐每张 1024²，最大 2048²。颜色使用 sRGB，其余为数据贴图。带贴图必须有 UV0。
- `albedo.png`：底色；`normal.png`：glTF 切线空间法线；`ao.png`：R 遮蔽；`metallicRoughness.png`：B 金属度、G 粗糙度。加载时转为 [Unity HDRP 遮罩格式](https://docs.unity3d.com/Packages/com.unity.render-pipelines.high-definition@17.0/manual/Mask-Map-and-Detail-Map.html)。
- `tint.png`：RGB 分别映射至本角色的盔甲、滚边、十字颜色。黑色保留原色。染色区底色建议中性，使用白色材质因子。

### 调整与撤回

```json
{
  "version": 1,
  "bone": "auto",
  "offsetM": [0, 0, 0],
  "rotationDeg": [0, 0, 0],
  "scale": 1,
  "cutOriginal": false
}
```

`bone` 可填唯一骨骼名。自动模式取头、独立剑骨（其次右手）或上背骨。偏移和旋转在 Unity 骨骼局部坐标系中，单位为米和度，旋转顺序采用 Quaternion.Euler。以模型碰撞高度对应 2.30 m 估算比例，可用 `scale` 微调。先对位，再考虑裁面。

游戏中仅在本地黑堂单人新对局轮询。文件状态连续两次稳定后加载，通常约 1–2 秒，多个槽依次处理。移出 `part.glb` 恢复原件；关闭 MCM「外部精模」可一次撤下。坏文件只跳过相应槽位，诊断见 `BepInEx/LogOutput.log` 的 `[GLB]`。

仅当 `cutOriginal: true` 和 MCM「允许局部替换」均开启，且骨骼明确、网格可读、权重和裁切范围通过，才替换原头盔或独立剑面。骑士盔替换要求包围盒至少宽 0.15、高 0.20、深 0.15 m，偏移长度 ≤0.22 m；剑的包围盒对角线至少 0.75 m，偏移长度 ≤0.60 m。未通过则跳过该替换，保留原件。手、盾、躯干、背包不裁；无双手握剑动作或 IK 重定向。发包不含精模，也没有几何占位物。

**English:** Place an uncompressed, opaque, rigid GLB named `part.glb` beside one of the four manifests. Use metres, Y-up glTF, UV0, normals and tangents. Set the origin at the attachment pivot. Optional PNGs override embedded channels. Offsets and Euler angles use the target Unity bone's local axes. Use an exact bone name if automatic selection is ambiguous. Removing the GLB restores native equipment. Cutting requires both opt-ins and an isolated head or weapon joint. Only authorized local assets should be used.
