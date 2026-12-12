# 日刻

日刻是 Windows 桌面时钟、事项计时器和每日记事本。

## 安装

1. 在 Windows 10 或 11（x64）上安装 **.NET Framework 4.7.2 Developer Pack**。构建需要开发工具包。[微软下载页](https://dotnet.microsoft.com/en-us/download/dotnet-framework/net472)
2. 在 GitHub 仓库页面选择 **Code → Download ZIP**，解压到一个固定目录。已安装 Git 的话，也可以运行 `git clone https://github.com/LaZzyyyyy/day-clock.git`。
3. 在解压或克隆后的项目目录中打开 PowerShell，运行以下命令。

   ```powershell
   powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\Build.ps1
   ```

   如果从 ZIP 解压后 Windows 阻止运行脚本，核对 `Build.ps1` 后，可运行 `Unblock-File -LiteralPath .\Build.ps1` 并重试。

4. 打开 `build` 文件夹，双击 `DayClock.exe` 启动。要添加桌面快捷方式，右键该文件并选择 **发送到 → 桌面快捷方式**。在 Windows 11 上可先点 **显示更多选项**。

使用 Git 安装后，可先从托盘退出日刻，再运行 `git pull --ff-only` 并重新构建。原来的快捷方式仍指向同一个程序。

## 使用

- **记录事项**。输入名称并点击「开始事项」，做完后点击「结束事项」。下一件事项沿用上一件的结束时刻。首次记录可以通过「补记开始时间」填入实际开始时间，例如昨晚的入睡时间。
- **插入小事件**。主事项计时期间，点击「插入小事件」，填写名称后开始。结束小事件时，主事项继续计时。时间线会将小事件缩进显示在主事项下。点击「结束事项和小事件」会同时结束两项计时。
- **回顾与记事**。用日期控件切换日志。跨午夜的事项会按天显示，记事随日期切换并自动保存。
- **托盘操作**。点窗口右上角的 **×** 会隐藏到系统托盘，计时继续。双击托盘图标恢复窗口，右键可选「退出日刻」。如果没有看到图标，查看托盘里的隐藏图标。

## 本地记录

事项、小事件、计时状态和每日记事保存在本机的 `%LOCALAPPDATA%\DayClock\journal.json`。每次覆盖保存时，上一份记录保存在同目录的 `journal.backup.json`。通过「⋯ → 导出存档」可将完整记录另存为 JSON。

如果主记录损坏，先退出日刻并保留原文件，再将确认可用的 `journal.backup.json` 副本放到同目录并命名为 `journal.json`。

桌面版还没有记录时，可通过「⋯ → 导入存档」导入备份或此前导出的 JSON。若要迁移旧版网页记录，可在旧页面的开发者工具中运行 `copy(localStorage.getItem('day-clock.journal.v1'))`，然后将复制的内容保存为 UTF-8 JSON 文件。
