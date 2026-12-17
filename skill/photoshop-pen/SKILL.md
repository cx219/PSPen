---
name: photoshop-pen
description: 使用独立的 PSPen 控制本机 Windows 桌面版 Adobe Photoshop。适用于用户要求在 PS 中逐笔绘画、按轨迹绘制、管理文档与图层、设置画笔、取色、预览、调色、滤镜、撤销、保存分层 PSD 或导出 PNG/JPEG。不用于未指定 Photoshop 的普通生图任务。
---

# PSPen 2 · Photoshop 控制

使用本技能自带的 `scripts/PSPen.Cli.exe`。可执行文件内置 Photoshop 脚本，直接通过本地 COM 工作。只需 Windows x64、.NET Framework 4.8 和已注册 COM 的单个 Photoshop 桌面实例。不需要插件、网络、Python、工作区源码或常驻服务。

## 开始与验证

1. 以本文件所在目录定位程序。PowerShell 7 默认安装路径如下。若在其他目录加载，改用实际技能路径。执行 `& $pen help` 查看离线帮助。只校验计划时用 `& $pen check $plan`，无需启动 PS。
2. 操作前运行 `list` 核对文档 ID、名称、路径及活动标签。若 Photoshop 未运行且任务需要，用 `launch` 请求启动。多个标签可能同名。用 `activate D` 明确切换到用户指定的 ID，再用 `info` 核对活动图层。新画一张时用 `new` 单独建文档，保留原标签。
3. 读[命令速查](references/commands.md)选择所需命令。使用本任务刚核对的数字 ID。不要把其他窗口或用户的原件当成测试目标。仅在获得授权时删除、合并、覆盖像素或放弃更改。
4. 重要操作后读取 `layers D` 或 `history D`，用 `preview D` 获取 PNG 路径，再用可用的本地图片查看工具检查实际图像。需要颜色证据时用 `sample D X Y`。按需求用 `save` 或 `export` 写入新路径，核对结果。除非用户要求，保留作品窗口，清理自己创建的临时文档。

```powershell
$pen = Join-Path $HOME '.codex\skills\photoshop-pen\scripts\PSPen.Cli.exe'
function Invoke-PSPenJson {
    $output = & $pen @args
    if ($LASTEXITCODE -ne 0) { throw "PSPen failed ($LASTEXITCODE)" }
    $output | ConvertFrom-Json
}
$session = Invoke-PSPenJson list
$session.documents
```

除 help、check 和旧式 run 外，成功返回 JSON，失败返回非零退出码并在 stderr 给出错误。长任务遇到终端会话 ID 时轮询同一会话，不重复提交。出错后先核对文档、图层和历史记录，保留已有结果。

## 绘画

按[轨迹格式](references/plan.md)生成 UTF-8 JSON，宽高与 PS 文档像素一致。选顶层像素层、RGB 合成通道，不保留选区、蒙版或路径。原件不满足条件时先考虑新文档或副本。记录原工具和前景色，选择普通画笔后再记录笔头参数。任务结束时还原自己临时改变的设置。

```powershell
# $docId 来自核对过的 list 或 new 的 document。$plan 是本次轨迹文件。
$state = Invoke-PSPenJson info
if ($state.document -ne $docId) { throw '当前文档已变化' }
& $pen check $plan
if ($LASTEXITCODE -ne 0) { throw '轨迹无效' }
$drawn = Invoke-PSPenJson draw $plan $docId $state.layer brush
$preview = Invoke-PSPenJson preview $docId
$preview.path
```

每个颜色单独 draw，结果在新图层。下一批先重新核对图层 ID。返回 completed、layer、mode、repairs 和 singleUndo。只有 singleUndo 为 true 且最新历史仍是这次绘制时，才可用单步撤销撤回整批。

- `brush` 优先。逐笔用临时路径调用 PS 画笔描边，随后移除临时路径。没有鼠标回放。
- `taper` 按压力曲线分段改变圆笔直径，结束后恢复。属于软件变径，不是数位板压感。
- `hybrid` 用于希望看到光标逐笔演示且允许自动修复的任务。边界异常的笔画会用原生描边重画，向用户说明 repairs 数量。仍需目视检查框内的误差。
- `mouse` 用于只允许真实鼠标输入的任务。发生边界异常时停止，保留现场。用户禁止路径时不要自动换成其他模式。

鼠标类模式会接管系统光标。先提示用户暂时不要操作，限单屏、100% 缩放、无旋转且画布完整可见。避开浮窗，按住 Esc 可中止。原生批处理可能要等本批结束才会响应。不要并发操作同一 Photoshop。
