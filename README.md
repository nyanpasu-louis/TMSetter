# TMSetter

TMSetter 在资源管理器重启后通过 noMeiryoUI 恢复系统字体，并在 TranslucentTB 退出后自动启动它。适用于 Windows 11 x64，需要 .NET 10 Desktop Runtime（x64）。配置窗口和后台监听共用一个可执行文件，无需管理员权限。

## 使用

1. 按下方的[构建步骤](#构建与测试)生成 `dist\TMSetter.exe`，将它放在固定位置，双击打开。仅打开配置窗口不会注册或修改字体。
2. 确认两个路径。可以浏览 noMeiryoUI 的安装文件夹和 TranslucentTB.exe，也可以直接粘贴完整路径。商店版保留预填值即可，无须修改 WindowsApps 文件夹权限。
3. 选择字体和字号，点击底部的「注册监听」。默认使用 Microsoft YaHei UI，9 pt。悬停在字体框上可预览字体，点击路径框可查看或编辑完整路径。若已打开 noMeiryoUI，关闭它后监听程序会应用字体。
4. 左下角显示「监听中」后即可关闭配置窗口。点击状态灯可查看日志或选择「强制修改标题栏字体」。修改配置后点击「保存并应用」。
5. 要停用，请点击「取消注册」。它会停止后台监听并移除登录自启，保留选项和已应用的字体。移动或删除 EXE 之前请先取消注册。要恢复原来的字体，可在注册前用 noMeiryoUI 的「文件」菜单保存原设置，停用监听后再载入并应用。

## 运行方式

- 注册时在当前用户的 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 写入名为 `MeiryoSet` 的值，启动命令为 `"程序完整路径" --watch`。Windows 登录后自动执行，每个桌面会话只保留一份监听。若系统的「启动应用」里禁用了 MeiryoSet，需要在那里重新启用。
- 每 3 秒检查一次桌面外壳。首次注册、保存修改、登录或桌面外壳进程重启后，等待桌面稳定约 3 秒，再将所选字体写入 6 组配置，调用 `noMeiryoUI.exe "配置文件路径" -set`。普通文件夹窗口的开关不会触发。程序不会关闭你手动打开的 noMeiryoUI。
- noMeiryoUI 正常退出后会核对图标、调色板、提示、对话框、菜单的系统字体名称。勾选「强制修改标题栏字体」时增加 `-force`，同时核对标题栏。若应用失败，30 秒后再试一次。
- Windows 11 的标题栏有兼容性限制，强制修改选项默认关闭。部分应用自行绘制的文字、任务栏及部分系统界面不遵循这些字体设置。参见 [noMeiryoUI 的使用限制](https://github.com/Tatsu-syo/noMeiryoUI#known-limitations) 和 [命令行及配置文件实现](https://github.com/Tatsu-syo/noMeiryoUI/blob/master/program/noMeiryoUI.cpp)。
- 桌面就绪后，若本会话中没有 TranslucentTB 进程，则尝试启动它。商店版按本机应用标识调用 [Windows 应用激活接口](https://learn.microsoft.com/windows/win32/api/shobjidl_core/nf-shobjidl_core-iapplicationactivationmanager-activateapplication)，支持版本目录变化。独立版直接使用指定的 EXE。若程序频繁退出，启动间隔逐渐增加到最多 120 秒。手动退出 TranslucentTB 也会触发重新启动。
- 配置、生成的字体文件和日志位于 `%LOCALAPPDATA%\MeiryoSet\` 下的 `settings.json`、`fonts.ini` 和 `watch.log`。日志满 256 KiB 时保留上一份备份。

## 构建与测试

安装 .NET 10 SDK（Windows x64），在项目根目录用 PowerShell 执行。项目只依赖 SDK 自带的框架，NuGet.Config 已清空外部包源。

```powershell
dotnet publish .\src -c Release -p:PublishSingleFile=true -o .\dist
if ($LASTEXITCODE -eq 0) { Copy-Item -LiteralPath .\dist\MeiryoSet.exe -Destination .\dist\TMSetter.exe }
dotnet run --project .\tests -c Release
```

附加参数 `-- --local --render` 会检查这台电脑的默认安装路径、字体、桌面进程和商店激活接口，并在屏幕外渲染窗口，结果写到 `.build\test output`。可追加 `--dark --small` 检查深色窄窗口。测试不会写入自启项、重启资源管理器、改动系统字体或结束第三方应用。
