FIDS Desktop 1.4.0 — 机场出发航班显示屏
整理日期：2026-11-27

桌面版启动与右键菜单
  双击 bin\FIDS-Desktop.exe，默认打开厦门样式和厦门机场数据。
  右键可选择「UI 版式」「数据源」「时间窗」和「屏幕布局」。切换版式（含 F9）时自动选对应机场，保留时间窗和布局，随后可手动改源。
  四种版式均可使用广州 T2、厦门、首都 T2/T3、大兴、羽田、伊丹、法兰克福及演示数据。
  时间窗可设为 1、2、3、4、6 或 8 小时。航司和机场未提供的字段留空。
  四种版式均支持单屏、双屏并排和双屏叠放。厦门还支持专用竖屏，广州和法兰克福还支持三／四屏并排。
  切换版式后，如原布局在新版式中不可用，暂用自动布局，切回时恢复原选择。
  厦门界面右键「航站楼 / 航班」可选全部、T3 国内、T3 国际／港澳台或 T4。
  右键「屏幕布局」可在横屏 16:9 与竖屏 9:16 间切换。
  F11 或双击切换全屏，F5 刷新，E 立即切换航班行语言，方向键翻页，空格暂停轮播。
  航班数据每页依次显示中文和英文，各停留 12 秒。
  在「数据源」选择「厦门 · XMN（演示）」，也可用 --demo 启动样例。
  需要直接打开广州模式时使用 --can。

伊丹式机械翻页
  双击 ITAMI.cmd，默认使用广州白云 T2 的实时数据。
  东京羽田（HND）可选国内、国际或全部出港航班，直接读取机场官网，每五分钟刷新。
  羽田以日本当地时间显示，目的地采用官网的日文及英文名称。
  大阪伊丹（ITM）实时出港来自 AirportsBoard，每五分钟刷新。次日航班以该来源已发布的记录为准。
  「时间窗」同时适用于实时源和伊丹演示。演示从样本首班的 15:00 开始筛选。
  大兴机场（PKX）直接读取机场移动官网的公开出港数据，每五分钟刷新。
  变更时刻、登机口和状态使用官网字段。官网尚未给出登机口时留空。
  ITAMI.cmd --xmn 直接使用厦门，ITAMI.cmd --demo 直接使用伊丹演示。
  每页八行，每 15 秒自动翻页。方向键翻页，空格暂停，F5 刷新，F11 或双击切换全屏。
  广州变更栏显示官方预计起飞时刻；厦门源无独立变更时刻时留空。
  航班取消时在变更栏显示「欠航 / Cancelled」。其余状态显示于备注。

厦门航班数据
  旅客出发官网 https://www.xiamenairport.com.cn/hbxx/hbxx.aspx
  获取官网完整出发分页，每五分钟刷新。实际起飞超过 15 分钟的记录自动隐藏。
  尚未开始值机，以及状态为空且没有实际起飞时间的航班暂不显示。
  最晚显示次日 04:00。网页只给时分时，日期根据官网分页顺序与跨午夜位置推定。
  「计划起飞」直接取官网「预计起飞」列。预计登机按国内提前 40 分钟、国际及港澳台提前 45 分钟推算。
  官网未返回起飞时刻或航班类别无法确认时，相应时刻留空。
  官网航班号字段列出共享号时，将其放在主航班号下方显示。
  页脚显示官网数据发布时间。读取失败或数据过旧时标记上次数据。

以下是原广州模式的说明。

这是可独立编译的 Windows WinForms 项目，包含广州 T2 1.3.0 绘图和数据逻辑。
没有混入首都机场或大兴机场程序；代码保留历史命名空间 PkxDepartures，
以避免打包时改动业务逻辑。广州模式的数据源与筛选均对应 CAN T2。

一、编译
环境：Windows 10/11，已安装 .NET Framework 4.8，Windows PowerShell 5.1。
无需 Visual Studio、NuGet、Python 或其他机场项目，也不需要 API 密钥。
解压到任意目录（允许中文和空格），双击 build.cmd。
成功后运行 bin\FIDS-Desktop.exe。
也可在 PowerShell 中执行：
  powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
指定输出位置：
  .\build.ps1 -OutputPath 'D:\My App\FIDS-Desktop.exe'
编译调用 Windows 自带的 .NET Framework C# 编译器，不会安装依赖。

二、目录
build.ps1 / build.cmd       根目录编译入口
src\can-t2-departures      窗口、绘图、航班来源、名称查询、机场字典与航司图案
src\shared-departures      多语种目的地、状态译文及文字绘制代码
tests                      离线名称查询测试、厦门冒烟测试及可选真实联网测试
licenses                   思源黑体、Roboto 的 OFL 许可
LICENSE                    自有代码采用 MIT 许可
THIRD-PARTY-NOTICES.txt     第三方字体、图案和数据的来源及授权边界

