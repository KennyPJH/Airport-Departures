# Airport-Departures 1.2.5a · 机场航站楼出发航班实时大屏

把机场航站楼里的出发航班大屏带到 Windows 桌面。

**Airport-Departures** 是一款面向航空爱好者的 Windows 航班显示程序，提供多座机场的实时出发航班信息，界面参考各机场的航显样式。可以作为桌面窗口使用，也可以全屏展示，或用作自动轮播的 Windows 屏幕保护程序。

**1.2.5** 提高 14 项屏保轮播在高分辨率屏幕上的清晰度，滚动时只重绘变化区域。Windows 包包含屏保卸载脚本。

**1.2.5a** 修复厦门机场重复航班记录导致的崩溃。数据不完整时，航显保留上一次成功加载的数据，并在一分钟后重试。

**1.2.4** 修复屏保安装脚本登记路径时带入多余引号的问题，便于在 Windows 屏保设置中选择和管理 Airport-Departures。

**1.2.3** 修复 Windows 发布包的模块加载问题，主程序和屏保随包提供 DLL 探测配置。羽田简体中文名称修正为「洛杉矶」。

**1.2.2** 主程序可按版式分别设置自动翻页和语言切换间隔。羽田版式的 SAS 短标使用矢量字标重制。

**1.2.1** 将十套版式统一为独立 DLL 和资源索引，合并白云、首都、大兴和厦门的重复数据读取代码。厦门的桌面和屏保轮播使用同一套版式，羽田每屏行数随显示区域调整。

**1.2.0** 新增东京羽田国际出发大屏。每屏行数随可用高度变化，多个共享号另起行，英中与日韩双语轮换，执飞和共享航班各有独立短牌，航站楼、登机口和变更提示按实拍排版。[实拍比对与素材来源](docs/haneda-display.md)

> 本项目是个人开发的非官方应用，与所展示的机场及航空公司没有隶属关系。航班数据取自各模块现有的公开查询渠道；数据更新、字段完整性及可用性取决于上游服务。实际乘机请以机场和航空公司的信息为准。

## 支持的机场

| 机场 | 航站楼与航班类别 |
| --- | --- |
| 北京首都 PEK | T3 国内、T3 国际/港澳台、T2 国内、T2 国际/港澳台 |
| 北京大兴 PKX | 国内、国际/港澳台 |
| 广州白云 CAN | T2 国内、T2 国际/港澳台、T3 国内、T3 国际/港澳台 |
| 厦门高崎 XMN | T3 国内、T3 国际/港澳台、T4 国内 |
| 香港 HKG | 离港航班 |
| 法兰克福 FRA | 全部（含铁路联运）、T1、T3 |
| 东京羽田 HND | 全部、T1、T2、T3，可选国内或国际 |
| 大阪伊丹 ITM | 全部 |

程序提供 10 种 UI 版式。北京首都和广州白云的 T2、T3 各有独立版式，法兰克福 T1 和大阪伊丹使用机械翻牌。

## 主要功能

- **多机场航显界面**：各机场沿用各自的排版、字体、颜色和显示内容。
- **航班信息更新**：展示航班号、目的地/经停地、计划时间、登机口、状态等；登机时间、延误原因等附加字段按模块和数据源支持情况显示。
- **共享代码显示**：按机场样式展示执飞航班与共享航班，支持航司图标、共享代码轮换及部分模块的航空联盟标志切换。
- **语言切换**：支持中英文轮换；部分国际/港澳台模块还支持目的地当地语言。可按 `E` 手动切换。
- **动画与滚动**：支持翻页、语言切换、共享代码切换和超长文字滚动，具体方式保留各机场的显示规则。
- **显示布局**：支持全屏及模块提供的分屏设置。
- **统一底栏**：集中选择机场、航站楼、版式、航班类别、时间窗和布局，显示更新时间及数据源当地时间。
- **Windows 屏保**：可按显示器选择同步轮播 14 项，或使用独立航显配置。

## 下载与运行

1.2.5a 的 Windows 包文件名为 `Airport-Departures-Windows-1.2.5a.zip`。可使用 Windows 包或按下文从源码构建。

