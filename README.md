# PSPen

用 JSON 描述每一笔，让 Windows 桌面版 Photoshop 在新图层上画出来。可以从命令行调用，也可以交给 Codex 的 `photoshop-pen` 技能。程序通过 COM 调用 Photoshop，自带 JSX，无需 Photoshop MCP 或常驻服务。

**PSPen** is a Windows CLI and Codex skill for drawing stroke by stroke in Adobe Photoshop. It also handles layers, document operations, filters, pixel sampling and layered PSD export. Drawing runs locally.

[下载最新版 · Releases](https://github.com/cx219/PSPen/releases/latest) · [使用说明](使用说明.md) · [命令速查](skill/photoshop-pen/references/commands.md) · [轨迹格式](skill/photoshop-pen/references/plan.md) · [测试记录](qa/测试记录.md)

<img src="qa/sun/晴日笑脸.png" alt="用三层画笔笔迹绘制的黄色笑脸太阳" width="220">

上图用 [三份轨迹](qa/sun) 在 512 × 512 的白底画布上画了 20 笔。圆形笔头先点出太阳，再分层绘制光线和笑脸。[复现步骤](使用说明.md#打包与迁移)列出了每层的颜色、笔径和顺序。

## 选择下载包

需要 Windows x64、.NET Framework 4.8 和已注册 COM 的桌面版 Photoshop。运行时只打开一个 Photoshop 实例。下列命令使用 PowerShell 7。

| 文件 | 使用方式 |
| --- | --- |
| [PSPen-win-x64.zip](https://github.com/cx219/PSPen/releases/latest/download/PSPen-win-x64.zip) | 解压后在目录里打开 PowerShell。包含命令行、手动标定界面、技能和示例。 |
| [photoshop-pen.zip](https://github.com/cx219/PSPen/releases/latest/download/photoshop-pen.zip) | 将整个 `photoshop-pen` 文件夹放进 `%USERPROFILE%\.codex\skills`，开启新会话。 |
| [SHA256SUMS.txt](https://github.com/cx219/PSPen/releases/latest/download/SHA256SUMS.txt) | 可用 `Get-FileHash .\photoshop-pen.zip -Algorithm SHA256` 等命令核对下载包。 |

在 Codex 中可以说「用 $photoshop-pen 在 Photoshop 新建一张白底画布，逐笔画一只小猫，给我看预览」。其他能运行本地命令的 agent 可参考 [SKILL.md](skill/photoshop-pen/SKILL.md)。

## 第一次画两笔

先离线检查轨迹。这一步不会连接 Photoshop。

```powershell
.\PSPen.Cli.exe help
.\PSPen.Cli.exe check .\qa\line.json
```

启动 Photoshop，选择深色前景色和约 12 px 的普通硬圆画笔。下列命令会新建一张 480 × 360 的白底文档，画一条横线和一个圆点，最后打印预览 PNG 路径。完成后文档保留在 Photoshop 中。

```powershell
function Invoke-PSPen {
    $output = & .\PSPen.Cli.exe @args
    if ($LASTEXITCODE -ne 0) { throw "PSPen failed: $args" }
    $output | ConvertFrom-Json
}

$doc = Invoke-PSPen new 480 360 PSPen-demo white 72
$ink = Invoke-PSPen draw .\qa\line.json $doc.document $doc.layer brush
$ink.completed
(Invoke-PSPen preview $doc.document).path
```

编辑已有作品时，先用 `list` 和 `info` 确认活动文档与图层 ID。每次 `draw` 会创建新图层，下一批绘画前重新读取当前图层 ID。保存 PSD 和导出 PNG、JPEG 时需指定新文件名。

## 四种绘画模式

| 模式 | 行为 |
| --- | --- |
| `brush` | 用 Photoshop 画笔逐笔描边，无需移动光标。建议从这里开始。 |
| `taper` | 依据压力曲线分段改变圆笔直径，适合渐细笔锋。 |
| `hybrid` | 移动鼠标逐笔画，检测到笔迹边界异常时尝试原生重画，报告修复次数。 |
| `mouse` | 只使用鼠标，检测到异常会停止。 |

**鼠标模式会接管系统光标。** 保持单屏、100% 缩放、画布无旋转且完整可见。执行时避免操作鼠标或键盘，必要时按住 Esc 中止。中止后先检查已画的内容。边界检查可能漏掉笔画内部偏差。手动标定界面和旧式 `run` 会直接在当前图层绘制，建议用副本测试。

## 从源码构建

GitHub 的源码压缩包不包含可执行文件。克隆后在仓库根目录运行以下命令。构建使用 .NET Framework 自带的 64 位 C# 编译器。

```powershell
.\package.ps1
```

这会执行离线断言、编译 GUI 和 CLI、验证测试快照、将 CLI 放入技能目录，并在 `dist` 下生成两个 ZIP 和校验文件。输出中 `before` 的 `pass=False` 表示验证器成功识别了预留的错误样本。

仅编译和运行离线断言可用 `.\build.ps1`。需要验证真实 Photoshop 时，在软件空闲并选中普通圆笔后单独运行 `.\qa\Integration.ps1`。它会改变画笔和前景色，在临时文档中测试并尝试恢复设置。请先保存手头的工作。

## 许可

[MIT](LICENSE) © 2026 PSPen contributors. 本项目独立开发，与 Adobe 无隶属关系，不包含 Photoshop 软件。
