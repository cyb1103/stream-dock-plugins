# Stream Dock 插件集

给 Windows 上的 Stream Dock 做的三个独立插件。可以单独安装，示例布局按 N4 的两排按键和四段旋钮屏设计。下图用固定示例数据绘制。

![Pulse 的两排监控按键](docs/pulse.png)

| 插件 | 放到哪里 | 用途 |
| --- | --- | --- |
| [Pulse 桌面仪表盘](#pulse-桌面仪表盘) | 普通按键 | 负载、温度、网速、键鼠电量、时钟与游戏模式 |
| [键鼠电量](#键鼠电量) | 普通按键 | 单独查看兼容 IQUNIX 键鼠的剩余电量 |
| [N4 长屏歌词](#长屏歌词) | N4 四段旋钮屏 | 显示 QQ 音乐的逐字歌词，控制播放和系统音量 |

## 安装

适用于 Windows 10/11 x64 和 [.NET 8 桌面运行时](https://dotnet.microsoft.com/zh-cn/download/dotnet/8.0)。请选择 Windows 下的 **.NET Desktop Runtime x64**。按键插件需要 Stream Dock 2.9.121 或更高版本，长屏歌词需要 3.0.0 或更高版本。

1. 从 [Releases](https://github.com/cyb1103/stream-dock-plugins/releases) 下载需要的单个 `.sdPlugin.zip`。有开发环境也可以按下文从源码构建。
2. 从系统托盘完全退出 Stream Dock。将压缩包中的整个 `.sdPlugin` 目录解压到 `%APPDATA%\HotSpot\StreamDock\plugins\`，避免重复嵌套文件夹。升级前先备份同名旧目录。
3. 重新打开 Stream Dock，在右侧找到对应分类，将动作拖到按键或旋钮。插件不会写入你的页面配置。

例如电量插件的清单位于 `plugins\io.github.cyb1103.iqbattery.sdPlugin\manifest.json`。如果之前使用本地测试版，两套插件的标识不同，旧按键不会自动切换。建议每个设备同时只用一套读数插件，尤其避免同时运行两份歌词插件。

## Pulse 桌面仪表盘

Pulse 和独立电量插件仅使用普通按键。N4 已实测，其他带普通按键的控制台预计兼容，未逐一实测。长屏歌词专为 N4 的四段旋钮屏设计。

![GPU 利用率和温度表在五个测试值下的变化](docs/gauges.png)

上排扇叶的点亮比例表示 GPU 占用率，与风扇转速无关。下排弧线和指针表示 GPU 温度。温度表采用 0–100 °C 刻度，超过量程时保留真实数字。CPU、内存、显存及键鼠电量也按实时数值填充。数字和图形共用同一次采样。

| 第一列 | 第二列 | 第三列 | 第四列 | 第五列 |
| --- | --- | --- | --- | --- |
| CPU 占用 | GPU 占用 | 内存 | 显存 | 日期和时间 |
| CPU 温度 | GPU 温度 | 下载 / 上传 | 鼠标 | 键盘 |

- 轻按时钟可在自动、强制游戏、强制日常之间切换。自动模式结合前台进程、常见游戏目录和系统全屏状态判断，可能误判。日常约每秒刷新，游戏时约每三秒刷新。
- 网速键的两行分别为下载和上传，K、M、G 对应 KiB/s、MiB/s、GiB/s。多个活动网卡会合计。
- CPU 占用和内存来自 Windows。GPU 读数通过 NVIDIA 驱动的 NVML 获取，默认使用第一块受支持的显卡。
- 内置 CPU 温度动作需有 AIDA64 传感器共享数据。没有 AIDA64 时，可以把 Stream Dock 自带的 CPU 温度动作放到左下角，选择 [锐龙风格背景](docs/Ryzen.png)。是否有温度读数取决于原厂插件和硬件支持。
- Pulse 已包含以下两种电量动作。只需要电量时可选择更小的独立插件。

## 键鼠电量

![无线鼠标、键盘、充电和低电量示例](docs/iqbattery.png)

| 设备 | Windows 硬件标识 | 显示 |
| --- | --- | --- |
| IQUNIX Q101 MS 接收器 | `369B:0184` | 收到有效电量时显示百分比 |
| Q101 MS 有线连接 | `369B:0163` | 充电状态或设备实际报告的电量 |
| IQUNIX 键盘接收器 | `320F:5048` 的 `MI_01` 接口 | 设备实际报告的百分比 |

可见时约每分钟读一次，按键可立即刷新。鼠标插拔 USB 会触发额外查询。红色代表电量不高于 20%，横线表示暂时读不到。

**为什么充电时有时没有数字？** 在测试的 Q101 MS 上，插入电脑 USB 数据线会切到有线模式。官网使用的 `A0 02 25` 查询得到 `A1 02 25 BC`，其中 `BC` 只代表充电。插件还会尝试接收器的汇总查询。任一通道有有效百分比即可显示，只有状态时显示「充电中」。不会把缓存或按时间估算的数字当作当前电量。需要核实时，暂时拔掉数据线，等无线连接恢复后按一次电量键。

同名设备可能使用不同芯片，请按硬件标识确认兼容性。可参考 [Q101 网页驱动](https://q101.iqunix.com/buttons) 和 [社区设备兼容性记录](https://github.com/wushuai0802/myfinder-device-battery/blob/main/docs/compatibility.md)。

## 长屏歌词

**N4 长屏歌词 1.1.5** 仅适配 QQ 音乐 Windows 客户端。同一句仅变色时保持四格分配和文字位置，真正滚动或换句时重新寻找字间空隙。长句滚动时固定缩放比例和上下位置，短句回到中间时恢复自适应排版。四个动作标识保持不变。

![四段拼接的模拟歌词](docs/lyricstrip.png)

1. 在 QQ 音乐 Windows 客户端点亮「词」，建议选择单行横向桌面歌词。
2. 在「N4 长屏歌词」分类中，依次把「歌词 · 第 1 格」至「歌词 · 第 4 格」放到四个旋钮上。插件从本机 QQ 音乐歌词窗口取得画面，保留原有逐字配色。
3. 从左到右按旋钮分别触发上一首、播放或暂停、下一首、静音。旋转任意旋钮调节系统音量。系统媒体键也可能被其他播放器响应。

首次显示歌词动作后，插件会把 QQ 音乐歌词浮窗移到可见屏幕外。切页时停止取图，仍保持浮窗隐藏。正常退出会尝试恢复窗口。异常退出或播放器重启后找不到歌词时，请重新开关「词」。关闭「词」会关闭画面来源。

四格合计 704 × 112 像素。插件优先在中文字符间留出接缝，每秒最多绘制 5 次，只发送变化的分格。英文连写、双语或某些字体可能仍被分割。

## 数据与权限

三个插件只通过本机回环地址连接 Stream Dock。电量查询针对指定 USB HID 接口，不更改按键映射或固件。Pulse 在本机判断游戏状态。歌词插件只匹配 QQ 音乐进程的歌词窗口，图像在内存中处理，不录音、不保存歌词、不上传歌曲。诊断日志可记录时间、状态、计数和异常类型。

本项目为第三方插件，与相关设备或软件厂商无隶属关系。仓库不含用户配置文件、实际歌词画面、浏览器数据或厂商驱动。

## 构建和测试

使用 Windows x64、PowerShell 7 和 .NET 8 SDK，在仓库根目录执行以下命令。

```powershell
./Build.ps1
./tests/Test-Battery.ps1
./tests/Test-Gauges.ps1
dotnet run -c Release --project ./tests/LyricScroll
dotnet ./src/LyricStrip/bin/Release/net8.0-windows/LyricStrip.dll --benchmark
```

构建会生成三个独立的 `dist/*.sdPlugin.zip` 和 `dist/SHA256SUMS`，逐个校验清单、动作标识与压缩包内容。构建及上面的测试不要求连接真实设备，不会修改已安装的插件。

```powershell
# 用固定样例重绘说明图和商城展示图
./Build.ps1 -RefreshPreviews
./store/Render-Previews.ps1
./store/Render-Avatars.ps1

# 可选，向真实鼠标和接收器查询电量
dotnet ./src/PowerKeys/bin/Release/net8.0-windows/PowerKeys.dll --battery-status
```

电量协议实现位于 [Receiver.cs](src/Shared/Receiver.cs)，两个按键插件共用。商城图文和依赖说明见 [store](store/README.md)。
