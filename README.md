# ADB 权限管理器

Windows 10 2004 或更新版本与 Windows 11 的 WinUI 3 桌面工具。通过 USB 调试查看 Android 应用声明的权限，并管理系统允许通过 ADB 修改的权限。

## 使用

1. 把发布包完整解压到一个文件夹，双击 **AdbPermissionTool.exe**。
2. 在 Android 手机的「开发者选项」里打开「USB 调试」，用支持数据传输的 USB 线连接电脑。手机弹出提示时，选择「允许 USB 调试」。
3. 在工具中点「刷新」，搜索应用名称或包名，选中一项权限，再点「授予」「撤销」或「打开设置」。

无需在手机上安装 App。电脑端发布包自带 ADB、.NET 和 Windows App SDK 运行时。文件权限在旧应用上可能分成「读取文件」和「写入文件」，可分别管理。权限按 Android 用户读取和修改。手机连着多个设备时，先在顶部选择目标设备。

运行时权限和部分 Android 开发权限可直接修改，操作后会回读系统状态。签名权限、设备策略固定项和系统固定项显示为只读。常见特殊访问会列出系统设置入口，手机里修改后按 **F5** 刷新。权限已授予时，系统的 AppOps 等限制仍可能影响应用实际访问。若固件不支持读取应用名称，列表会显示包名。

## 本地构建

需要 Windows x64、.NET 10 SDK，以及有 adb.exe、AdbWinApi.dll、AdbWinUsbApi.dll 和 NOTICE.txt 的 Android Platform-Tools 目录。首次恢复 .NET 运行时包可能需要网络。

在仓库根目录运行：

    powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\Publish.ps1 -AdbDirectory C:\path\to\platform-tools

产物在 artifacts\win-x64 目录。仓库里附带应用名称查询组件 app-labels.dex。它通过现有 ADB shell 临时调用 Android 的包管理器读取应用名称，随后删除临时文件。若要重建组件，可用相同目录下的 Java 源文件和 Build.ps1。
