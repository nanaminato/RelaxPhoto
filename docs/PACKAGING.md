# Windows 发布与优化审查

除非用户明确要求自包含，所有发布都使用 win-x64、Release、框架依赖模式。安装包和便携版都要求目标机事先安装 x64 .NET 10 Desktop Runtime。安装器不会下载运行时。仅安装基础 .NET Runtime 无法运行 WPF。

## 本地构建

1. 安装 .NET 10 SDK 和 PowerShell 7。解压 [RelaxPack 的 Windows x64 工具包](https://github.com/nanaminato/RelaxPack/actions/workflows/windows.yml)，保留 cli 和 engine 目录。默认 CLI 另需 x64 .NET 11 Runtime，仅构建机需要。
2. 在仓库根目录运行 README 中的构建和测试命令。再运行以下命令，脚本会自行重新发布应用。

```powershell
./scripts/package-win-x64.ps1 -Cli C:\Tools\RelaxPack\cli\RelaxPack.Cli.exe
```

也可把 CLI 放入 PATH 或设置 RELAXPACK_CLI。使用源码构建的 CLI 时，通过 -Engine 或 RELAXPACK_ENGINE 指定 win-x64 的 RelaxPack.Bootstrapper.exe。版本取自 RelaxPhoto.dll 的程序集版本前三段，发版前请核对项目版本。安装器按当前用户注册到已安装应用，创建开始菜单快捷方式，不修改文件关联。便携版解压后直接运行。

每次在 artifacts/relaxpack 下创建独立目录，只分发其中 win-x64 目录的 Setup.exe、portable.zip 和 SHA256SUMS.txt。脚本检查 WPF 框架引用、ZIP 文件清单和逐文件 SHA-256。新增语言或应用依赖时同步更新清单。日常 CI 保留原有发布目录检查。手动运行 Windows build 工作流时，两套 Windows 测试通过后再从固定提交构建 RelaxPack，生成额外的分发产物。该任务需要能够读取 RelaxPack 仓库。

## 本次审查与实测

- 旧发布目录有 39,912 字节的 PDB，并可能残留过期文件。发布时跳过调试符号，RelaxPack 使用独立目录。调试符号仍保留在构建目录。旧目录中的文件不会自动清理。
- Windows 10.0.26300、SDK 10.0.300、运行时 10.0.8 下，应用六个文件合计 293,959 字节，ZIP 为 145,256 字节，Setup 为 6,965,904 字节。安装包包含原生安装引擎。追求最小下载量时优先选 ZIP。
- 非交互测试中，五次 4K 和 8K PNG 解码中位数分别为 10.9 和 40.5 毫秒。8K 测试进程峰值工作集为 481,468,416 字节，包含测试数据和临时分配。后续优先分开测量连续切图时 WIC 临时缓冲和缓存占用，再决定是否调整缓存预算。现有渲染对比支持保留 WPF 作为 SDR 默认路径，见 [测试记录](TESTING.md)。
- 本次验证覆盖本地构建、非交互测试、打包与 ZIP 内容。尚未验证 GitHub 工作流、实际安装升级卸载、Server 桌面和 HDR 硬件。
