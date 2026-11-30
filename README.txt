Airport-Departures 整合版完整源码包 1.2.0
打包日期：2026-12-01

一、直接运行
在Windows 10/11中解压整个文件夹，双击 run.cmd，或运行 bin\Airport-Departures.exe。
需要 .NET Framework 4.8。程序已嵌入所用显示模块、字体和图标，包括厦门 Roboto Black 和法兰克福 T1 Univers LT Std 57 Condensed。
实时航班需要联网；机场服务暂时不可用时会显示更新/离线信息。

二、包含的内容
原有5个机场、7个显示模块：HKG、PEK T2、PEK T3、PKX、CAN T2、CAN T3、XMN。
统一桌面版采用 FIDS 厦门版式及法兰克福 T1、伊丹机械翻页版式，广州沿用原版，并加入东京羽田国际出发版式。机场数据源、航站楼、航班类别、时间窗和屏幕布局可独立选择。
包含全部界面、布局、菜单、快捷键、动画、数据请求、解析、筛选、分页、翻译和缓存实现。
包含原有字体、航司/联盟标志、机场图片、目的地及状态字典。
不包含上海机场研究代码；SHA/PVG还不是整合版中的已完成模块。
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
work\chn-departures：整合版主窗口、统一底栏、机场目录和模块适配。
work\hkg-departures：香港界面与数据源。
work\pek-departures：首都T3界面与数据解析。
work\pek-t2-departures：首都T2界面与数据解析。
work\pkx-departures：大兴界面、数据源及字体图标。
work\can-t2-departures：白云T2界面、数据源与在线目的地名称补全。
work\can-t3-departures：白云T3界面及数据源。
work\xmn-departures：高崎T3/T4界面、航班获取和筛选。
work\shared-departures：首都机场传输层、共同筛选规则、语言/状态字典和共用显示支持。
见 SOURCE-MAP.txt、DATA-SOURCES.txt 了解具体入口。

修改任一机场模块后，应重新运行 build.cmd。
整合版采用嵌入程序集的方式，不能仅修改原来 outputs 内的机场EXE而不重新编译整合版。
每次编译产生 modules.tsv，记录实际嵌入模块的版本和SHA256。
新增机场时需要同时扩展主窗口机场目录、适配层、嵌入模块表和 build-all.ps1。

五、版本与许可证
本包主程序版本 1.2.0。新增东京羽田国际出发大屏及航司短标。航司 Logo 图鉴增加羽田、首都 T2／T3、大兴、广州、厦门及法兰克福客运筛选。
根目录暂不指定统一开源许可证；是否采用GPL及具体版本留待作者发布时决定。
源码可供查看和本地修改运行，收到源码不等于已获得不限范围的公开再分发授权。
已有上游许可保留在 licenses，字体、标志、图片、字典及机场数据的说明见 THIRD-PARTY-NOTICES.txt。
尚未确定许可证前，本包不宣称整体已按GPL或MIT发布。

files.sha256.tsv 用于核对打包文件完整性。编译产生/重写图标和输出文件后，其内容可能正常变化。

六、整合版屏保
bin\Airport-Departures.scr 为单独的Windows屏幕保护程序。
默认完成当前类别的全部分页及语言后，再向上滚动切换下一类别。
顺序：首都T3国内、T3国际、T2国内、T2国际，大兴国内、国际，白云T2国内、国际、T3国内、国际，高崎T3国内、国际、T4国内，香港。
厦门横屏；首都T2固定2×2，其余默认3屏。无数据或持续离线时等待45秒后跳到下一项。
采用轮播的显示器同步显示，按各屏尺寸等比缩放并保留黑边。通过屏保设置可逐显示器选择独立航显，并设置版式、数据源、航站楼、时间窗及布局。支持运行时插拔显示器。
鼠标移动、按键或单击退出屏保。支持 /s、/c、/p 参数。
可双击 preview-saver.cmd 全屏试运行，移动鼠标退出。
一键编译会同时生成 outputs\airport-departures\Airport-Departures.exe 和 Airport-Departures.scr。
屏保代码：work\chn-departures\ChnScreenSaver.cs；检查：ChnSaverChecks.cs。

安装屏保：将整个源码包解压到固定目录后，双击 install-saver.cmd 打开Windows屏幕保护程序设置；选择Airport-Departures，设置等待时间并应用。安装后不要移动或删除bin中的SCR文件。
也可单独将Airport-Departures.scr保存在固定目录，按Windows屏保安装方式安装。
