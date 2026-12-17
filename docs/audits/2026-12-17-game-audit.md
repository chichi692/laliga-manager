# 五大联赛经理 v2.12.0.0 游戏审计

> 修复状态（2026-12-17）：本报告发现的问题已在内部构建 **v2.13.0.0** 修复，并已并入对外版本 **v1.0.0**，实施结果见 [2026-12-17-v2.13-fix-report.md](2026-12-17-v2.13-fix-report.md)。本文保留为问题定位和历史记录。

- 日期：2026-12-17
- 范围：`native/` 原生版（引擎、赛程、杯赛、欧冠、转会、合同、UI、AI 新闻与存档）
- 方式：静态代码审阅 + 自带 `--selftest` + 独立整季/多赛季模拟 + 针对关键路径的反射探针
- 本报告只记录问题，**尚未改动游戏源码**

## 验证结果

自带自测通过：

```text
teams=196 players=4346
corpus=outlets:30/pundits:20/clubs:96/rivalries:37/fan:60/banks:115/templates:566
newsroomR1=reports:10 fans:10 press:1 sampleComments:5 quotes:3
screens=63
RESULT=OK
```

额外验证：

- 连续 10 个赛季的联赛模拟：完成，无崩溃；存档预算、阵容与新闻上限没有异常。
- 强制降级后完整西乙赛季：完成，西乙新闻综述正常生成。
- 反射检查确认了下面的「已验证」问题：18 队杯赛晋级数、欧冠 36 队组成、34 轮赛季杯赛日期、红牌停赛扣减时机。
- 现有自测只覆盖西甲（20 队，38 轮），因此没有覆盖 18 队联赛、欧冠资格、停赛结算等关键路径。

---

## P0：会导致赛事无法正常完成或结果明显错误

### P0-1 德甲/法甲（18 队）杯赛会丢队，杯赛永远无法结束