三、主要功能及快捷键
固定每屏20行；默认三屏16:9；支持1至4屏并排、国内/国际港澳台及混合分组。
E：切换语言；F5：更新；F6/F7/F8：国内/国际港澳台/混合。
Ctrl+1/2/3/4：并排屏数；左右方向键：翻页；空格：暂停；F11/双击：全屏。
国内中文12秒→英文12秒；国际中文12秒→英文12秒→目的地语言12秒。
混合模式在目的地语言阶段国内栏显示中文，之后与国际栏同步切换英文。
实际承运号停留5秒，共享号各停留1秒，向上滚动过渡另计0.36秒。
长目的地及状态向左滚动；分隔线在最上层；待定登机口整格留空。

四、数据及自动名称查询
航班来源：白云机场官方机场通 https://mobile.baiyunairport.com/
接口：https://api.baiyunairport.top/flight-info/queryDisplayScreen
筛选 CAN 出发、T2、W/Z客运、未删除记录；按页获取，每分钟刷新。
登机时间使用官方 boardTime，不应一概解释为实际开始登机时间。
接口未公开承诺长期稳定性，字段缺失时留空；失败保留上次航班并重试。

PER 已内置为珀斯 / Perth。新目的地或经停三字代码后台查询 Wikidata，
按机场服务城市取中英文与当地文字，手工核对的机场名称优先。
多城市歧义、名称不完整或联网失败时保留原资料；不编造城市名称。
当地文字/状态译文缺失时回退英文；当地语言选择沿用现有国家优先规则。
缓存：%LOCALAPPDATA%\CAN-T2-Departures\destination-cache.json
30天后后台更新，失败继续使用旧缓存。失败重试间隔逐步增加为
5分钟、15分钟、1小时、6小时、24小时。查询成功在正常切页时显示。
在线服务：https://query.wikidata.org/

五、公开源码版的字体处理
思源黑体 CN Medium 和 Roboto Black 900 随包附带，按 OFL 内嵌。
厦门模式的航班号、共享航班号、日期时间、计划起飞、登机时间、英文目的地和英文状态使用 Roboto Black 900。登机口采用常规字重。
Arial、Tahoma、Nirmala UI、Leelawadee UI、Segoe UI、Ebrima、Malgun Gothic、
Myanmar Text 使用 Windows 已安装字体；不附带或嵌入微软字体二进制文件。
运行电脑应安装对应语言的 Windows 字体或语言功能，否则可能使用系统替代字体。
源码发布包中的可执行文件由本地构建生成。

六、验证
离线测试：
  powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\run-tests.ps1
厦门界面及航班解析冒烟测试（先编译）：
  powershell.exe -NoProfile -Sta -ExecutionPolicy Bypass -File .\tests\run-xmn-smoke.ps1
真实联网名称查询及官方航班/界面检查（需联网）：
  powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\run-tests.ps1 -Live
测试产物保存在 test-results，编译产物在 bin，均已加入 .gitignore。
测试包括后台查询不阻塞、代码去重、缓存、重试、断网回退、经停地名称、
手动覆盖优先、已有航班重标记，以及可选的真实航班和分隔线绘制检查。

七、公开发布
自有代码采用 MIT，随包字体采用 OFL。保留 LICENSE、THIRD-PARTY-NOTICES.txt 与 licenses。
机场、集团和航司标志按第三方素材处理，其公开再分发授权仍待核实。
第三方资源的位置和已知来源见 THIRD-PARTY-NOTICES.txt。

