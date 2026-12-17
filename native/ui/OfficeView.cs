using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace FiveLeagues
{
    public class OfficeView : AppView
    {
        private string tab;
        private string talkMode = "";
        private string talkPlayerId = "";
        private string talkReply = "";
        private string selectedMessageId = "";

        public override string Title { get { return "办公室"; } }
        public override string NavKey { get { return "office"; } }

        public OfficeView(MainForm app, string initialTab) : base(app)
        {
            tab = string.IsNullOrEmpty(initialTab) ? "board" : initialTab;
            if (tab == "events" && app.Save != null) app.Save.UnreadEvents = 0;
        }

        protected override void Render(Graphics g)
        {
            int W = Width;
            int pad = 30;
            ContentHeight = Math.Max(Height, 860);
            Team team = World.Team(App.Save.TeamId);

            Theme.Text(g, "CLUB OFFICE · " + World.LeagueById[App.Save.LeagueId].Short, Theme.FB(8.2f), Theme.Gold, pad, 18);
            Theme.Text(g, "办公室", Theme.FB(23f), Theme.Ink, pad, 42);
            Theme.Text(g, "和董事会谈资源，和球员谈状态，和球迷谈信任。", Theme.F(9.0f), Theme.Muted, pad, 94);

            DrawTabs(g, pad, 122);
            if (tab == "board") RenderBoard(g, pad, 178, W - pad * 2, team);
            else if (tab == "players") RenderPlayers(g, pad, 178, W - pad * 2, team);
            else if (tab == "fans") RenderFans(g, pad, 178, W - pad * 2, team);
            else if (tab == "sponsor") RenderSponsor(g, pad, 178, W - pad * 2);
            else if (tab == "finance") RenderFinance(g, pad, 178, W - pad * 2);
            else if (tab == "news") RenderNews(g, pad, 178, W - pad * 2);
            else if (tab == "events") RenderEvents(g, pad, 178, W - pad * 2, team);
            else RenderInbox(g, pad, 178, W - pad * 2);
        }

        private void DrawTabs(Graphics g, int x, int y)
        {
            string[] keys = { "board", "players", "fans", "sponsor", "finance", "news", "inbox", "events" };
            string[] labels = { "董事会", "球员对话", "球迷", "赞助商", "财政", "媒体", "消息", "动态" };
            int cx = x;
            for (int i = 0; i < keys.Length; i++)
            {
                Rectangle pill = new Rectangle(cx, y, 100, 36);
                bool active = tab == keys[i];
                Theme.FillRounded(g, pill, 9, active ? Theme.Panel3 : Theme.Panel);
                Theme.StrokeRounded(g, pill, 9, active ? Theme.Gold : Theme.LineSoft, 1);
                Theme.Center(g, labels[i], active ? Theme.FB(9.2f) : Theme.F(9.2f), active ? Theme.Ink : Theme.Muted, pill);
                string captured = keys[i];
                AddHit("tab-" + keys[i], pill, delegate { tab = captured; ResetScroll(); });
                cx += 108;
            }
        }

        private void RenderBoard(Graphics g, int x, int y, int width, Team team)
        {
            int gap = 14;
            int cardWidth = (width - gap * 3) / 4;
            DrawStat(g, x, y, cardWidth, "董事会信心", App.Save.Confidence + "%", Theme.Green);
            DrawStat(g, x + cardWidth + gap, y, cardWidth, "赛季目标", App.Save.Objective, Theme.Gold);
            DrawStat(g, x + (cardWidth + gap) * 2, y, cardWidth, "转会预算", TextUtil.Money(App.Save.Budget), Theme.Gold);
            DrawStat(g, x + (cardWidth + gap) * 3, y, cardWidth, "球迷支持", App.Save.FanSupport + "%", Theme.Green);

            Rectangle meeting = new Rectangle(x, y + 106, width, 210);
            Theme.Card(g, meeting, 14);
            Theme.Text(g, "董事会会议", Theme.FB(10.5f), Theme.Ink, x + 22, y + 124);
            Theme.Text(g, "主席、体育总监和财务主管都在。你的请求会消耗董事会耐心。", Theme.F(8.0f), Theme.Muted, x + 22, y + 150);
            Theme.Text(g, "当前排名第 " + Career.UserPosition(World, App.Save) + " 名 · 目标 " + App.Save.ObjectiveRank + " 名以内",
                Theme.F(8.6f), Theme.Ink, x + 22, y + 182);
            Theme.Text(g, "工资帽 " + TextUtil.Money(App.Save.WageBudget) + " · 已用 " + TextUtil.Money(ClubEngine.WageBill(team, App.Save)),
                Theme.F(8.0f), Theme.Muted, x + 22, y + 206);

            Rectangle talk = new Rectangle(x + 22, y + 244, 170, 42);
            Theme.Button(g, talk, "与管理层会谈", true, Hover("board-talk"), true);
            AddHit("board-talk", talk, delegate { talkMode = "board"; talkReply = ""; });

            Rectangle fanTalk = new Rectangle(x + 206, y + 244, 170, 42);
            Theme.Button(g, fanTalk, "球迷开放日", false, Hover("fan-day-board"), true);
            AddHit("fan-day-board", fanTalk, delegate { FanDay(); });

            Rectangle inbox = new Rectangle(x + 390, y + 244, 150, 42);
            Theme.Button(g, inbox, "查看消息", false, Hover("board-inbox"), true);
            AddHit("board-inbox", inbox, delegate { tab = "inbox"; ResetScroll(); });

            int promiseHeight = 66 + Math.Max(1, App.Save.BoardPromises.Count) * 36;
            RenderPromises(g, x, y + 338, width);
            int infoY = y + 338 + promiseHeight + 16;
            Rectangle info = new Rectangle(x, infoY, width, 200);
            Theme.Card(g, info, 14);
            Theme.Text(g, "董事会备忘", Theme.FB(10.0f), Theme.Ink, x + 22, infoY + 18);
            int lineY = infoY + 50;
            Theme.Text(g, "· 赛季目标：" + App.Save.Objective + "。完成目标会追加预算。", Theme.F(8.2f), Theme.Muted, x + 22, lineY);
            Theme.Text(g, "· 连续输球会降低信心；信心跌破 20 会被董事会当场解雇。", Theme.F(8.2f), Theme.Muted, x + 22, lineY + 26);
            Theme.Text(g, "· 追加预算/工资帽每个赛季各能申请一次。", Theme.F(8.2f), Theme.Muted, x + 22, lineY + 52);
            Theme.Text(g, "· 球迷支持影响主场氛围和门票收入。", Theme.F(8.2f), Theme.Muted, x + 22, lineY + 78);
            ContentHeight = Math.Max(ContentHeight, infoY + 220);
        }

        private void RenderPromises(Graphics g, int x, int y, int width)
        {
            int rows = App.Save.BoardPromises.Count;
            Rectangle card = new Rectangle(x, y, width, 66 + Math.Max(1, rows) * 36);
            Theme.Card(g, card, 14);
            Theme.Text(g, "董事会承诺清单", Theme.FB(10.0f), Theme.Ink, x + 22, y + 16);
            Theme.Text(g, "接受的事件承诺和赛季目标都在这里；到期兑现增加信心，失约会扣。",
                Theme.F(7.6f), Theme.Dim, x + 22, y + 38);
            int rowY = y + 64;
            if (rows == 0)
                Theme.Text(g, "目前没有承诺。", Theme.F(8.0f), Theme.Dim, x + 22, rowY);
            foreach (BoardPromise promise in App.Save.BoardPromises)
            {
                Color color = promise.Status == "kept" ? Theme.Green : promise.Status == "broken" ? Theme.Red : Theme.Muted;
                string status = promise.Status == "kept" ? "已兑现" : promise.Status == "broken" ? "已失约" : "进行中";
                if (promise.Status == "open")
                {
                    bool reached = promise.Type == "objective" ? promise.Progress > 0 && promise.Progress <= promise.Target
                        : promise.Type == "youth" && promise.Progress >= promise.Target;
                    if (reached) { status = "已达标"; color = Theme.Green; }
                }
                string progress;
                if (promise.Type == "objective") progress = "当前第 " + promise.Progress + " / 目标前 " + promise.Target;
                else if (promise.Type == "next_win") progress = "第 " + promise.DueRound + " 轮";
                else progress = "进度 " + promise.Progress + " / " + promise.Target;
                Theme.Text(g, "· " + promise.Description, Theme.F(8.2f), promise.Status == "open" ? Theme.Ink : color, x + 22, rowY);
                Theme.Text(g, progress + " · 兑现 +" + promise.Reward + " / 失约 -" + promise.Penalty, Theme.F(7.2f), Theme.Dim, x + 430, rowY);
                Theme.Right(g, status, Theme.FB(8.0f), color, new Rectangle(x + width - 120, rowY - 2, 96, 20));
                rowY += 36;
            }
            ContentHeight = Math.Max(ContentHeight, y + card.Height + 20);
        }

        private void DrawStat(Graphics g, int x, int y, int width, string label, string value, Color color)
        {
            Rectangle card = new Rectangle(x, y, width, 82);
            Theme.Card(g, card, 12);
            Theme.Text(g, label, Theme.F(7.6f), Theme.Muted, x + 16, y + 14);
            Theme.Text(g, value, Theme.FB(13.5f), color, x + 16, y + 36);
        }

        private string FactionLine(Team team)
        {
            if (App.Save.Factions == null || App.Save.Factions.Count == 0) return "派系：暂无";
            List<string> parts = new List<string>();
            foreach (Faction faction in App.Save.Factions)
                parts.Add(faction.Name + " " + faction.MemberIds.Count + " 人（凝聚 " + faction.Cohesion + "）");
            return "派系：" + string.Join(" · ", parts.ToArray());
        }

        private void RenderEvents(Graphics g, int x, int y, int width, Team team)
        {
            Rectangle header = new Rectangle(x, y, width, 78);
            Theme.Card(g, header, 14);
            Theme.Text(g, "DAILY FEED · 每日动态", Theme.FB(8.0f), Theme.Gold, x + 22, y + 18);
            Theme.Text(g, "经纪人、媒体、董事会、球迷、教练组和其他俱乐部会隔一两天冒出来；有些日子会一次来好几条。",
                Theme.F(7.8f), Theme.Muted, x + 22, y + 42);
            Theme.Text(g, "共 " + App.Save.DayEvents.Count + " 条 · 未处理 " +
                App.Save.DayEvents.Count(e => !e.Resolved) + " 条",
                Theme.F(7.8f), Theme.Gold, x + 22, y + 58);

            int rowY = y + 96;
            int shown = 0;
            foreach (DayEvent ev in App.Save.DayEvents)
            {
                if (shown >= 40) break;
                Rectangle card = new Rectangle(x, rowY, width, 108);
                Theme.Card(g, card, 12);
                DateTime day;
                string dateText = DateTime.TryParse(ev.Date, out day) ? TextUtil.DateLong(day) : ev.Date;
                Theme.Text(g, dateText, Theme.F(7.2f), Theme.Dim, x + 16, rowY + 10);
                Color titleColor = ev.Severity >= 3 ? Theme.Red : ev.Severity == 2 ? Theme.Gold : Theme.Muted;
                Theme.Text(g, ev.Title, Theme.FB(9.6f), titleColor, x + 150, rowY + 8);
                string body = ev.Body;
                if (body.Length > 80) body = body.Substring(0, 79) + "…";
                Theme.Text(g, body, Theme.F(8.0f), ev.Type == "neutral" ? Theme.Dim : Theme.Muted, x + 16, rowY + 34);
                if (ev.Resolved)
                {
                    Theme.Text(g, "已处理：" + ev.Chosen, Theme.F(7.6f), Theme.Green, x + 16, rowY + 70);
                }
                else if (ev.Options.Count > 0)
                {
                    int buttonWidth = Math.Min(300, (width - 60) / 2);
                    int bx = x + 16;
                    foreach (EventOption option in ev.Options)
                    {
                        Rectangle button = new Rectangle(bx, rowY + 64, buttonWidth - 8, 30);
                        Theme.Button(g, button, option.Label, option == ev.Options[0], Hover("evt-" + ev.Id + "-" + option.Key), true);
                        DayEvent capturedEvent = ev;
                        string capturedKey = option.Key;
                        AddHit("evt-" + ev.Id + "-" + option.Key, button, delegate
                        {
                            string reply = DailyEvents.Resolve(World, App.Save, capturedEvent, capturedKey);
                            App.AutoSave();
                            App.ShowToast(reply);
                            Invalidate();
                        });
                        bx += buttonWidth;
                    }
                }
                else
                {
                    Theme.Text(g, "（已了解）", Theme.F(7.0f), Theme.Dim, x + 16, rowY + 70);
                }
                rowY += 114;
                shown++;
            }
            if (App.Save.DayEvents.Count == 0)
                Theme.Text(g, "目前没有动态。踢完一轮后回来看看。", Theme.F(9.0f), Theme.Muted, x + 22, y + 110);
            ContentHeight = Math.Max(ContentHeight, rowY + 30);
        }

        private void RenderPlayers(Graphics g, int x, int y, int width, Team team)
        {
            List<Player> players = team.Players.OrderByDescending(p => p.Overall).ToList();
            Rectangle card = new Rectangle(x, y, width, Math.Max(520, players.Count * 48 + 100));
            Theme.Card(g, card, 14);
            Theme.Text(g, "更衣室 · 人际关系", Theme.FB(10.5f), Theme.Ink, x + 20, y + 18);
            Theme.Text(g, "教练组信任 " + App.Save.CoachTrust + "（" + LeagueLife.CoachTrustLabel(App.Save) + "）· " + FactionLine(team),
                Theme.F(7.4f), Theme.Dim, x + 20, y + 44);
            Theme.Text(g, "球队士气 " + App.Save.Morale + " · 不满 " + ClubEngine.UnhappyCount(App.Save, team) +
                " 人 · 离队申请 " + ClubEngine.TransferRequestCount(App.Save, team) + " 人",
                Theme.F(7.6f), App.Save.Morale >= 60 ? Theme.Green : Theme.Red, x + width - 330, y + 18);

            int rowY = y + 76;
            foreach (Player player in players)
            {
                int morale = ClubEngine.MoraleFor(App.Save, player);
                Rectangle row = new Rectangle(x + 12, rowY, width - 24, 44);
                if (morale < 45) Theme.FillRounded(g, row, 7, UiColor.Alpha(Theme.Red, 12));
                else if (Hover("talkplayer-" + player.Id)) Theme.FillRounded(g, row, 7, Theme.Panel2);
                Theme.Position(g, new Rectangle(x + 20, rowY + 12, 34, 20), player.Position);
                Theme.Text(g, TextUtil.Short(player.Name, 12), Theme.FB(8.8f), Theme.Ink, x + 64, rowY + 3);
                int apps;
                App.Save.Appearances.TryGetValue(player.Id, out apps);
                int missed;
                App.Save.MissedRounds.TryGetValue(player.Id, out missed);
                ActorState actor = Relations.Ensure(App.Save, player, team);
                Theme.Text(g, "能力 " + player.Overall + " · 出场 " + apps + " · 缺阵 " + missed +
                    " · 合同 " + ClubEngine.ContractLabel(App.Save, player),
                    Theme.F(7.2f), Theme.Muted, x + 64, rowY + 27);
                Theme.Bar(g, new Rectangle(x + 300, rowY + 18, 110, 6), morale, 100, morale >= 60 ? Theme.Green : Theme.Red);
                Theme.Text(g, "士气 " + morale, Theme.F(7.6f), morale >= 60 ? Theme.Green : Theme.Red, x + 418, rowY + 14);
                Theme.Text(g, "信任 " + actor.Trust + " · 认可 " + actor.Respect + " · " + Relations.TraitLabel(player),
                    Theme.F(7.2f), actor.Trust >= 55 ? Theme.Green : actor.Trust >= 35 ? Theme.Muted : Theme.Red, x + 490, rowY + 14);
                if (actor.Level >= 1)
                    Theme.Badge(g, new Rectangle(x + width - 214, rowY + 11, 94, 20), Relations.LevelName(actor.Level), Theme.Red, true);
                else if (App.Save.TransferRequests.Contains(player.Id))
                    Theme.Badge(g, new Rectangle(x + width - 214, rowY + 11, 94, 20), "申请离队", Theme.Red, true);
                Rectangle talk = new Rectangle(x + width - 104, rowY + 9, 84, 24);
                Theme.Button(g, talk, "交流", false, Hover("talkplayer-" + player.Id), true);
                string captured = player.Id;
                AddHit("talkplayer-" + player.Id, talk, delegate { talkMode = "player"; talkPlayerId = captured; talkReply = ""; });
                rowY += 48;
            }
            ContentHeight = Math.Max(ContentHeight, y + card.Height + 20);
        }

        private void RenderFans(Graphics g, int x, int y, int width, Team team)
        {
            Rectangle hero = new Rectangle(x, y, width, 210);
            Theme.Card(g, hero, 14);
            Theme.Text(g, "球迷会", Theme.FB(10.5f), Theme.Ink, x + 22, y + 20);
            Theme.Text(g, ClubEngine.FanMood(App.Save.FanSupport) + " · 支持度 " + App.Save.FanSupport + "/100",
                Theme.FB(17f), App.Save.FanSupport >= 60 ? Theme.Green : Theme.Red, x + 22, y + 50);
            Theme.Bar(g, new Rectangle(x + 22, y + 88, width - 44, 8), App.Save.FanSupport, 100, Theme.Green);
            Theme.Text(g, "主场氛围加成 " + ((App.Save.FanSupport - 60) * 0.05 / 60.0 * 100).ToString("+0.0;-0.0;0.0") + "%",
                Theme.F(8.0f), Theme.Muted, x + 22, y + 108);
            Theme.Text(g, "球场容量 " + ClubEngine.StadiumCapacity(team) + " 人 · 本赛季门票收入 " + TextUtil.Money(App.Save.GateRevenue),
                Theme.F(8.2f), Theme.Muted, x + 22, y + 132);
            Theme.Text(g, "球迷支持度越高，主场进攻机会和门票收入越高。", Theme.F(7.6f), Theme.Dim, x + 22, y + 156);
            Rectangle fanDay = new Rectangle(x + 22, y + 176, 160, 36);
            Theme.Button(g, fanDay, "举办球迷开放日", true, Hover("fan-day"), true);
            AddHit("fan-day", fanDay, delegate { FanDay(); });
            Theme.Text(g, "费用 2M · 支持度 +5 · 士气 +3 · 每 5 轮一次", Theme.F(7.0f), Theme.Dim, x + 198, y + 184);

            Rectangle faq = new Rectangle(x, y + 232, width, 260);
            Theme.Card(g, faq, 14);
            Theme.Text(g, "球迷关心什么", Theme.FB(10.0f), Theme.Ink, x + 22, y + 250);
            int lineY = y + 282;
            Theme.Text(g, "· 赢球和进球会让看台更热情；连续惨败会让支持度下降。", Theme.F(8.2f), Theme.Muted, x + 22, lineY);
            Theme.Text(g, "· 主场门票按容量、上座率和对阵吸引力计算。", Theme.F(8.2f), Theme.Muted, x + 22, lineY + 28);
            Theme.Text(g, "· 球迷开放日能短期提升支持度，但不能替代成绩。", Theme.F(8.2f), Theme.Muted, x + 22, lineY + 56);
            Theme.Text(g, "· 球迷支持度低于 25 时，看台会出现抗议声。", Theme.F(8.2f), Theme.Muted, x + 22, lineY + 84);
            ContentHeight = Math.Max(ContentHeight, y + 520);
        }

        private void FanDay()
        {
            string result = ClubEngine.HoldFanDay(World, App.Save);
            App.AutoSave();
            App.ShowToast(result);
            Invalidate();
        }

        private void RenderSponsor(Graphics g, int x, int y, int width)
        {
            Rectangle card = new Rectangle(x, y, width, 520);
            Theme.Card(g, card, 14);
            Theme.Text(g, "赞助商", Theme.FB(10.5f), Theme.Ink, x + 22, y + 18);
            Theme.Text(g, "连续 3 场胜利会吸引赞助商。固定费用立刻到账，排名条款在赛季末结算。", Theme.F(7.6f), Theme.Dim, x + 22, y + 44);

            if (App.Save.Sponsor != null)
            {
                SponsorOffer active = App.Save.Sponsor;
                Theme.Text(g, active.Name, Theme.FB(18f), Theme.Gold, x + 22, y + 86);
                Theme.Text(g, "固定赞助费 " + TextUtil.Money(active.Fixed) + " · " + active.Condition, Theme.F(9f), Theme.Ink, x + 22, y + 118);
                Theme.Text(g, "奖金 " + TextUtil.Money(active.Bonus) + " · 赛季末按最终排名结算", Theme.F(8.2f), Theme.Muted, x + 22, y + 144);
                Theme.Text(g, "合同执行中。", Theme.F(8.2f), Theme.Green, x + 22, y + 180);
                return;
            }

            if (App.Save.SponsorOffers.Count == 0)
            {
                Theme.Text(g, "目前没有报价。打出一波连胜，商务部门会带回合同。", Theme.F(9f), Theme.Muted, x + 22, y + 94);
                return;
            }
            int rowY = y + 82;
            foreach (SponsorOffer offer in App.Save.SponsorOffers)
            {
                Rectangle offerCard = new Rectangle(x + 22, rowY, width - 44, 120);
                Theme.FillRounded(g, offerCard, 10, Theme.Panel2);
                Theme.Text(g, offer.Name, Theme.FB(12f), Theme.Ink, offerCard.X + 18, offerCard.Y + 14);
                Theme.Text(g, "固定 " + TextUtil.Money(offer.Fixed) + " · " + offer.Condition, Theme.F(8.6f), Theme.Gold, offerCard.X + 18, offerCard.Y + 42);
                Theme.Text(g, offer.Description, Theme.F(7.8f), Theme.Muted, offerCard.X + 18, offerCard.Y + 66);
                if (offer.Bonus > 0) Theme.Text(g, "达标奖金 " + TextUtil.Money(offer.Bonus), Theme.F(7.6f), Theme.Green, offerCard.X + 18, offerCard.Y + 88);
                Rectangle accept = new Rectangle(offerCard.Right - 120, offerCard.Y + 40, 100, 34);
                Theme.Button(g, accept, "签约", true, Hover("sponsor-" + offer.Id), true);
                string captured = offer.Id;
                AddHit("sponsor-" + offer.Id, accept, delegate { SignSponsor(captured); });
                rowY += 132;
            }
            ContentHeight = Math.Max(ContentHeight, y + 540);
        }

        private void SignSponsor(string offerId)
        {
            string result = ClubEngine.AcceptSponsor(App.Save, offerId);
            App.AutoSave();
            App.ShowToast(result);
            Invalidate();
        }

        private void RenderFinance(Graphics g, int x, int y, int width)
        {
            Team team = World.Team(App.Save.TeamId);
            int wages = ClubEngine.WageBill(team, App.Save);
            int revenue = App.Save.TvRevenue + App.Save.GateRevenue + App.Save.SponsorIncome + App.Save.TransferIncome;
            int costs = wages + App.Save.TransferSpend + App.Save.AgentFees + App.Save.SigningBonuses;
            Rectangle card = new Rectangle(x, y, width, 500);
            Theme.Card(g, card, 14);
            Theme.Text(g, "俱乐部财政", Theme.FB(11f), Theme.Ink, x + 24, y + 20);
            Theme.Text(g, "赛季收支概览 · 工资按当前阵容估算", Theme.F(7.8f), Theme.Dim, x + 24, y + 46);

            int col = (width - 72) / 3;
            DrawFinanceCell(g, x + 24, y + 82, col, "转会预算", TextUtil.Money(App.Save.Budget), Theme.Gold);
            DrawFinanceCell(g, x + 24 + col, y + 82, col, "工资帽", TextUtil.Money(App.Save.WageBudget), Theme.Blue);
            DrawFinanceCell(g, x + 24 + col * 2, y + 82, col, "当前工资", TextUtil.Money(wages), Theme.Red);

            Theme.Divider(g, x + 24, y + 160, x + width - 24);
            Theme.Text(g, "收入", Theme.FB(9f), Theme.Green, x + 24, y + 182);
            Theme.Text(g, "转播 " + TextUtil.Money(App.Save.TvRevenue) + " · 门票 " + TextUtil.Money(App.Save.GateRevenue) +
                " · 赞助 " + TextUtil.Money(App.Save.SponsorIncome) + " · 卖人 " + TextUtil.Money(App.Save.TransferIncome),
                Theme.F(8.2f), Theme.Muted, x + 24, y + 208);

            Theme.Text(g, "支出", Theme.FB(9f), Theme.Red, x + 24, y + 246);
            Theme.Text(g, "买人 " + TextUtil.Money(App.Save.TransferSpend) + " · 经纪人 " + TextUtil.Money(App.Save.AgentFees) +
                " · 签字费 " + TextUtil.Money(App.Save.SigningBonuses) + " · 工资 " + TextUtil.Money(wages),
                Theme.F(8.2f), Theme.Muted, x + 24, y + 272);

            Rectangle net = new Rectangle(x + 24, y + 318, width - 48, 70);
            Theme.FillRounded(g, net, 9, Theme.Panel2);
            Theme.Text(g, "预计净收支", Theme.F(7.6f), Theme.Dim, net.X + 16, net.Y + 12);
            Theme.Text(g, TextUtil.Money(revenue - costs), Theme.FB(18f), revenue >= costs ? Theme.Green : Theme.Red, net.X + 16, net.Y + 30);
            Theme.Text(g, revenue >= costs ? "财政健康" : "支出超过收入，董事会会关注", Theme.F(7.4f),
                revenue >= costs ? Theme.Green : Theme.Red, net.X + 210, net.Y + 36);
            ContentHeight = Math.Max(ContentHeight, y + 520);
        }

        private void DrawFinanceCell(Graphics g, int x, int y, int width, string label, string value, Color color)
        {
            Theme.Text(g, label, Theme.F(7.4f), Theme.Dim, x, y);
            Theme.Text(g, value, Theme.FB(15f), color, x, y + 20);
        }

        private void RenderNews(Graphics g, int x, int y, int width)
        {
            Rectangle card = new Rectangle(x, y, width, 520);
            Theme.Card(g, card, 14);
            Theme.Text(g, "媒体", Theme.FB(10.5f), Theme.Ink, x + 22, y + 18);
            Theme.Text(g, "赛前舆论、赛后报道和其他俱乐部的转会新闻。", Theme.F(7.6f), Theme.Dim, x + 22, y + 44);
            int rowY = y + 78;
            int shown = 0;
            foreach (string news in App.Save.News)
            {
                if (shown >= 10) break;
                Theme.Text(g, "·", Theme.F(9f), Theme.Gold, x + 24, rowY);
                Theme.Text(g, TextUtil.Short(news, 78), Theme.F(8.4f), Theme.Muted, x + 42, rowY);
                rowY += 34;
                shown++;
            }
            if (shown == 0) Theme.Text(g, "暂时没有新的媒体报道。", Theme.F(9f), Theme.Dim, x + 22, y + 86);
            ContentHeight = Math.Max(ContentHeight, y + 540);
        }

        private void RenderInbox(Graphics g, int x, int y, int width)
        {
            int leftWidth = (int)(width * 0.55);
            List<ClubMessage> messages = App.Save.Messages.OrderByDescending(m => m.Season).ThenByDescending(m => m.Round).ToList();
            if (selectedMessageId == "" && messages.Count > 0) selectedMessageId = messages[0].Id;
            int shown = Math.Min(14, messages.Count);
            // 卡片高度跟着实际行数走，不能固定 600 把第 8 条之后的收件箱内容裁掉。
            int panelHeight = Math.Max(360, 72 + shown * 62 + 16);
            Rectangle list = new Rectangle(x, y, leftWidth, panelHeight);
            Theme.Card(g, list, 14);
            Theme.Text(g, "收件箱", Theme.FB(10.5f), Theme.Ink, x + 20, y + 18);
            Theme.Text(g, "董事会、球员、球迷和青训主管的消息。", Theme.F(7.2f), Theme.Dim, x + 20, y + 44);
            int rowY = y + 72;
            foreach (ClubMessage message in messages.Take(14))
            {
                Rectangle row = new Rectangle(x + 12, rowY, leftWidth - 24, 58);
                bool selected = message.Id == selectedMessageId;
                if (selected) Theme.FillRounded(g, row, 8, Color.FromArgb(30, 45, 70));
                Theme.Text(g, message.From, Theme.FB(8.6f), selected ? Theme.Gold : Theme.Ink, x + 24, rowY + 8);
                Theme.Text(g, message.Subject, Theme.F(8.2f), selected ? Theme.Ink : Theme.Muted, x + 24, rowY + 26);
                Theme.Right(g, "S" + message.Season + " · R" + message.Round, Theme.F(6.8f), Theme.Dim,
                    new Rectangle(row.Right - 110, rowY, 96, 20));
                if (!message.Read) Theme.FillRounded(g, new Rectangle(x + 14, rowY + 10, 4, 4), 2, Theme.Gold);
                string captured = message.Id;
                AddHit("msg-" + message.Id, row, delegate { selectedMessageId = captured; MarkRead(captured); });
                rowY += 62;
            }
            if (messages.Count == 0)
                Theme.Text(g, "还没有消息。", Theme.F(8.4f), Theme.Dim, x + 20, rowY);

            ClubMessage selectedMessage = messages.FirstOrDefault(m => m.Id == selectedMessageId);
            Rectangle detail = new Rectangle(x + leftWidth + 16, y, width - leftWidth - 16, panelHeight);
            Theme.Card(g, detail, 14);
            if (selectedMessage == null)
            {
                Theme.Text(g, "选择一条消息查看详情。", Theme.F(8.6f), Theme.Dim, detail.X + 24, detail.Y + 80);
            }
            else
            {
                Theme.Text(g, selectedMessage.From, Theme.FB(10f), Theme.Gold, detail.X + 24, detail.Y + 24);
                Theme.Text(g, selectedMessage.Subject, Theme.FB(14f), Theme.Ink, detail.X + 24, detail.Y + 50);
                Theme.Text(g, "第 " + selectedMessage.Season + " 赛季 · 第 " + selectedMessage.Round + " 轮",
                    Theme.F(7.4f), Theme.Dim, detail.X + 24, detail.Y + 82);
                DrawWrapped(g, selectedMessage.Body, Theme.F(9.0f), Theme.Muted,
                    new Rectangle(detail.X + 24, detail.Y + 116, detail.Width - 48, Math.Max(60, panelHeight - 136)));
            }
            ContentHeight = Math.Max(ContentHeight, y + panelHeight + 20);
        }

        private void MarkRead(string id)
        {
            foreach (ClubMessage message in App.Save.Messages)
                if (message.Id == id) message.Read = true;
            App.AutoSave();
        }

        private void DrawWrapped(Graphics g, string text, Font font, Color color, Rectangle rect)
        {
            using (StringFormat format = new StringFormat())
            {
                format.Trimming = StringTrimming.Word;
                format.FormatFlags = 0;
                using (SolidBrush brush = new SolidBrush(color))
                    g.DrawString(text ?? "", font, brush, rect, format);
            }
        }

        public void OpenBoardTalkForTest()
        {
            tab = "board";
            talkMode = "board";
            talkReply = "";
        }

        public void OpenPlayerTalkForTest()
        {
            tab = "players";
            Player player = World.Team(App.Save.TeamId).Players.OrderByDescending(p => p.Overall).FirstOrDefault();
            if (player != null)
            {
                talkMode = "player";
                talkPlayerId = player.Id;
                talkReply = "";
            }
        }

        protected override void RenderFixed(Graphics g)
        {
            OverlayActive = talkMode != "";
            if (talkMode == "") return;
            PersonTalk(g);
        }

        private void PersonTalk(Graphics g)
        {
            Theme.DimScreen(g, new Rectangle(0, 0, Width, Height));
            int width = Math.Min(680, Width - 60);
            int height = talkMode == "board" ? 500 : 580;
            int x = (Width - width) / 2;
            int y = (Height - height) / 2;
            Rectangle panel = new Rectangle(x, y, width, height);
            Theme.FillRounded(g, panel, 16, Theme.Panel);
            Theme.StrokeRounded(g, panel, 16, Theme.Gold, 1.2f);

            if (talkMode == "board")
            {
                Theme.Text(g, "BOARD MEETING", Theme.FB(8.0f), Theme.Gold, x + 26, y + 22);
                Theme.Text(g, "和董事会谈谈", Theme.FB(18f), Theme.Ink, x + 26, y + 44);
                Theme.Text(g, "选择一个话题。每个赛季预算和工资帽各只能申请一次。", Theme.F(8.0f), Theme.Muted, x + 26, y + 88);
                string[] actions = { "budget", "wage", "target", "commit" };
                string[] labels = { "申请追加转会预算", "申请提高工资帽", "讨论赛季目标", "承诺下一轮取胜" };
                for (int i = 0; i < actions.Length; i++)
                {
                    Rectangle option = new Rectangle(x + 26, y + 118 + i * 52, width - 52, 42);
                    Theme.FillRounded(g, option, 9, Theme.Panel2);
                    Theme.StrokeRounded(g, option, 9, Theme.LineSoft, 1);
                    Theme.Text(g, labels[i], Theme.FB(9.2f), Theme.Ink, option.X + 16, option.Y + 12);
                    string captured = actions[i];
                    AddHit("board-" + actions[i], option, delegate
                    {
                        talkReply = ClubEngine.BoardAction(World, App.Save, captured);
                        App.AutoSave();
                        Invalidate();
                    }, true);
                }
            }
            else
            {
                Player player = World.Player(talkPlayerId);
                if (player == null) { talkMode = ""; return; }
                Theme.Text(g, "PLAYER TALK", Theme.FB(8.0f), Theme.Gold, x + 26, y + 22);
                Theme.Text(g, "和 " + player.Name + " 谈谈", Theme.FB(17f), Theme.Ink, x + 26, y + 44);
                ActorState actor = Relations.Ensure(App.Save, player, World.Team(App.Save.TeamId));
                string level = Relations.LevelName(actor.Level);
                Theme.Text(g, player.Position + " · 能力 " + player.Overall + " · 士气 " + ClubEngine.MoraleFor(App.Save, player) +
                    " · 信任 " + actor.Trust + " · 认可 " + actor.Respect + " · " + Relations.TraitLabel(player) +
                    " · " + (actor.Level > 0 ? "状态：" + level : "状态：正常"),
                    Theme.F(8.2f), actor.Level > 0 ? Theme.Gold : Theme.Muted, x + 26, y + 88);
                if (actor.Memories.Count > 0)
                    Theme.Text(g, "最近：" + actor.Memories[0].Note + "（第 " + actor.Memories[0].Round + " 轮）",
                        Theme.F(7.4f), Theme.Dim, x + 26, y + 106);
                string[] actions = { "praise", "criticize", "comfort", "warn", "promise", "mediate", "renew" };
                string[] labels = {
                    "表扬他最近的表现", "批评他的状态", "安抚他（信任 +6，压力 -16）", "警告他（短期压住，记仇）",
                    "承诺下一场首发（失约代价很大）", "请队长出面调解", "谈续约"
                };
                for (int i = 0; i < actions.Length; i++)
                {
                    Rectangle option = new Rectangle(x + 26, y + 132 + i * 42, width - 52, 34);
                    Theme.FillRounded(g, option, 9, Theme.Panel2);
                    Theme.StrokeRounded(g, option, 9, Theme.LineSoft, 1);
                    Theme.Text(g, labels[i], Theme.F(9.0f), Theme.Ink, option.X + 16, option.Y + 11);
                    string captured = actions[i];
                    AddHit("player-" + actions[i], option, delegate
                    {
                        Player current = World.Player(talkPlayerId);
                        if (current != null) talkReply = ClubEngine.PlayerAction(World, App.Save, current, captured);
                        App.AutoSave();
                        Invalidate();
                    }, true);
                }
            }

            Theme.Text(g, talkReply, Theme.F(8.4f), talkReply.StartsWith("拒绝了") || talkReply.Contains("不足") ? Theme.Red : Theme.Green,
                x + 26, y + height - 76);
            Rectangle close = new Rectangle(x + width - 104, y + height - 54, 78, 32);
            Theme.GhostButton(g, close, "结束", Hover("close-talk"));
            AddHit("close-talk", close, delegate { talkMode = ""; talkReply = ""; }, true);
        }
    }
}
