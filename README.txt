Airport-Departures 源码包 1.2.5a
打包日期：2026-12-01

一、直接运行
在 Windows 10/11 中解压整个文件夹，双击 run.cmd。源码版需先运行 build.cmd。
需要 .NET Framework 4.8。保留 EXE、SCR、同名的 .config 和同级的 modules、resources、assets 目录。桌面程序和屏保共用显示模块、字体及图标资源。
实时航班需要联网；机场服务暂时不可用时会显示更新/离线信息。

二、包含的内容
十套版式分别编译为 DLL，桌面和屏保共用同一套模块。
主程序按机场选择版式。首都默认 T3，白云默认 T2，切换具体航站楼会切换版式，选择「全部」会沿用当前版式。UI 版式也可手动调整。
包含全部界面、布局、菜单、快捷键、动画、数据请求、解析、筛选、分页、翻译和缓存实现。
包含原有字体、航司/联盟标志、机场图片、目的地及状态字典。
不包含个人运行缓存、日志、账号、浏览器资料或用户截图。

三、从零编译
关闭正在运行的本目录程序，双击 build.cmd。
脚本使用Windows自带的Windows PowerShell与 .NET Framework C#编译器，无需NuGet包或Visual Studio。
如果缺少 .NET Framework 4.8，应先安装运行环境。
构建将桌面 EXE 和屏保 SCR 输出到 outputs\airport-departures\。run.cmd 优先打开重新编译的 EXE。
也可在Windows PowerShell中运行：
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build-all.ps1

完整编译并检查所有显示模块：
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build-all.ps1 -Check
检查结果位于 outputs\airport-departures\validation\result.txt。
检查不会连接机场接口，也不会读取/修改桌面快捷方式或安装屏保。

四、修改与扩展
src\app：主窗口、统一底栏、机场目录和模块适配。
src\ui：每套 UI 版式独立成目录，共用窗口宿主位于 shared。
src\data：按机场 IATA 代码归档航班数据源，共用数据模型和传输逻辑位于 shared。
src\shared：共同筛选规则、语言及显示支持。
assets：Logo、字体、界面图片及字典。
见 SOURCE-MAP.txt、DATA-SOURCES.txt 了解具体入口。

修改任一机场模块后，应重新运行 build.cmd。
运行时从 modules 加载机场 DLL。请在修改源码或素材后重新构建完整运行目录。
每次编译产生 modules.tsv，记录模块路径、版本和 SHA-256，供构建检查使用。厦门、法兰克福 T1、伊丹、羽田分别有独立 DLL 和同名资源索引。
新增机场时需要同时扩展主窗口机场目录、适配层和 build-all.ps1 的模块配置。

五、版本与许可证
本包主程序版本 1.2.5a。修复厦门机场重复航班记录导致的崩溃。数据不完整时保留上次成功加载的数据，并在一分钟后重试。
根目录暂不指定统一开源许可证；是否采用GPL及具体版本留待作者发布时决定。
源码可供查看和本地修改运行，收到源码不等于已获得不限范围的公开再分发授权。
已有上游许可保留在 licenses，字体、标志、图片、字典及机场数据的说明见 THIRD-PARTY-NOTICES.txt。
尚未确定许可证前，本包不宣称整体已按GPL或MIT发布。

六、屏幕保护程序
Airport-Departures.scr 为 Windows 屏幕保护程序，使用与桌面程序同级的运行资源。
默认完成当前类别的全部分页及语言后，再向上滚动切换下一类别。
顺序：首都T3国内、T3国际、T2国内、T2国际，大兴国内、国际，白云T2国内、国际、T3国内、国际，高崎T3国内、国际、T4国内，香港。
厦门三项使用高崎横屏版式；首都T2固定2×2，其余默认3屏。无数据或持续离线时等待45秒后跳到下一项。
采用轮播的显示器同步显示，按各屏尺寸等比缩放并保留黑边。通过屏保设置可逐显示器选择独立航显，并设置机场、航站楼、版式、航班类别、时间窗及布局。支持运行时插拔显示器。
鼠标移动、按键或单击退出屏保。支持 /s、/c、/p 参数。
可双击 preview-saver.cmd 全屏试运行，移动鼠标退出。
一键编译会同时生成 outputs\airport-departures\Airport-Departures.exe 和 Airport-Departures.scr。
屏保代码：src\app\ChnScreenSaver.cs；检查：ChnSaverChecks.cs。

安装屏保：将整个运行目录放在固定位置，双击 install-saver.cmd，或右键单击运行目录中的 Airport-Departures.scr 并选择安装。打开 Windows 屏保设置后设置等待时间并应用。
卸载屏保：关闭 Windows 屏幕保护程序设置，双击 uninstall-saver.cmd，再重新打开设置。保留桌面程序及逐屏配置。
