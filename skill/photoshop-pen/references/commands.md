# PSPen 2 命令速查

下列命令接在 `& $pen` 后面。在 PowerShell 7 中传递参数，每次一条。D、L 和目标图层号均为正整数。命令名、模式及选项区分大小写。文档与图层名称可能重复，按 ID 编辑。除 activate 外，带 D 的命令要求该文档当前处于活动状态。一个新进程即可调用，无需常驻服务。

## 会话和文档

| 命令 | 用途 |
|---|---|
| `help` | 离线显示命令列表 |
| `list` | 读取 version、active、documents，含 ID、完整路径、宽高、保存状态 |
| `launch` | 本机 Photoshop 未运行时通过 COM 请求启动，已运行时返回列表 |
| `info` | 读取活动文档与活动图层、选区、前景色、当前工具 |
| `new W H NAME [white或transparent] [DPI]` | 新建 RGB 文档，尺寸 8 至 32768 像素，默认白底、72 dpi。名称避免 Windows 文件名禁用字符 |
| `open PATH` | 打开本地文件 |
| `activate D` | 按 ID 切换标签 |
| `duplicate D NAME` | 复制文档，保留分层，激活副本 |
| `close D` | 关闭已保存文档。仅在用户授权放弃更改或清理自己创建的临时文档时用 `close D discard` |

## 文件与像素

使用现有目录和新文件名。优先绝对路径，避免 URI 转义和文件别名。

- `preview D [PNG路径] [最长边]` 生成合成预览，默认最长边 1024，可设 16 至 8192，不放大原图。省略路径时用临时文件。用返回的 path 查看图片。
- `sample D X Y` 从左上角按像素取色，返回合成图 RGB 十六进制 color 和 0 到 255 的 alpha。完全透明像素的 RGB 没有可见含义。读取 8 位副本。
- `save D 新文件.psd` 保留分层并使文档关联新 PSD。原路径已存在时拒绝覆盖。
- `export D 新文件.png` 保留透明度。`export D 新文件.jpg [0到12]` 输出平面 JPEG，默认品质 10。导出与预览都使用临时副本，结束后自动关闭副本。

## 画笔

- `tool` 读取工具，`tool brush` 选择普通画笔，`tool 先前返回的工具ID` 恢复。
- `brush` 读取当前工具。普通画笔下还返回 diameter、hardness、spacing、opacity、flow 和 smoothing。使用普通圆笔时可用 `brush 直径 [硬度 [间距]]` 设置 1 至 5000 px、0 至 100%、1 至 1000%。不支持硬度的笔头不传硬度。
- `color` 读取前景色，`color FF8055` 设置 RGB 十六进制色。
- `check PLAN` 离线校验 JSON，输出文本。`draw PLAN D L 模式` 按[轨迹格式](plan.md)绘制，L 必须是已核对的当前顶层图层，画笔直径限定 1 至 500 px。返回绘画层 ID。默认每次 draw 使用一种颜色。
- 变更工具前记录原工具，再切到画笔读取原笔头参数。用完恢复笔头、颜色和原工具。勿将预览图当作编辑目标。

## 图层

`layers D` 返回顶层至底层的递归列表，parent 是父组 ID。节点的 layer 是 ID。新建层或组会激活它，操作完成后核对活动层。

| 命令 | 参数 |
|---|---|
| `layer-new D NAME`、`group-new D NAME` | 新建像素层、组 |
| `layer D L select`、`show`、`hide` | 选择或切换可见性 |
| `layer D L rename NAME`、`duplicate NAME` | 重命名、复制 |
| `layer D L opacity 百分数` | 0 到 100 |
| `layer D L blend MODE` | normal、multiply、screen、overlay、softlight、darken、lighten、difference |
| `layer D L translate DX DY` | 水平和垂直位移，单位像素 |
| `layer D L move-before ID`、`move-after ID`、`into 组ID` | 排到参考层上方、下方或移入组 |
| `layer D L merge-down 下方层ID` | 合并两个相邻、可见、未剪贴的普通像素层，避免合并到背景 |
| `layer D L delete confirm` | 仅在已获授权时删除层或整个组。先核对 ID 和子层 |
| `fill D L RRGGBB` | 整层填充，会覆盖像素，优先使用新建空层 |

## 调色、滤镜、历史

作用于无选区的 RGB 普通像素层，避免混合复杂的剪贴或蒙版。命令在副本上处理，原像素层移入隐藏备份组，原背景留在底部。按返回的 layer 继续操作。

- `filter D L blur 半径` 使用 0.1 到 250 px。另有 `filter D L sharpen` 和 `filter D L median 半径`（1 到 100）。
- `adjust D L brightness 亮度 对比度` 两项均为 -100 到 100。
- `adjust D L hsl 色相 饱和度 明度` 色相为 -180 到 180，后两项为 -100 到 100。
- `adjust D L levels 黑场 白场 伽马` 例如 `levels 10 245 1.1`，前两项 0 到 255、至少相差 2，伽马 0.1 到 9.99。
- `adjust D L invert` 或 `adjust D L desaturate`。
- `history D` 返回 historyID、零起始 index 和历史名称数组 states。`undo D [步数]`、`redo D [步数]` 默认移动一个 PS 历史状态。图层可见性未必计入历史。先核实最新操作属于本任务，避免撤销用户的编辑。撤销后新编辑可能清除重做记录。
