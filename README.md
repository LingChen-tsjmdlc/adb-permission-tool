# ADB 权限管理器

Windows 10 2004 或更新版本与 Windows 11 的 WinUI 3 桌面工具。通过 USB 调试查看 Android 应用声明的权限，并管理系统允许通过 ADB 修改的权限。

## 使用

1. 双击 `ADB-Permission-Tool-<版本>-win-x64.msi`，点击「安装」。安装完成后，从开始菜单打开「ADB 权限管理器」。可在 Windows「设置 → 应用」中卸载。
2. 在 Android 手机的「开发者选项」里打开「USB 调试」，用支持数据传输的 USB 线连接电脑。手机弹出提示时，选择「允许 USB 调试」。
3. 在工具中点「刷新」，搜索应用名称或包名，选中一项权限，再点「授予」「撤销」或「打开设置」。

MSI 自带 ADB，安装时需要管理员授权。程序使用电脑上已安装的 .NET 10 Runtime（x64）和 Windows App Runtime 1.8（x64）。缺少 .NET 时，启动窗口会提供微软下载入口。缺少兼容的 Windows App Runtime 时，Windows App SDK 会显示安装提示。

无需在手机上安装 App。文件权限在旧应用上可能分成「读取文件」和「写入文件」，可分别管理。权限按 Android 用户读取和修改。手机连着多个设备时，先在顶部选择目标设备。

运行时权限和部分 Android 开发权限可直接修改，操作后会回读系统状态。签名权限、设备策略固定项和系统固定项显示为只读。常见特殊访问会列出系统设置入口，手机里修改后按 **F5** 刷新。权限已授予时，系统的 AppOps 等限制仍可能影响应用实际访问。若固件不支持读取应用名称，列表会显示包名。

## 本地构建

需要 Windows x64 和 .NET 10 SDK。首次恢复 NuGet 包可能需要网络。

在仓库根目录运行以下命令，生成 `artifacts` 下的 x64 MSI。`-AdbDirectory` 应指向含 `adb.exe`、`AdbWinApi.dll`、`AdbWinUsbApi.dll` 和 `NOTICE.txt` 的 Android Platform-Tools 目录。WiX 工具集由构建自动恢复。

    powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\Build-Installer.ps1 -AdbDirectory C:\path\to\platform-tools

本地调试时，也可直接生成可运行目录。

    powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\Publish.ps1 -AdbDirectory C:\path\to\platform-tools

默认生成 `artifacts\win-x64`。`-AdbDirectory` 可省略。传入该参数时，轻量版会记录本机的 ADB 路径。加上 `-Standalone` 可生成自带运行时和 ADB 的完整包，默认输出到 `artifacts\win-x64-standalone`，此模式需要提供含 `adb.exe`、`AdbWinApi.dll`、`AdbWinUsbApi.dll` 和 `NOTICE.txt` 的 `-AdbDirectory`。

仓库里附带应用名称查询组件 `app-labels.dex`。它通过现有 ADB shell 临时调用 Android 的包管理器读取应用名称，随后删除临时文件。若要重建组件，可用相同目录下的 Java 源文件和 `Build.ps1`。

## GitHub 发布

提交包含工作流和源码的版本后，创建 `v主版本.次版本.修订号` 格式的标签，并推送到 GitHub。例如发布 `v1.0.2`：

    git tag -a v1.0.2 -m "v1.0.2"
    git push origin v1.0.2

GitHub Actions 会从标签对应的提交构建 MSI，使用标签作为应用和安装包的版本号，并将 MSI 上传到同名 Release。工作流使用 GitHub 自动提供的令牌。重新运行时会保留同名 Release 中已有的 MSI。
