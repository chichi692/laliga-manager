# 五大联赛经理 · 交接状态

- 版本：**v1.1.0**（赛事顺序、跨赛事连胜连败、真实日期伤病和董事会下课流程；原生版，C# WinForms）
- 发布物：`release/FiveLeaguesManager.exe`（单文件约 1.3 MB）
- 分享/下载页：https://github.com/chichi692/laliga-manager/releases/latest
- 仓库：https://github.com/chichi692/laliga-manager
- 发布页：https://github.com/chichi692/laliga-manager/releases/tag/v1.1.0
- 发布说明：[docs/releases/v1.1.0.md](docs/releases/v1.1.0.md)
- 源码：`native/`
- 自测：`--selftest`，64 张截图，RESULT=OK
- 存档版本：`SaveGame.Version = 5`（旧档会自动迁移；伤病日期、跨赛事战绩和解雇字段向后兼容）
- 诊断：`--calendar` `--balance` `--decisions` `--goals` `--relations` `--life`

> 版本号说明：1.0.0 是首个公开发布版本，1.1.0 是当前公开版本；本文件下方的 2.x 编号是 1.0.0 发布前的内部开发构建号，保留用于审计追踪。

## v1.1.0 变更摘要

- 联赛、国内杯赛和欧冠按日期统一排序；主页、比赛中心、杯赛/欧冠页面和快速模拟都先进行最早一场，三项赛事全部结束才进入赛季总结
- 连胜连败改为跨赛事统计（杯赛、欧冠计入）；新增四/五/六连胜、四/五/六连败和持续连败事件
- 联赛 8 轮后，球队深陷降级区且明显低于赛季目标时，球迷围堵大巴并把下一场联赛延期到赛季末（与三连败共用每季一次额度）
- 伤病改为真实日期恢复；伤愈复出后的体能封顶 90/86/82/78（缺阵 7/14/21/28 天）
- 董事会信心降到 20 或以下立即解雇；新增下课界面，只能寻找新工作或退出，读档保留已解雇状态
- 自测新增跨赛事排序、徽章/按钮守卫、球迷危机、连胜连败与下课、缺阵日期与复出体能等回归项