八、法兰克福 T1 出发屏
  双击 FRA-T1.cmd，或运行 bin\FIDS-Desktop.exe --fra。也可用 F9 依次切换厦门、广州和 FRA。
  右键「屏幕布局」或按 Ctrl+1 至 Ctrl+4，选择同时显示的屏数，桌面版自动布局默认两块。
  每块屏随窗口比例自动显示 10 至 40 行。25 行时，含蓝色出发条的实体面板高宽比约为 0.92。
  航班超出同屏容量时使用左右方向键手动翻页。切页直接显示，航班更新仍使用机械翻牌。
  右键「时间窗」选择时段，桌面版用 --fra 启动时默认为 2 小时，另保留最近 15 分钟的记录。
  法兰克福当地当天首班航班出发前，先显示从首班计划时刻起的所选时段。首班时刻到达后恢复滚动时间窗。
  首班按当前机场或航站楼筛选范围确定，铁路联运班次不决定首班时刻。FRA 屏保的默认时间窗为 4 小时。
  按法兰克福当地时间显示计划及预计起飞。默认视图覆盖官网各航站楼及铁路联运。
  如需只看 T1 出发航班，使用 bin\FIDS-Desktop.exe --fra --fra-t1-only。
  鼠标悬停于航班行可查看完整目的地、经停、柜台、状态和共享号。
  数据来自 FRA 德语官网出发页使用的公开 JSON 接口。每 60 秒刷新，连续失败时逐步延长至 5 分钟。
  页脚显示最近成功抓取时刻。失败时保留最后一次成功读取的航班，并标记 STALE。
  F5 立即刷新，F11 或双击切换全屏。--fra --demo 可离线预览，F5 依次回放单格改门、重复快照、批量预计时间更新和复位。
  固定标签按实际窗口像素绘制，翻牌使用缓存字形。机械字牌优先加载 Univers LT Std 57 Condensed。
  字距和行距按实拍标定。普通字牌采用统一字高和基线，过宽字形在固定格内等高收窄。
  分钟数字约为小时字高的 61%，两者顶边对齐。
  M、W、T、V、X 在字形轮廓宽度内补偿笔画，字高较小时逐步减弱。A、G、N、S 只调整字形宽度。
  静止时每个字符是一块连续牌面。牌面高度按大写字高设定，翻动边缘只在动画中显示。
  牌面宽度按实拍比例设置。状态灯至航站楼的相邻列之间统一留一格，表头跟随各列定位。
  将本机的 UniversLTStd-Cn.otf 放入项目的 local-fonts 目录。编译时会复制到 EXE 或 SCR 同目录，
  程序启动时从该目录加载。也可通过 FIDS_FRA_UNIVERS_FONT 指定绝对路径，或使用 Windows 已安装字体。
  字体缺失或不符时页脚会提示，预览暂用 Arial。local-fonts 和默认输出目录 bin 均由 Git 忽略。
  左侧绿灯共用全局时钟，每秒切换一次。优先采用源站明确的 Attention 信号。
  否则按 ETD（缺失时按 STD）和 FraRules.cs 的 30/45/60 分钟规则计算。缺少航路资料时使用 45 分钟。
  导致提醒提前的机场名单、航程阈值和远端登机口均为暂定配置。铁路联运默认关闭提醒；
  取消或已离港会熄灯，超过 ETD 或结束登机仍可闪烁，直到状态改变或航班退出列表。
  航班号末尾有一格备用位。目的地与经停共用 20 格并用连字符相接。延误或取消时保留完整状态后缀，
  必要时缩短目的地，完整地名及经停可在悬停提示中查看。Hall 只有一格，多个大厅显示第一个。
  Counter 由两组三格数字牌和中间的固定横杠组成。铁路联运行只显示横杠。
  翻片时序和字符盘顺序可在 FraBoard.cs 中调整。
  离线验收：powershell.exe -NoProfile -Sta -ExecutionPolicy Bypass -File .\tests\run-fra-smoke.ps1
  安装目标字体后可加 -RequireUnivers 验证实际字形加载。
  官网联测：在上述命令末尾加 -Live。抓取与当前画面停稳时间写入 test-results。

  Windows 屏幕保护程序
  编译：powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -ScreenSaver
  产物：bin\FIDS.scr。右键该文件并选择安装，在 Windows 屏幕保护程序设置中指定等待时间。
  仅接通电源时运行，移除外接电源时退出。各显示器独立全屏排版，相同来源和时间窗的 FRA 画面共享航班数据。
  在 Windows 屏幕保护程序的「设置」中，按显示器标签分别选择「UI 版式」「数据源」「时间窗」「屏幕布局」。
  未配置时默认使用 FRA T1、4 小时和自动布局。已保存的旧版屏保设置会自动兼容。
  FRA 和伊丹的行数随显示比例调整，厦门样式自动选择横版或竖版。移动鼠标、点击或按键可同时退出所有屏幕。
  Windows 设置中的小预览按主屏模板显示离线样例。可运行 bin\FIDS.scr /s --demo 测试全屏样例。

  实物照片与视频参考
  2018 年列布局近照 https://commons.wikimedia.org/wiki/File:FRA_tablica_odlotow.jpg
  Fraport 机械结构图解 https://www.linkedin.com/posts/fraport-ag_the-split-flap-flight-information-boards-activity-7359215737011412994-9Vh9
  Fraport 容量与时间窗说明 https://www.linkedin.com/posts/fraport-ag_frankfurtairport-airporthistory-airport-activity-7270799205554610178-5Xek
  现场视频 https://www.youtube.com/watch?v=01SAs-HCs6s
  翻牌特写 https://www.youtube.com/watch?v=cj32w5z81Ak
