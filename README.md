# Peripheral Battery Widget

极简、高清、零外部依赖的 Windows 外设电量桌面小工具。

参考 **iPhone `accessoryCircularCapacity` 1:10 圆环比例** 与免费可商用字体 **MiSans**（Xiaomi × Monotype），无背景玻璃板，桌面壁纸直透。单文件 exe **仅 84.0 KB**，静止状态下 **0% CPU** 占用。

![8 款主题与柔和雾珠灰毛玻璃菜单](docs/themes-and-menu.png)

## 特性

- **极简轻盈圆环**：直径 `32 DIP`、线宽 `3.2 DIP`（1:10 比例），2× 超采样抗锯齿圆弧 + 1:1 原生像素字体，Per-Monitor V2 DPI 高清适配，轻薄轨道阴影、通透不厚重
- **任意壁纸自适应高清可读**：自动采样小工具背后**真实壁纸亮度**（支持拖动位置和更换壁纸时即时响应 `WM_SETTINGCHANGE` 切换深浅字色），搭配 **`MiSans Medium` 自然字重** 与克制微阴影，在亮色、暗色、中间调与复杂花纹壁纸上都清晰轻盈
- **无背景直透**：仅保留裸圆环与文字，直接悬浮在桌面壁纸上，无任何多余玻璃背板
- **8 款配色主题（曜石黑 + 七彩色）**：`曜石黑`（带细腻银灰高光边）、`烈焰红`、`落日橙`、`琥珀黄`、`翡翠绿`（默认）、`冰川青`、`晴空蓝`、`极光紫`；`≤ 10%` 自动红预警，充电中冰蓝 + 闪电微标
- **柔和雾珠灰毛玻璃托盘菜单**：自绘 `UpdateLayeredWindow` 圆角弹窗，低眩光不刺眼，深浅壁纸都耐看，搭配 `Noto Sans SC Medium` 与极简矢量 `✓`、色板圆点
- **悬停交互分工清晰**
  - **悬停圆环 0.4 秒**：圆环内切换显示预计续航（三层智能估算：百分比斜率 → 毫伏电压斜率 → 保守下界）
  - **悬停圆圈下方设备名字 1 秒**：稳定弹出自绘柔和雾珠灰毛玻璃详情卡（显示电量、预计续航、电池电压、连接状态、设备标识与更新时间，告别系统 ToolTip 时有时无）
- **三模式流畅动画（60 FPS，动画结束即停定时器）**
  - **新设备连上 / 启动首次出现**：经典尖顶 `💧` 水滴在 12 点钟圈内匀速饱满长大 → 渐向下拉伸至极限 → 脱落加速坠落 → 触底瞬间**同步弹起 ~15% 圆环高度回弹水珠**并触发严格留在圈内、由内向外扇形绽放的水花融入绿环 → 双股水流升顶合拢 → `Ease-In-Out Cubic` 回落至实际电量
  - **双击对应圆环刷新**：零冲击 `Ease-In-Out Cubic` 丝滑充至 `100%` → 呼吸涟漪 → 丝滑回落实际电量
  - **电量自然变化**：临界阻尼弹簧平滑过渡
- **仅显示外设电量**（不显示电脑自身电池），支持蓝牙经典、BLE、Logitech HID++ 2.0、Compx 2.4G 接收器、Xbox XInput 与标准 HID Battery System
- **安全只读与防误报保障**
  - 绝不向 2.4G 接收器发送 `CMD 0x01` 等固件探测/配置指令（仅发送经过验证安全的只读电量查询 `CMD 0x04`），防止部分无线鼠标出现短暂断联重连
  - 严格校验蓝牙经典（`BluetoothFindFirstDevice`）与 BLE（WinRT `BluetoothLEDevice.ConnectionStatus`）真实连接状态，杜绝已休眠手柄/耳机误弹
- **桌面常显不易消失**：绑定 `Progman`，按 `Win+D` 或点击桌面不会隐藏；桌面无右键菜单，所有设置集中于右下角系统托盘图标
- **自动刷新**：启动刷新 + **每 1 小时自动刷新一次**；插拔接收器、蓝牙变化、休眠唤醒自动防抖更新

![壁纸自适应对比与悬停详情卡预览](docs/wallpaper-and-card.png)

![新设备出现水滴动画分镜](docs/animation-storyboard.png)

## 目录结构

```text
peripheral-battery-widget/
├── src/
│   └── BatteryWidget.cs          # 完整单文件源码（C# 5.0 / .NET Framework 4.x）
├── docs/
│   ├── themes-and-menu.png       # 8 色主题与托盘菜单预览
│   ├── wallpaper-and-card.png    # 多壁纸自适应与 1 秒详情卡预览
│   ├── animation-storyboard.png  # 水滴动画分镜
│   └── aliases.example.ini       # 通用 2.4G 接收器自定义别名示例
├── build.bat                     # 一键编译脚本（无需 Visual Studio）
├── .gitignore
├── LICENSE                       # MIT License
└── README.md
```

## 快速使用

### 方式一：下载成品（推荐）
前往 [Releases](../../releases) 下载最新 `BatteryWidget-v1.1.0-win-x64.zip`，解压后双击 `BatteryWidget.exe` 即可运行（包内已附带 `fonts/MiSans-Demibold.ttf` 与 `fonts/MiSans-Medium.ttf`）。

### 方式二：自行编译
无需安装 Visual Studio，Windows 自带 .NET Framework 4.x 编译器即可一键编译：

```bat
build.bat
```

编译产物 `BatteryWidget.exe` 会生成在项目根目录。若需最佳数字与标签字体效果，请将 `MiSans-Demibold.ttf`、`MiSans-Medium.ttf` 放到 exe 同级 `fonts/` 目录下（缺少时会自动回退到系统字体）。

## 自定义设备别名

对于共用通用接收器名称（如 `NK mouse NANO dongle`）的 2.4G 无线鼠标，可参考 [`docs/aliases.example.ini`](docs/aliases.example.ini) 创建：

```text
%LOCALAPPDATA%\BatteryWidget\aliases.ini
```

例如：

```ini
compx-373B-10C9=ATK A9
```

程序启动及刷新时会自动应用本地别名，无需向鼠标发送任何固件探测指令。

## 托盘右键菜单

- **窗口层级**：贴合桌面（Win+D 常显）/ 普通窗口（Win+D 常显）/ 始终置顶 / 重置到右上角
- **配色主题**：曜石黑 + 七彩色板（实时生效）
- **锁定位置（穿透点击）**
- **开机自启动**
- **退出**

## 运行环境

- Windows 10 / 11（x64）
- .NET Framework 4.x（系统内置）

## License

[MIT License](LICENSE) · MiSans 字体遵循小米 MiSans 免费商用授权协议（未直接提交至源码树，随 Release 打包分发）。
