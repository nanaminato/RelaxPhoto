# RelaxPhoto

轻量的 Windows 图片查看器，使用 C#、.NET 10 和原生 WPF。支持离线看图、4K/8K 图片、物理像素 1:1 缩放和多种 Windows 图像格式。

![RelaxPhoto 中文启动界面](docs/images/relaxphoto-home.png)

## 下载与运行

1. 从 [GitHub Releases](https://github.com/nanaminato/RelaxPhoto/releases/latest) 下载 win-x64 安装包（Setup.exe）或便携版（portable.zip）。
2. 确认电脑已安装 **x64 .NET 10 Desktop Runtime**。
3. 运行安装向导，或完整解压便携版 ZIP 后运行 `RelaxPhoto.exe`。

支持 Windows 10、Windows 11，以及启用了 Desktop Experience 的 Windows Server 2022/2025。程序可离线使用，无需 Microsoft Store 或管理员权限。可在资源管理器的「打开方式」中选择 RelaxPhoto。

## 看图操作

| 操作 | 用法 |
| --- | --- |
| 打开图片 | 拖放、`Ctrl+O`，或运行 `RelaxPhoto.exe "C:\Photos\image.png"` |
| 切换图片 | 方向键、窗口两侧箭头，或左下角的缩略图条 |
| 缩放和平移 | 滚轮、底部缩放滑块或 `+` / `-`；拖动图片可平移 |
| 适应窗口与原始大小 | `Ctrl+0` 适应窗口，`Ctrl+1` 切换到物理像素 1:1 |
| 双击画面 | 在适应窗口和物理像素 1:1 之间切换 |
| 图片属性 | `Ctrl+I` 打开或收起属性面板 |
| Esc | 优先退出全屏，再依次关闭时间编辑、属性面板、缩略图条，最后关闭窗口 |
| 旋转与全屏 | `R` 顺时针旋转当前显示，`F11` 切换全屏 |
| 指定倍率 | 点击底栏百分比，选择预设或输入 2%～1600% |
| 幻灯片 | `F5` 开始或停止，每 4 秒切换，空格停止自动播放，`Esc` 退出全屏 |
| 复制与打印 | `Ctrl+C` 复制整张图片，`Ctrl+P` 打开打印对话框 |
| 缩略图条 | 在缩略图上滚动鼠标滚轮，按目录顺序前后切图 |
| 删除图片 | 点垃圾桶图标或按 `Delete`，确认后移入回收站 |

属性面板显示图片尺寸、拍摄时间和文件位置，并支持复制路径、在资源管理器中定位。JPEG、TIFF 和 PNG 的拍摄时间可以编辑，保存前会验证新时间和解码后的像素。

最大化时上下工具栏常驻，鼠标靠近左右边缘时显示切图按钮。全屏时将鼠标移到底边可显示旋转、缩放和退出全屏按钮，移到左右边缘可显示切图按钮。离开控件并静止两秒后会自动隐藏。按 Esc 或 F11 可退出全屏，恢复原来的缩略图条和属性面板。

首次启动跟随 Windows 显示语言，支持简体中文、繁體中文、English、日本語、한국어，其他语言回退到英文。在「··· → 界面语言」中手动选择后，下次启动继续使用；选「跟随系统」即可恢复自动匹配。主题与背景取色仅在当前窗口生效。详见[界面设计](docs/VIEWER-DESIGN.md)。

## 格式与色彩

- 通过 Windows WIC 打开 JPEG、PNG、BMP、GIF 和 TIFF。GIF 和 TIFF 显示第一帧或第一页。WebP 需要系统安装相应的 WIC 解码器。
- 支持 SDR ICC 色彩管理。浮点 JPEG XR 默认显示为 SDR 预览。若显卡和显示器支持且 Windows 已开启 HDR，可用 `RelaxPhoto.exe --hdr "C:\Photos\image.jxr"` 试用实验性 scRGB 输出。
- 测试范围、基准和设备验证状态见 [测试文档](docs/TESTING.md)。

## 构建

在 Windows 上使用 .NET 10 SDK：

```powershell
dotnet build -c Release
dotnet run --project tests/RelaxPhoto.Tests -c Release --no-build
./scripts/publish-win-x64.ps1
```

默认只发布**依赖系统 x64 .NET 10 Desktop Runtime** 的版本。仅在明确要求自包含时才另行打包。上面的发布脚本生成用于测试的目录。生成当前用户安装包、便携 ZIP 和 SHA256SUMS.txt 时，使用 PowerShell 7 和 [RelaxPack 工具包](docs/PACKAGING.md)：

```powershell
./scripts/package-win-x64.ps1 -Cli C:\Tools\RelaxPack\cli\RelaxPack.Cli.exe
```
