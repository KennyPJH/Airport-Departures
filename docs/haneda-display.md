# 羽田国际出发航显的实拍依据

本版复现横向登机口总表。同一机场有多种屏幕。下表按现场能看清的内容记录选型依据。

| 实拍 | 可辨认的细节 | 本版采用 |
| --- | --- | --- |
| 用户提供的 9:36 照片 | 17 班，一班一行。计划、变更、目的地、航班、航站楼、登机口、备注从左至右排列。两组航司短牌分别紧邻执飞和共享航班号。T2 蓝底、T3 青底，142 换口时变黄。 | 列宽、参考行距、色块、短牌尺寸、英中同列和双黄竖条以此照片为准。 |
| [いたのま，2023 年 2 月，T3 双层屏](https://note.com/itanoma/n/n472a5f229f8e) | 两块屏顺序续排，右下角标 1/2 和 2/2。列名与用户图相同；共享航班多时另起行。 | 复核列序、时钟、短牌和双屏续排。共享号超过一个时，每条续行可排两个共享号，整组共用行底色。 |
| [法航 AF293 乘机记录，144 号口](https://flight-report.com/fr/report/67481/air-france-293-tokyo-hnd-paris-cdg/) | 右侧总表与左侧单航班登机指南并列。绿色标题分隔线，预计时间、登机、晚点和最终通知用黄字，代码共享用白字。该总表的登机口前未显示航站楼列。 | 复核颜色、状态优先级和登机口的字母后缀。 |
| [2023 年 9 月的大厅上下双屏](https://www.supublog.com/entry/2023/09/15/100934) | 绿色飞机标、右上时钟、交错行底，英中目的地与备注并排。两块屏显示不同航班。 | 复核标题、列表和排列方向。 |
| [手塚大貴的大厅近照](https://note.com/tabi_gari/n/nfe7010c2f710) | 英中页的执飞和共享栏均有标志。值机版右侧显示柜台字母，并有醒目的 Page 页码。 | 复核航班栏与变更时刻。柜台编号属于另一种版式。 |
| [あるくる，2024 年 11 月](https://note.com/kuru1796/n/n4d5ab078e3e8) 与 [T3 大厅全景，2025 年](https://abtem.hateblo.jp/entry/Haneda_airport.T3.lounge.SkyLounge_experience) | 大厅值机总览上方另有柜台示意图，日、韩文字并列。 | 用于区分值机与登机口屏，并核对第二组显示语言。 |
| [T2 国内线实拍](https://biketourist.hatenablog.com/entry/20250602/1748795601) 与 [机场设施照片](https://tokyo-haneda.com/service/facilities/universal.html) | 国内安检口配有路线图和另一套标题；机场设施资料另示上下双屏及下方文字通知。 | 确认复现范围是国际出发总表。 |

ANA 公布 NH223 羽田至法兰克福、NH211 羽田至伦敦。JAL 的 2026 年夏航季资料将 JL029 羽田至香港列为 9:55，与用户照片一致。可以据此辨认机场和航班类别，照片上没有能唯一定位显示器的标识。[ANA 航线](https://www.ana.co.jp/en/se/plan-book/routes/international-route-information/) · [JAL 航线](https://www.jal.co.jp/jp/en/info/2026/inter/east-asia/)

## 标志与数据

版式按每块显示区域的宽度缩放，再用表头和底栏之间的高度计算可容纳的完整行数。单屏及横向、纵向双联屏均按各自的显示区域重新分页。能放进一屏的共享航班组会尽量保持在同一屏。

执飞和共享栏均使用 52 × 26 个布局单位的短牌，源图为 208 × 104 像素。图库中的各航司代码均配有羽田短标、伊丹长标、共享圆标和共享方标。沿用伊丹组合时去掉长牌两端的留白，按原比例重新放置图文。JL 保留上鹤下字，MF 用羽田官网的上鹭下字，VN 用品牌手册中的深青底纵向组合，AF 用航司官方应用的缩写与红色饰带。每行素材记录列出实际输入文件、底色和来源。[选版清单](../assets/logos/haneda-assets/sources.tsv) · [越航 VI，第 5 页](https://www.vietnamairlines.com/content/dam/legacy-site-assets/FilesDownload/AboutUs/Corporate-Identity/GSM-2017-Web1.pdf#page=5) · [厦航机场用图](https://tokyo-haneda.com/site_resource/flight/img/logo/CXA.png) · [法航官方应用](https://apps.apple.com/fr/app/id391968627)

2026 年 12 月 1 日核对羽田官网，国内线名录有 6 个代码，国际线名录有 48 个，合并去重为 52 个。另核对官网当天返回的 12 月 1 至 7 日计划，国内出港 3,535 条、国际出港 1,162 条，执飞栏和共享栏合计出现 72 个代码。两项合并去重为 77 个。名录可能保留暂停运营的品牌，计划表也会随航季调整。[国内线名录](https://tokyo-haneda.com/site_resource/flight/data/dms/company_list.json) · [国际线名录](https://tokyo-haneda.com/site_resource/flight/data/int/company_list.json) · [羽田航班查询](https://tokyo-haneda.com/flight/int_search.html)

覆盖表另列 Japan Transocean Air、J-AIR 和 AirJapan 三个集团承运人代码。ANA Wings 以 ANA 品牌执飞国内线。羽田机场的羽田至岩国 NH631 记录指定 ANA 标志。大屏按机场提供的航班号取标，机场以 JL 或 NH 发布时沿用对应品牌。A1、H1、W2 在本次班表中均出现在共享栏。覆盖表的 first 指机场返回的首个航班号，shared 指同一条记录随后列出的号码。[逐项覆盖表](../assets/logos/haneda-assets/coverage.tsv) · [羽田国内线联署说明](https://www.airdo.jp/corporate/release/2026/release-10618.html) · [ANA 对 AirJapan 航班标示的说明](https://www.ana.co.jp/en/id/guide/air-japan/)

在源码根目录运行 `python assets/logos/haneda-assets/draw_plates.py --check`，可离线核对覆盖清单、成品尺寸和重制像素。省略 `--check` 会重新生成短牌，附加 `--sheet 文件名.png` 可导出每枚标志以 52 × 26 像素显示的校样。

航班号和共享号来自羽田官网同一条记录的 airlines 列表，航站楼和登机口分别取 terminal.terminal 和 options 内的登机口字段。日、中、韩目的地名称按机场代码匹配官网城市表。羽田源缺少日文名时采用班表原名，缺少韩文名时省略韩文。切换到只提供中英文的其他数据源后，日韩页仍按时轮换，目的地优先显示该源的本地名称。例如本地名为“厦门”、英文名为“Xiamen”时，日韩页显示“厦门”。标准登机状态使用内置译文，其他备注显示该源提供的原文。T3 现场记录明确写到日语与韩语同页、英语与中文同页，两组交替显示。[拍摄者记录及视频入口](https://ys223.blogspot.com/2017/06/blog-post_16.html#:~:text=日本語と韓国語、英語と中国語)

本程序以 12 秒作为默认轮换间隔，按 E 可立即切换。现场这块屏的轮换秒数尚未核实。多个共享号同时列示。