如要设置空闲时自动显示航班，请看[屏幕保护程序](#屏幕保护程序)。

1. 双击 `run.cmd` 启动 Airport-Departures。要查看羽田航班，在「机场 / 数据源」中选择「东京 · 羽田机场」。
2. 从底栏或右键菜单先选机场，再按需选择航站楼。切换机场会自动选用对应版式。首都机场默认 T3，白云机场默认 T2，改选具体航站楼会切换版式，选择「全部」则沿用当前版式。也可单独调整 UI 版式、航班类别、时间窗和屏幕布局。
3. 使用 `F11` 或双击大屏进入全屏，按 `Esc` 退出全屏。

右键菜单或底栏的「选项 → 自动播放」可以分别设定翻页和语言切换间隔。设置按 UI 版式保存，可选「版式默认」恢复原节奏。羽田默认每 12 秒切换语言，可以改为 5 秒或 8 秒。法兰克福 T1 和伊丹同时显示双语，只提供翻页间隔。

桌面和独立屏保均可选「24 小时」，按当前时间向后滚动，跨午夜时显示数据源已公布的次日航班。

程序适用于 **Windows 10/11、.NET Framework 4.8**，实时航班查询需要联网。解压或移动时请保留整个运行目录。桌面程序与屏保共用同级的 `modules/`、`resources/` 和 `assets/`，并各自使用同名的 `.config` 文件定位 DLL，包含厦门的 Roboto Black 与法兰克福 T1 的 Univers LT Std 57 Condensed。

### 常用快捷键

| 快捷键 | 功能 |
| --- | --- |
| `E` | 切换语言 |
| `F5` | 立即刷新航班 |
| `F6` / `F7` | 选择国内 / 国际及港澳台类别，按当前机场支持情况生效 |
| `F9` | 切换到下一个 UI 版式，继续使用当前机场和航站楼的数据 |
| `←` / `→`、`PageUp` / `PageDown` | 翻页 |
| `Space` | 暂停或恢复自动翻页 |
| `Ctrl + 1～4` | 调整当前模块支持的并排屏数 |
| `F11` | 全屏或退出全屏 |
| `Esc` | 退出全屏 |

## 屏幕保护程序

### 安装与启用

1. **解压到固定位置。** 从 Releases 下载 Windows ZIP 并完整解压。保留整个 `bin/` 目录，包括 `Airport-Departures.scr`、`Airport-Departures.scr.config`，以及 `modules/`、`resources/` 和 `assets/`。源码用户先运行 `build.cmd`，以上文件位于 `outputs/airport-departures/`。
2. **打开 Windows 屏保设置。** 双击解压目录或源码根目录的 `install-saver.cmd`。也可以右键单击运行目录里的 `Airport-Departures.scr`，选择「安装」。以后可从 Windows 的「设置 → 个性化 → 锁屏界面 → 屏幕保护程序」重新打开该窗口。[Microsoft 的屏保设置说明](https://support.microsoft.com/zh-cn/windows/experience/configure-a-screen-saver-in-windows)
3. **选择屏保和等待时间。** 确认「屏幕保护程序」下拉框选中 **Airport-Departures**，将「等待」设为所需的空闲分钟数。点击「应用」或「确定」，Windows 会在达到该空闲时间后自动启动屏保。
4. **按显示器配置。** 在 Windows 屏保窗口点「设置…」，在 Airport-Departures 窗口的「显示器」下拉框逐屏选择「14 项轮播」或「独立航显」。独立航显可设置机场、航站楼、UI 版式、航班类别、时间窗和屏幕布局。布局列表随版式变化。逐屏设置后点击「确定」保存，再在 Windows 屏保窗口应用。

点击 Windows 屏保窗口中的「预览」，或双击 `preview-saver.cmd`，可立即全屏测试。移动鼠标或按键即可退出。若预览正常但空闲时看不到屏保，检查 Windows 的关闭显示器和睡眠时间是否早于屏保的「等待」时间。移动或升级解压目录后，从新位置重新运行 `install-saver.cmd`。

### 卸载屏保

先关闭 Windows 的「屏幕保护程序设置」窗口，再双击 `uninstall-saver.cmd`。脚本清除当前用户的 Airport-Departures 屏保登记，并关闭该屏保的空闲启动。重新打开 Windows 屏保设置即可刷新列表。桌面程序、运行资源和逐屏配置保留。

如果曾手动把 `Airport-Departures.scr` 复制到 Windows 或 System32 目录，Windows 仍可从该目录找到它。请移除当时手动复制的那份文件，再重新打开设置。

### 轮播顺序

选择轮播的显示器同步按以下顺序循环：

**首都 T3 国内 → T3 国际/港澳台 → T2 国内 → T2 国际/港澳台 → 大兴国内 → 大兴国际/港澳台 → 白云 T2 国内 → T2 国际/港澳台 → T3 国内 → T3 国际/港澳台 → 高崎 T3 国内 → T3 国际/港澳台 → T4 国内 → 香港。**

每一项完成当前全部分页和语言后，再通过向上滚动动画切换到下一项。厦门三项使用高崎横屏版式。无可显示航班或持续读取失败时，等待 45 秒后跳到下一项。

独立航显的显示器持续使用自己的配置，可与轮播显示器同时运行。新增显示器默认使用 14 项轮播。Windows 设置内的小预览使用主屏配置。

## 从源码编译

仓库包含所有模块的 UI、动画、数据获取与解析、筛选、分页、多语言字典及资源。预编译的 EXE、SCR 和完整交付包放在 Releases，不放入普通代码提交。

1. 下载或克隆仓库，保留整个目录结构。
2. 在 Windows 上双击 `build.cmd`。
3. 完成后，`outputs/airport-departures/` 是完整运行目录，可用项目根目录的 `run.cmd` 启动，或整体复制到另一位置运行。

也可以在 Windows PowerShell 中执行：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build-all.ps1
```

编译并运行离线界面检查：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build-all.ps1 -Check
```

检查构建还会生成 Airport-Checks.exe、测试资源索引和 validation/。Windows 运行包可在检查通过后由 `python tools/build/package-windows.py 1.2.5a` 生成，包含 EXE、SCR、配套配置及运行资源。

构建使用 Windows PowerShell 与 .NET Framework C# 编译器，不需要安装 NuGet 依赖或 Visual Studio。请先确保 .NET Framework 4.8 可用。

### 航司 Logo 图鉴

在浏览器打开 [航司 Logo 图鉴](docs/airline-logo-catalog.html)，可按航司代码、名称、机场客运和联盟筛选。机场客运包括浦东、香港、法兰克福、羽田、北京首都 T2／T3、大兴、广州白云 T2／T3 和厦门高崎。图鉴提供共享圆徽章、共享方标，并按大屏基准尺寸并排展示伊丹长标（176 × 38）和羽田短标（52 × 26）。

2026 年 12 月 1 日核对法兰克福机场英、德文旅客航司名录，共 91 个条目。HiSky 和 easyJet 各匹配两个航班代码，图鉴按代码展示。名录也收录已公布开航日期的航司。[法兰克福机场官网](https://www.frankfurt-airport.com/en/flights-and-transfer/airlines-a-to-z.html) · [逐家核对表](docs/fra-airline-coverage.tsv)

[Logo 清晰度检查](docs/airline-logo-quality.md)记录已修正的裁切、原图来源和仍受位图分辨率限制的条目。

伊丹专用[标牌图像](assets/logos/itami-assets/plates/)包括 HD 的通栏蓝黄底、7G 的黑底白标。新增标牌使用航司的完整标志或已发布字标，保留素材比例。修改时在 [素材来源表](assets/logos/itami-assets/sources.tsv) 记录原图出处，运行 `draw_plates.py 航司代码` 更新成品。共享资源的目录和选取顺序见 [资源清单脚本](src/app/airline-resources.ps1)。

[浦东客运核对表](docs/pvg-airline-coverage.tsv) 以 2026-11-30 上海机场官网的浦东 T1/T2 客运名录为主。TransNusa 有万鸦老至浦东的公开航线记录，独立标注。Parata Air 的浦东出发航班计划于 2026-12-22 起运营。该表按客运航司核对，季节班次与实际执行以航班时刻为准。[上海机场名录](https://www.shanghaiairport.com/airlines/) · [TransNusa 航线披露](https://www.hkexnews.hk/listedco/listconews/sehk/2025/0827/2025082700395.pdf) · [Parata Air 时刻](https://www.flightsfrom.com/PVG-YNY)

[香港客运核对表](docs/hkg-airline-coverage.tsv) 记录 2026-12-01 香港机场官网客运名录的 95 个航司代码，每个代码均有圆徽、方标和伊丹横向标牌。实际执飞以航班时刻为准。[香港机场名录](https://www.hongkongairport.com/en/flights/airlines-information/airlines.page)

[北京、广州、厦门客运核对表](docs/airport-airline-coverage.tsv) 按机场名录和公布的出港班表记录航司。一家航司可同时出现在多个航站楼。大兴采用 12 月 1–2 日出港样本，低频航线可能未出现在这两天。羽田沿用[羽田客运与共享号覆盖表](docs/haneda-display.md#标志与数据)，仅在共享栏出现的代码可单独筛选。

[联盟核对表](docs/alliance-airline-coverage.tsv) 记录同日的 26 家星空联盟正式成员、18 家天合联盟正式成员和 16 个寰宇一家在运营品牌（Alaska 与 Hawaiian 分列）。另记录资料中已列出的合作伙伴、暂停和待加入状态。韩亚在核对日仍属星空联盟，计划自 2026-12-17 起退出。[星空联盟成员](https://www.aircanada.com/us/en/aco/home/book/routes-and-partners/star-alliance-and-other-airline-partners/star-alliance.html) · [天合联盟成员](https://www.flysas.com/gb-en/about-us/skyteam) · [寰宇一家成员](https://www.oneworld.com/members) · [韩亚退出公告](https://newsroom.lufthansagroup.com/en/asiana-airlines-to-exit-star-alliance/)

更新素材后，从仓库根目录重新生成并更新图鉴：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build-all.ps1 -Check
if ($LASTEXITCODE -eq 0) {
    Copy-Item .\outputs\airport-departures\validation\airline-logo-catalog.html .\docs\airline-logo-catalog.html
}
```

### 代码结构

| 目录 | 内容 |
| --- | --- |
| `src/app/` | 主窗口、统一底栏、机场目录、模块适配和轮播屏保 |
| `src/ui/` | 每套 UI 版式独立成目录，例如 `xmn-departures/` 和 `hnd-departures/`，共用宿主在 `shared/` |
| `src/data/` | 按机场 IATA 代码归档读取与解析，白云和首都的航站楼共用读取实现 |
| `src/shared/` | 共用显示规则、多语言和资源加载 |
| `assets/` | Logo、字体、界面图片和字典 |

程序从 `modules/` 加载十套版式。厦门、法兰克福 T1、伊丹和羽田分别使用 `XMN.dll`、`FRA_T1.dll`、`ITM.dll` 和 `HND.dll`，共用数据模型和工具在 `Fids.Core.dll`。`resources/` 按程序集索引字体、Logo、界面图片和字典，内容相同的运行资源共享文件。`modules.tsv` 记录本次构建的模块路径、版本和 SHA-256，离线检查据此核对产物。启动时按已知模块名定位 DLL。修改源码或素材后运行根目录的 `build.cmd`。

主程序中手动切换版式会保留已选机场、航站楼和时间窗。新选版式不支持当前布局时，临时使用该版式的默认布局，切回时恢复。

法兰克福 T1 的翻牌通过 FRA_T1.tsv 索引从运行目录加载 `UniversLTStd-Cn.otf`。源码构建使用项目字体目录里的 OTF，无需在 Windows 安装字体。

更多细节见 [代码索引](SOURCE-MAP.txt)、[数据源说明](DATA-SOURCES.txt) 和 [第三方资源说明](THIRD-PARTY-NOTICES.txt)。

## 问题反馈

欢迎通过 **Issues** 反馈显示错误、数据读取问题和功能建议。建议附上：

- 程序版本、Windows 版本、屏幕分辨率和缩放比例；
- 机场、航站楼、航班类别和显示语言；
- 航班号及日期、实际看到的问题与预期结果；
- 必要的截图，并遮挡个人信息。

接口临时故障与界面问题可能有不同原因；完整的复现信息有助于定位。

## 许可证与第三方资源

已有上游许可保留在 [`licenses/`](licenses/)。字体、航空公司/联盟标志、机场图片及数据源保留各自权利，不因代码公开而自动改为同一许可证。公开分发前应结合持有的授权核对相关资源，详见 [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt)。

## 致谢

感谢参与厦门高崎版式开发的合作者，以及提供实拍图、航司素材、测试反馈和改进建议的使用者。