- 位置：[CupEngine.cs](../../native/CupEngine.cs#L18-L40)、[CupEngine.cs](../../native/CupEngine.cs#L227-L246)
- 现状：杯赛写死「12 队轮空 + 其余球队打预选轮」。18 队联赛预选轮只有 6 队、3 场，产生 3 个胜者，加 12 个轮空队共 **15 队**。`Advance` 按两个一组配对，会静默丢掉一队。
- 已验证：`Career.NewCareer(world, "bundesliga", "bayern")` 中 `Cup.TeamIds=18`、`ByeIds=12`、预选轮 `3` 场，理论晋级数只有 `12+3=15`，不是 16。
- 后果：后续 15→7→3→1，决赛不会生成，`Cup.Finished` 永远为 false；被丢掉的那队也没有比赛可踢。
- 建议：按参赛队数动态计算轮空数（18 队应让 4 队打 2 场预选，14 队轮空，凑成 16 强），并在 `Advance` 对晋级数不是 16 的情况做显式断言。

### P0-2 欧冠 36 队资格混入二级联赛球队

- 位置：[EuropeEngine.cs](../../native/EuropeEngine.cs#L15-L30)、[SecondDivisions.cs](../../native/SecondDivisions.cs#L25-L60)
- 现状：`EuropeEngine.Build` 遍历 `world.Leagues` 的所有联赛各取前 6，二级联赛也在其中。`Data.LoadWorld` 会追加 5 个二级联赛，所以正好前 5 个顶级联赛取满 30 队，再由 `laliga2` 的前 6 名凑满 36 队，补足循环直接跳过。
- 已验证：新赛季欧冠 36 队中有 **6 支 `Tier != 1` 的球队**，五大联赛中实力第 7 名之后无法入选。
- 后果：欧冠参赛队与真实的联赛层级不符，中游联赛球队可能永远拿不到资格。
- 建议：资格选出起点只遍历 `league.Tier == 1` 的联赛；剩余名额只从顶级联赛球队按实力/上赛季排名补足。

### P0-3 34 轮联赛的杯赛和欧冠淘汰赛日期会退化成“今天”

- 位置：[SeasonCalendar.cs](../../native/SeasonCalendar.cs#L18-L56)、[Engine.cs](../../native/Engine.cs#L649-L655)
- 现状：杯赛锚点最高到第 36 轮，欧冠淘汰赛锚点为 33/35/36/37/38；德甲、法甲只有 34 轮。`Career.RoundDate` 遇到超出 `RoundDates.Count` 的轮次直接返回 `DateTime.Today`。
- 已验证：拜仁开档后国王杯/德国杯决赛日期返回 **2026-12-20**（当前日期附近），而正常西甲同阶段是 **2027-04-27**。
- 后果：欧战 1/8 决赛之后的日期会变成当天，导致休息天数、体能恢复、界面显示和赛程顺序全部异常。
- 建议：`RoundDate` 对越界轮次按最后一轮日期向后推算，或按 `Career.TotalRounds` 动态缩放锚点；不要把越界日期映射为“今天”。

---

## P1：高影响玩法/数据问题

### P1-1 红牌和比赛伤病会少停一轮，红牌实际停赛 0 场

- 位置：[ClubEngine.cs](../../native/ClubEngine.cs#L346-L359)、[ClubEngine.cs](../../native/ClubEngine.cs#L407-L425)、[Engine.cs](../../native/Engine.cs#L679-L684)
- 现状：每轮开始时 `StartRound` 先把所有伤停数减 1；而红牌在比赛结算时才写入 `Suspensions=1`，下一轮开始立即被减成 0。比赛伤病和国际比赛日伤病同样少 1 轮，训练伤病不受影响。
- 已验证：给球员写入 `Suspensions=1` 后调用一次 `StartRound`，该记录直接消失，球员恢复可用。
- 后果：红牌不减员，1 周伤病等于 0 场，伤病/停赛模型整体偏松。
- 建议：比赛结束后写入的停赛/伤病按“下轮开始才扣减”的语义处理，例如写入 `weeks+1`；或把扣减移到每场比赛结算之后，并区分“本轮新产生”的记录。

### P1-2 读档重放 AI 转会时会把球员搬回旧东家

- 位置：[ClubEngine.cs](../../native/ClubEngine.cs#L720-L730)、[ClubEngine.cs](../../native/ClubEngine.cs#L2065-L2069)
- 现状：`ApplyWorld` 重放 `AiTransfers` 时，条件只看当前球队里有没有这个球员，不使用记录里的 `FromId`。如果玩家后来买下该球员并再次出售，读档时旧 AI 转会记录会再次触发，把球员从新东家搬回当时的买方。
- 后果：存档读入后阵容、转会账目、合同和工资不一致。
- 建议：仅当 `player.TeamId == transfer.FromId` 时才重放这条 AI 转会，并在重放后检查目标队内是否存在同一 ID。

### P1-3 租入球员可以出售或续约，季末所有权会重复

- 位置：[ClubEngine.cs](../../native/ClubEngine.cs#L1232-L1286)、[ClubEngine.cs](../../native/ClubEngine.cs#L1185-L1229)、[TransferView.cs](../../native/ui/TransferView.cs#L812-L838)
- 现状：租入球员进入阵容后，合同页仍然显示“出售”和“续约”；`AcceptSale`、`RenewContract` 也不检查租借记录。玩家可以把不属于自己的球员卖掉，季末 `ProcessLoans` 又把他送回母队，买方和母队可能同时持有同一 ID。
- 建议：在 UI 隐藏租入球员的出售/续约按钮；引擎的 `CreateSaleOffer`、`AcceptSale`、`RenewContract` 统一拒绝当前在租入状态（`LoanTeamId == save.TeamId`）的球员。

### P1-4 五个换人名额用完后受伤，比赛弹层会卡死

- 位置：[MatchView.cs](../../native/ui/MatchView.cs#L825-L840)、[MatchView.cs](../../native/ui/MatchView.cs#L922-L937)、[MatchView.cs](../../native/ui/MatchView.cs#L940-L964)
- 现状：受伤会强制打开换人面板。若已经用满 5 个名额，确认按钮因为 `SubsUsed < 5` 不可用，而“完成/关闭”按钮只在 `!forcedSub || bench.Count == 0` 时出现。此时 `forcedSub=true` 且替补席非空，既无法确认也无法关闭。
- 后果：比赛停住，玩家只能通过离开页面或快捷键绕过。
- 建议：名额用尽时允许关闭并让球队少打一人继续；受伤换人失败不应把玩家困在覆盖层里。

### P1-5 联赛结束后可以立刻开新赛季，未完成的杯赛/欧冠会被静默丢弃

- 位置：[Engine.cs](../../native/Engine.cs#L644-L647)、[Engine.cs](../../native/Engine.cs#L882-L900)、[MainForm.cs](../../native/ui/MainForm.cs#L502-L521)、[HomeView.cs](../../native/ui/HomeView.cs#L289-L295)
- 现状：`SeasonComplete` 只看联赛赛程，`Phase` 也在联赛结束时置为 `finished`；“开启新赛季”不检查 `Cup.Finished` 或 `Europe.Finished`，直接重建两项赛事。
- 后果：玩家可能错过杯赛/欧冠决赛或半决赛，赛事历史与冠军被清空。
- 建议：在允许进入新赛季前自动结算剩余杯赛/欧冠，或明确拦截并提示玩家先完成；不要静默重建。

### P1-6 直播比赛可以中途离开重踢，模态弹窗时计时器仍在跑

- 位置：[MainForm.cs](../../native/ui/MainForm.cs#L210-L229)、[MainForm.cs](../../native/ui/MainForm.cs#L384-L400)、[MainForm.cs](../../native/ui/MainForm.cs#L447-L462)、[MatchView.cs](../../native/ui/MatchView.cs#L107-L111)
- 现状：导航到其他页面会销毁 `MatchView` 并停止计时器，但赛程仍 `Played=false`，没有结算或记录；玩家可以借此重踢已落后的比赛。顶栏“存档”“帮助”打开的是模态 WinForms 对话框，底层比赛计时器在模态消息循环里继续推进。
- 建议：比赛直播期间拦截导航/关闭并确认放弃；打开模态窗口前暂停计时器、关闭后恢复。

### P1-7 杯赛与欧冠、欧冠附加赛和联赛之间会出现连续两天比赛

- 位置：[SeasonCalendar.cs](../../native/SeasonCalendar.cs#L18-L28)、[SeasonCalendar.cs](../../native/SeasonCalendar.cs#L104-L146)、[CupEngine.cs](../../native/CupEngine.cs#L52-L68)
- 现状：杯赛遇到同日欧冠只 `AddDays(1)`，从周二顺延到周三，但欧冠仍在周二；国际比赛窗口/周中轮次也只避免同一天，不保证间隔。欧冠附加赛锚点 33 与第 34 轮（周中轮）只差 1 天，而且 `midweekRound` 分支直接跳过改期。
- 后果：休息天数按 1 天计算，体能恢复降到很低，和“避免三天两赛”的设计目标冲突。
- 建议：改期应寻找与欧冠/杯赛至少间隔 2 天且不与联赛冲突的日期；周中轮也应参与冲突检查。

### P1-8 直播比赛换人/红牌后的出场和体能统计错误

- 位置：[Engine.cs](../../native/Engine.cs#L1908-L1913)、[ClubEngine.cs](../../native/ClubEngine.cs#L361-L425)
- 现状：`FinishMatch` 只把比赛结束时的最终 XI 写入 `result.HomeLineup/AwayLineup`。`ApplyMatchLoad` 又用这个名单判断“首发”，于是被换下的首发不计出场、不扣体能，替补登场者反而按首发处理。
- 后果：出场数、U23 承诺进度、体能消耗和年轻球员成长都会算错。
- 建议：单独维护本场实际出场球员集合（初始首发 + 替补登场 + 被换下/红牌离场），赛后统计用它，最终 XI 只用于界面。

### P1-9 读档会在青训营为空时重新补发 3 名青训

- 位置：[ClubEngine.cs](../../native/ClubEngine.cs#L614-L660)、[ClubEngine.cs](../../native/ClubEngine.cs#L1651-L1673)、[MainForm.cs](../../native/ui/MainForm.cs#L38)
- 现状：`InitializeCareer` 每次加载存档都会执行；只要 `save.Youth.Count == 0` 就调用 `GenerateYouth(..., 3)`。把 3 名初始青训全部提拔后读档，会重新得到 3 名同种子、同 ID 的青训球员。
- 后果：玩家可以无限免费获得青训；同一 ID 可能同时出现在一线队和青训营。
- 建议：初始青训只在新建生涯时生成，读档时不要补；赛季新青训由 `OnNewSeason` 负责。

### P1-10 还价流程存在多处可绕过校验

- 位置：[ClubEngine.cs](../../native/ClubEngine.cs#L1398-L1430)、[ClubEngine.cs](../../native/ClubEngine.cs#L2418-L2445)、[TransferView.cs](../../native/ui/TransferView.cs#L314-L316)
- 现状：`AcceptCounter` 不检查谈判是否已 `Dead`，不检查阵容是否仍少于 26 人，也按 `DemandedWage` 而不是最终传入的工资检查预算。球员被拒绝后 `EvaluateOffer` 仍保留旧 `Counter`，UI 也会继续显示“接受对方还价”。
- 建议：把窗口/阵容/预算/`Dead` 检查抽成公共校验，`MakeOffer` 与 `AcceptCounter` 共用。

### P1-11 出售报价被拒绝后，灰掉的“接受报价”仍可点击

- 位置：[TransferView.cs](../../native/ui/TransferView.cs#L711-L735)、[ClubEngine.cs](../../native/ClubEngine.cs#L1288-L1298)
- 现状：`CounterSale` 在要价过高时把 `offer.Dead=true` 并提示对方撤回，但 UI 仍无条件注册 `sale-accept`；`AcceptSale` 不检查 `Dead`。
- 后果：界面显示对方撤回报价，点击仍会按原价成交。
- 建议：按钮禁用时不要注册命中；`AcceptSale` 入口拒绝 `Dead` 报价。

### P1-12 办公室按钮可以无限刷信任、信心和教练组信任

- 位置：[ClubEngine.cs](../../native/ClubEngine.cs#L2322-L2384)、[Relations.cs](../../native/Relations.cs#L494-L539)、[OfficeView.cs](../../native/ui/OfficeView.cs#L529-L570)、[MatchView.cs](../../native/ui/MatchView.cs#L1206-L1214)
- 现状：董事会“讨论赛季目标”每点一次 +1 信心；球员表扬/承诺每次 +信任、+士气；“安抚”没有读取 `LastTalkRound`；赛后分析选项可反复“重新采纳”并每次 +3 教练组信任。
- 后果：经营系统的信任与信心可以无成本点满。
- 建议：这些正向操作增加每轮/每赛季一次或冷却；分析采纳完成后禁用重复采纳。

---

## P2：中低优先级问题

- **续约会把合同改短**：`RenewContract` 直接用 `save.Season + years` 覆盖旧到期年，[ClubEngine.cs](../../native/ClubEngine.cs#L1616-L1645)。合同还有 6 年的球员点“续约 2 年”会被改短。
- **“下一轮必胜”重复承诺**：每日动态的 `commit` 直接调用 `AddNextWinPromise`，不检查已有 open 承诺，[DailyEvents.cs](../../native/DailyEvents.cs#L400-L407)；`LeagueLife.Weekly` 还会按同一 `DueRound` 逐条结算，[LeagueLife.cs](../../native/LeagueLife.cs#L129-L172)。
- **欧冠联赛阶段消息使用淘汰赛阶段名**：`ApplyUserResult` 对联赛阶段轮次 1–8 也调用 `StageLabel`，会显示“欧冠决赛战罢”，[EuropeEngine.cs](../../native/EuropeEngine.cs#L87-L95)、[EuropeEngine.cs](../../native/EuropeEngine.cs#L157-L158)。
- **赛前确认首发会丢掉体能表**：`RebuildMatch` 没有重新填充 `match.Fitness`，之后的“体能告急”指挥不会触发，[MatchView.cs](../../native/ui/MatchView.cs#L86-L87)、[MatchView.cs](../../native/ui/MatchView.cs#L1150-L1176)。
- **45 分钟批次内伤病会吞掉中场**：`ScanForInjury` 返回后直接进入下半场，`halftimeShown` 仍为 false，[MatchView.cs](../../native/ui/MatchView.cs#L166-L201)。
- **ESC 会在换人/战术弹层打开时恢复计时**：`TogglePause` 不检查覆盖层，[MatchView.cs](../../native/ui/MatchView.cs#L140-L146)。
- **收件箱/榜单底部可能不可达**：`OfficeView` 固定行数和 `TableView` 固定 620 高的数据卡，长列表会被裁切，[OfficeView.cs](../../native/ui/OfficeView.cs#L414-L458)、[TableView.cs](../../native/ui/TableView.cs#L55-L61)。
- **SquadView 命中区不跟随缩放/滚动**：自定义 `OnMouseDown` 直接使用物理坐标，训练卡片又使用了固定命中，[SquadView.cs](../../native/ui/SquadView.cs#L496)、[SquadView.cs](../../native/ui/SquadView.cs#L734-L750)。
- **数据位置回退可能造成进度分叉**：自定义目录不可写时回退用户目录，恢复后原目录已有旧存档会优先使用，[DataLocation.cs](../../native/DataLocation.cs#L95-L123)、[DataLocation.cs](../../native/DataLocation.cs#L258-L301)。
- **账号保存非原子**：`SaveAll` 先删后改名，解析异常返回空账号表，[Accounts.cs](../../native/Accounts.cs#L29-L42)、[Accounts.cs](../../native/Accounts.cs#L119-L127)。
- **备份链**：主档回退后，下一次保存会把损坏主档复制覆盖唯一备份；槽位的 `.backup` 不会被 `LoadSlot` 读取，[Data.cs](../../native/Data.cs#L120-L173)。
- **低实力玩家不会被国家队征召**：`BeginWindow` 在判断“是否玩家队”之前就先过滤 `Strength < 68`，[InternationalEngine.cs](../../native/InternationalEngine.cs#L71-L75)。
- **杯赛重赛完成后原始对阵仍显示“待重赛”**：[CupEngine.cs](../../native/CupEngine.cs#L151-L162)、[CupView.cs](../../native/ui/CupView.cs#L85-L94)。

---

## AI 新闻专题

### N-1 杯赛/欧冠战报沿用联赛语境

- 位置：[Newsroom.cs](../../native/Newsroom.cs#L1260-L1272)
- 已验证：手动构造一场“国内杯赛”比赛后，生成的战报标题含“三分和面子都拿走”，正文含“放到整个第 2 轮来看，这场比赛改变了积分榜上不止一个位置”。
- 原因：非联赛比赛直接套用了 `context_round`，而标题、导语和球迷文案大量复用“三分、积分榜、本轮”等联赛词。
- 建议：为杯赛/欧冠提供独立的标题、导语和背景句式，或做比赛类型感知的词句替换。

### N-2 平局评论员文章仍使用“胜利/输球”视角

- 位置：[Newsroom.cs](../../native/Newsroom.cs#L1052-L1091)
- 现状：`BuildPunditArticle` 对平局也取 `pundit_body` 和 `pundit_close`，这两组句式包含 `{winner}`/`{loser}` 与“这是一场好的胜利”等。
- 已验证：多篇平局评论出现“对马竞来说，这是一场好的胜利”；平局时 `Winner`/`Loser` 实际被填成了主/客队。
- 建议：增加 `pundit_body_draw` / `pundit_close_draw`，平局时走专门分支。

### N-3 平局数据段落会与场面明显矛盾

- 位置：[Newsroom.cs](../../native/Newsroom.cs#L1245-L1258)
- 现状：所有平局固定使用 `stats_balanced_draw`。
- 已验证：出现“射门 25-4、xG 3.71-0.41”却配文“数据几乎打成平手”“平局是最不意外的结果”。
- 建议：平局也按 xG/射门差判断，增加“主队压制但没赢”“客队机会更好”的段落。

### N-4 同一篇平局战报可能出现两位主帅完全相同的引语

- 位置：[Newsroom.cs](../../native/Newsroom.cs#L988-L996)
- 已验证：扫描当前存档发现 6 篇平局战报两位主帅引语逐字相同。
- 建议：抽取第二位主帅引语时排除已使用文本。

### N-5 杯赛/欧冠淘汰赛新闻在加时/点球结算前生成

- 位置：[CupEngine.cs](../../native/CupEngine.cs#L116)、[CupEngine.cs](../../native/CupEngine.cs#L118-L147)、[EuropeEngine.cs](../../native/EuropeEngine.cs#L130)、[EuropeEngine.cs](../../native/EuropeEngine.cs#L143-L155)
- 现状：`BuildMatchFeed` 在 `WinnerId`/`Advance` 之前调用。如果 90 分钟打平后通过加时或点球晋级，新闻已经按平局生成；标题、语气和发布会都是平局。
- 同时，玩家踢的杯赛/欧冠淘汰赛并不会真的进入加时/点球界面，而是 90 分钟后随机补出加时或点球结果。
- 建议：先结算加时/点球，再生成新闻，并让新闻模型识别加时/点球结果。

### N-6 AI 新闻测试盲区

- 自测只检查标题/正文占位符、样本评论数和固定文章字段，没有覆盖：
  - 平局评论员的语义；
  - 平局统计的一致性；
  - 杯赛/欧冠用词；
  - 加时/点球后的新闻；
  - 同一场比赛两位主帅引语重复；
  - 非联赛比赛的“我的球队”和“`Competition`”筛选。
- 位置：[SelfTest.cs](../../native/SelfTest.cs#L92-L130)。

---

## UI 与测试的补充问题

- **比赛弹层命中/关闭路径**：`sub-confirm` 即使不可用也注册了命中，[MatchView.cs](../../native/ui/MatchView.cs#L922-L925)；伤病+名额已满时没有关闭按钮。
- **比赛计时器不暂停**：顶栏“存档/帮助”模态窗口打开期间，MatchView 的 WinForms Timer 会继续运行，[MainForm.cs](../../native/ui/MainForm.cs#L447-L462)、[MainForm.cs](../../native/ui/MainForm.cs#L685-L691)。
- **办公室弹层没有次数限制**：`target`、`praise`、`promise`、`scout-adopt` 等按钮可反复点击，[OfficeView.cs](../../native/ui/OfficeView.cs#L520-L570)。
- **界面测试大量依赖测试钩子**：没有真实 `OnMouseDown`/`FindHit`、覆盖层叠加、禁用状态、滚动到底、租入球员出售、Dead 报价、伤病满额换人等回归用例，[SelfTest.cs](../../native/SelfTest.cs#L1605-L1704)。

---

## 建议修复顺序

1. **先修 P0**：18 队杯赛、欧冠 Tier 1 资格、34 轮赛季日期。三项都会改变赛事结构，应同时补 18 队联赛与 34 轮联赛的自测。
2. **再修 P1 的状态一致性**：伤停扣减时机、AI 转会重放、租入球员出售/续约、5 换人用完后受伤、联赛结束与杯赛/欧冠的收尾、直播比赛离开/弹窗计时。
3. **修经营漏洞**：还价校验、Dead 报价、无限点击刷信心/信任、续约改短合同、读档补发青训。
4. **最后修 AI 新闻语义**：杯赛/欧冠专用文案、平局评论、平局统计、引语去重、加时/点球。
5. **补测试**：把上述场景从“人工/探针验证”转成 `--selftest` 回归项，特别要覆盖 18 队联赛、34 轮联赛、降级后的二级联赛和杯赛/欧冠淘汰赛。

> 当前 `release/FiveLeaguesManager.exe` 仍是 v2.12.0.0，以上问题仍在可执行文件中。