## 构建

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File native\build.ps1
```

脚本会编译、嵌入 `world.json`、运行 `--selftest` 并把产物复制到 `release/`。
若 `FiveLeaguesManager.exe` 正在运行无法覆盖，构建产物会留在 `native\build\FiveLeaguesManager-HHmmss.exe`，
关掉游戏后复制/改名即可。`build.ps1` 含中文，必须保存为 UTF-8 BOM。

单独验证（参数后跟输出文件）：

```powershell
release\FiveLeaguesManager.exe --selftest native\build\verify
release\FiveLeaguesManager.exe --calendar native\build\calendar.txt
release\FiveLeaguesManager.exe --balance native\build\balance.csv
release\FiveLeaguesManager.exe --decisions native\build\decisions.csv
release\FiveLeaguesManager.exe --goals native\build\goals.csv
release\FiveLeaguesManager.exe --relations native\build\relations.csv
release\FiveLeaguesManager.exe --life native\build\life.txt
```

## 当前状态（最近几个版本）

- **发布前审计修复（内部 v2.13，已并入 1.0.0）**：
  1. 18 队杯赛动态轮空、欧冠只取顶级联赛、34 轮联赛淘汰赛日期正确外推
  2. 杯赛/欧冠未结束不能开新赛季；跨赛事休息至少 3 天
  3. 伤停赛前快照/赛后扣减；出场与体能统计包含替补、被换下和罚下球员；5 换人后的伤病面板可关闭
  4. 租入球员禁止出售/续约；AI 转会重放校验原卖方；还价、失效报价、续约合同与重复操作修复
  5. 存档/槽位/账号原子写入并备份，损坏回退；数据目录回退持久化；收件箱/榜单裁切与点击区域修复
  6. AI 新闻修正平局统计、平局评论员句式、杯赛/欧冠词汇和点球晋级新闻顺序
  7. 新增 18/20 队杯赛、欧冠资格、34 轮日期、伤停、出场、租借、读档转会、存档/账号备份、新闻语义等回归项
  8. 实施报告：[docs/audits/2026-12-17-v2.13-fix-report.md](docs/audits/2026-12-17-v2.13-fix-report.md)
- **AI 新闻室（v2.12）**：
  1. `native/Newsroom.cs` 在每场联赛（含 AI 对 AI）、杯赛和欧冠玩家比赛后生成战报、球迷看台、评论员专栏和赛后发布会；每轮结束追加「本轮综述」
  2. `native/data/news_corpus.json`（`tools/build-news-corpus.py` 生成）：5 大联赛 30 家媒体、20 位虚构评论员、96 家俱乐部档案、37 组死敌关系、122 组句式库 / 589 条原创句式；不抓取受版权保护的新闻正文
  3. 稿件读取比分、进球时间、红牌、控球、射门、射正、xG、天气、积分榜、球队强度和德比关系；胜利/惨败/绝杀/逆转/红牌/德比/冷门/闷平/保级背景有独立标题和叙事分支
  4. 评测同一场比赛用固定种子，生成结果确定性可复现；每篇战报带主帅、对手主帅和评论员引语 + 热门球迷评论；玩家比赛另有四问四答发布会
  5. 新闻中心重做：全部/我的球队/战报/球迷/评论/发布会/综述/动态八个筛选、未读标记、一键已读、全文分段、赛后声音、球迷评论（昵称/账号/球队/点赞）和加载更多；存档最多保留 600 篇
  6. 自测覆盖语料完整性、占位符替换、全联赛 10 场报道、评论字段、引语、未读与详情截图；旧存档缺字段会被补全
  7. 二级联赛沿用所属国家媒体与评论员画像
- **赛事结构（v2.3）**：真实赛历、杯赛/欧战周联赛改期、四个国际比赛日窗口、国内杯赛重赛、密集赛程
- **训练（v2.4）**：体能 + 比赛状态双维；放假/恢复/平衡/高强度四计划；训练与疲劳伤病
- **比赛（v2.5–2.6）**：一场只暂停 1–2 次，四类剧本轮换；进球后 4 分钟机会率减半；可连续多人换人、批量调整首发
- **合同（v2.7）**：11 名可核验球员的真实合同 + 其余按年龄/地位估算；旧存档迁移
- **关系（v2.8–2.9）**：全联赛 196 队压力/行动阶梯（1 私下表达 … 6 罢训，4–6 级极低概率）/记忆；
  经纪人、媒体、其他俱乐部、球迷、教练组、派系、董事会承诺；每日动态（一两天一条，每段赛程有一天 2–5 条）
- **便携存档与数据位置（v2.11）**：
  1. 账号和存档可选用户目录（`%LOCALAPPDATA%\FiveLeaguesManager`）、程序目录（`exe\saves`）或自定义目录
  2. exe 同目录存在 `saves` 文件夹或 `portable.flag` 时自动启用便携模式；首次启用目标为空则自动复制旧账号和存档
  3. 设置页「迁移到此位置」会先备份目标已有数据再复制，并立即切换当前会话的数据根目录和账号目录
  4. 目标不可写自动回退用户目录并在设置页提示；`settings.json` 固定留在用户目录
  5. 自测新增数据位置解析、复制、备份、首次便携自动迁移、ApplyMode 切换集成用例
- **设置与界面缩放（v2.10）**：
  1. 左侧导航新增「设置」页：90% / 100% / 110% / 120% 四档缩放，字号、间距、按钮和面板一起缩放并立即生效
  2. 缩放时普通窗口按比例调整、限制在当前屏幕内；最大化窗口保持全屏；`Ctrl +` / `Ctrl -` / `Ctrl 0`
  3. 缩放档位持久化到 `%LOCALAPPDATA%\FiveLeaguesManager\settings.json`，损坏/缺失自动回退标准
  4. 设置页显示版本号（取自 AssemblyInfo）和最近 5 个版本的更新说明，可一键打开数据目录、打开帮助
  5. 侧边栏 Logo 字号收紧，修复「FIVE LEAGUES」被侧栏裁切
- **上一轮修复（v2.9.1，自测抓出）**：
  1. 调整首发「撤销全部」没有恢复替补 → 同一球员同时出现在首发和替补
  2. 伤停/低体能补位按整体能力选人 → 可能补出第二个门将（现按位置适配补位）
  3. 替补/换人面板显示的是按体能状态打折后的综合能力（现显示真实综合）
  4. 赛前调整首发只能看到 11 个替补（现最多 13 个）
  5. 三连败球迷延期会让原轮次其余比赛永远不踢、赛季卡死（现模拟当前轮时补完更早未赛轮次）
  6. 国际比赛日窗口被延期跳过时国脚不归队（现下一场开始前一定结算）
  7. 媒体标题「巴萨 的」多余空格

## 自测关键输出（v1.0.0）

```
version=1.0.0
corpus=outlets:30/pundits:20/clubs:96/rivalries:37/fan:60/banks:122/templates:589
account=测试主帅 backupFallback=ok invalidSalt=ok corrupt=protected
storage=saveFallback/backupProtect/slotFallback/deleteOk
newsroomR1=reports:10 fans:10 press:1 sampleComments:5 quotes:3 headline=...
newsDetail=2026|西甲|1|real-madrid|barcelona|2026-08-15:比赛 total=65
screens=63  RESULT=OK
cupFormat bundesliga n=18 prelim=2 byes=14 champion=leipzig
europeQual laliga teams=36 allTier1=true
calendar34 bundesliga cupFinal=2027-05-08 europeFinal=2027-05-22
competitionRest bundesliga tightest=3
suspensionAfterRound=可用  injuryAfterRound=可用
appearances out=0->1 in=0->1 appeared=12 started=11
newsSemantics leagueDraw=ok cupReplay=ok penaltyWinner=皇马 pk=4-3 uclPk=5-4
rebuildFitness=55
injuredWithFiveSubs=opened=True canClose=True closed=True forced=False
modalPause=paused=True stopped=True resumed=True
seasonGate cupFinished=False europeFinished=True
seasonWrap cupFinished=True europeFinished=True
```

## 尚未完成

### P1
- 完整定位球战术（目前前点/后点/短传三档）
- VAR 完整判罚流程（目前仅点球判定和进球取消随机事件）
- 更完整的球员/球队数据（二级联赛为合成）
- FFP、合同奖金条款、经纪人谈判
- 媒体/经纪人独立信任与长期记忆；派系进入比赛表现

### P2
- 窗口位置/大小单独记忆；设置页增加更多选项（比赛速度、声音等）
- 拆分 `ClubEngine`
- 单元测试（目前只有整季自测）
- 数据编辑器/模组；更完整的存档版本迁移

## 已知限制

- 二级联赛是合成俱乐部；顶级联赛时 AI 升降级主要按强度
- 杯赛后几轮对阵要等前一轮打完，日期按锚点固定；改期只调比赛日不改轮次顺序
- 训练只有整体计划，没有按位置分组训练和季前训练营
- 国际比赛日只有征召和战报，没有国家队赛事体系
- 赛季收官偏早（英超 4 月下旬、西甲 5 月上旬）
- 每日动态每赛季最多存 300 条；AI 只持久化“有情绪”的球员
- 进球缓冲只作用于进球后 4 分钟，仍可能短时间连进（直播样本 5 分钟内≥2 球约 6%）
- 平衡/行为报告是固定种子下的单样本，改数值后要重跑 `--balance`/`--life`
- 界面缩放只作用于主窗口（侧边栏、顶栏、自绘页面）；登录/存档槽/帮助窗口沿用系统字号
- 界面缩放会记住，窗口位置和大小不单独记忆：启动时按默认 1420×920 × 缩放档位换算，并限制在当前屏幕工作区内
- `settings.json`（界面缩放/数据位置偏好）固定在用户目录，不随数据目录迁移；换机器使用自定义目录时需手动带上或重新选择
- 自动便携迁移只在目标为空时触发，已有数据的目录不会被自动覆盖，需在设置页手动迁移并接受目标备份
- 首次便携/自定义启用只复制不删除旧目录；旧目录会保留一份历史数据
- AI 新闻是本地语料生成，不是联网大模型；评论员为虚构人物，所有发言和球迷账号均为游戏内虚构；只有玩家所在联赛的赛程会被模拟并产生赛后报道，其他联赛不会凭空生成结果；存档最多保留 600 篇新闻
- 新闻中心目前没有“按日期/球队搜索”和“收藏”，筛选项为「全部 / 我的球队 / 战报 / 球迷 / 评论 / 发布会 / 综述 / 动态」；评论不支持点赞交互，点赞数由生成器给出

## 审计结果（2026-12-17）

- 完整报告：[docs/audits/2026-12-17-game-audit.md](docs/audits/2026-12-17-game-audit.md)
- 修复顺序：[docs/audits/2026-12-17-fix-plan.md](docs/audits/2026-12-17-fix-plan.md)
- 审计发现的问题已在 1.0.0（发布前内部构建 v2.13.0.0）修复：18 队联赛杯赛会丢队、欧冠资格混入二级联赛、34 轮联赛杯赛/欧冠日期退化、红牌停赛少扣一轮、租入球员可出售、5 换人后受伤弹层卡死、读档补发青训等
- 修复实施报告：[docs/audits/2026-12-17-v2.13-fix-report.md](docs/audits/2026-12-17-v2.13-fix-report.md)；原始审计报告保留为触发条件和定位记录

## 工作区整理（2026-12-17）

- `docs/` 分为 `native/`（原生版 51 张）、`web/`（浏览器版 27 张）、`reports/`（最新自测报告 `selftest-v1.0.0.txt`）、`releases/`（发布说明）；README 图片链接已同步
- 删除 `native/build/` 下的临时 verify 目录、旧 exe、测试报告和 `*_test` 产物，约释放 450 MB；`build.ps1` 会重新生成
- 删除空目录 `.tmp`；保留 `release/FiveLeaguesManager.exe`、`release/saves` 用户存档以及全部源码/文档
- 当前工作区约 14.6 MB；图片链接已做断链检查

## 关键文件

- `native/Engine.cs`：赛程、比赛状态机、生涯推进、升降级、比赛内暂停指挥
- `native/ClubEngine.cs`：转会、合同、财政、训练/体能/状态、青训、球探、更衣室
- `native/Relations.cs`：全联赛压力、行动阶梯、记忆、谈话、队长、承诺
- `native/LeagueLife.cs`：董事会承诺、派系、教练组信任、分析准确率
- `native/DailyEvents.cs`：每日动态生成、可处理事件、事件解析
- `native/Newsroom.cs`：本地 AI 新闻室、事实提取、语料检索、战报/看台/专栏/发布会/综述生成
- `native/data/news_corpus.json` / `tools/build-news-corpus.py`：五大联赛新闻语料及生成脚本
- `native/ui/NewsView.cs`：新闻中心筛选、全文阅读、赛后声音与球迷评论
- `native/SeasonCalendar.cs`：赛历、改期、休息天数
- `native/InternationalEngine.cs`：国际比赛日窗口与国脚归队
- `native/EuropeEngine.cs` / `native/CupEngine.cs`：欧冠、国内杯赛（含重赛）
- `native/ui/MatchView.cs`：比赛界面、换人/首发调整、暂停指挥、赛后
- `native/ui/OfficeView.cs`：董事会承诺、球员对话、球迷、财政、媒体、消息、每日动态
- `native/ui/SettingsView.cs`：界面缩放、数据位置/迁移、版本更新
- `native/AppSettings.cs`：本机界面设置（缩放/数据位置偏好）的读写与损坏回退；`native/AppInfo.cs`：版本号与更新说明
- `native/DataLocation.cs`：用户/程序/自定义目录解析、便携自动检测、自动复制、手动迁移与备份
- `native/Data.cs`：`Storage.BootRoot` 固定用户目录，`BaseRoot` 为可切换数据根目录；`Storage.RefreshRootForCurrentUser`
- `native/ui/SquadView.cs`：阵容、首发编辑、战术、训练
- `native/ui/FixturesView.cs`：赛程与改期备注
- `native/SelfTest.cs`：整季/UI 自测与报告工具
- `native/DESIGN-relationships.md`：人际关系系统设计提案

## 建议下一步

1. AI 新闻室：把同一套 `MatchFacts` 上下文接到可选的外部 LLM（默认仍离线）；增加按日期/球队搜索、收藏和“赛后回应”选项
2. P2 工程：拆分 `ClubEngine` → 单元测试；先把自测里发现的边界情况转成更细的回归项
3. P1 比赛叙事：定位球战术板 + VAR 流程
4. 训练深化：按位置分组训练 + 季前训练营
5. 外部关系：媒体/经纪人长期记忆、派系进入比赛表现
