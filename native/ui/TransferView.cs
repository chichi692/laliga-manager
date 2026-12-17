using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace FiveLeagues
{
    public class TransferView : AppView
    {
        private string tab;
        private string positionFilter = "ALL";
        private string scope = "affordable";
        private Player offerPlayer;
        private string offerFeedback = "";
        private bool offerSigned;
        private int wagePercent = 100;
        private int contractYears = 3;
        private Player loanPlayer;
        private string loanFeedback = "";
        private double loanFee;
        private double loanShare = 0.5;
        private double loanBuyOption;
        private double loanCounterFee;
        private SaleOffer saleOffer;
        private string saleFeedback = "";
        private bool showBudgetAlloc;
        private string budgetFeedback = "";
        private Player renewPlayer;
        private int renewWagePercent = 100;
        private int renewYears = 3;
        private string renewFeedback = "";

        public override string Title { get { return "转会与合同"; } }
        public override string NavKey { get { return "transfer"; } }

        public TransferView(MainForm app, string initialTab) : base(app)
        {
            tab = string.IsNullOrEmpty(initialTab) ? "market" : initialTab;
        }

        protected override void Render(Graphics g)
        {
            int W = Width;
            int pad = 30;
            ContentHeight = Math.Max(Height, 900);
            Team team = World.Team(App.Save.TeamId);
            League league = World.LeagueById[App.Save.LeagueId];

            Theme.Text(g, "TRANSFER & CONTRACTS · " + league.Short + " · " + App.Save.Season + "/" + (App.Save.Season + 1), Theme.FB(8.2f), Theme.Gold, pad, 18);
            Theme.Text(g, "转会与合同", Theme.FB(23f), Theme.Ink, pad, 42);
            Theme.Text(g, ClubEngine.WindowLabel(App.Save) + " · 预算 " + TextUtil.Money(App.Save.Budget) +
                " · 工资 " + TextUtil.Money(ClubEngine.WageBill(team, App.Save)) + " / " + TextUtil.Money(App.Save.WageBudget),
                Theme.F(9.0f), Theme.Muted, pad, 94);
            Rectangle alloc = new Rectangle(W - pad - 142, 78, 142, 30);
            Theme.Button(g, alloc, "调整预算分配", false, Hover("budget-alloc"), true);
            AddHit("budget-alloc", alloc, OpenBudgetAlloc);

            DrawTabs(g, pad, 122);
            if (tab == "market") RenderMarket(g, pad, 178, W - pad * 2, team);
            else if (tab == "contracts") RenderContracts(g, pad, 178, W - pad * 2, team);
            else if (tab == "free") RenderFreeAgents(g, pad, 178, W - pad * 2, team);
            else RenderHistory(g, pad, 178, W - pad * 2);
        }

        private void DrawTabs(Graphics g, int x, int y)
        {
            string[] keys = { "market", "contracts", "free", "history" };
            string[] labels = { "转会市场", "合同管理", "自由球员", "转会记录" };
            int cx = x;
            for (int i = 0; i < keys.Length; i++)
            {
                Rectangle pill = new Rectangle(cx, y, 108, 36);
                bool active = tab == keys[i];
                Theme.FillRounded(g, pill, 9, active ? Theme.Panel3 : Theme.Panel);
                Theme.StrokeRounded(g, pill, 9, active ? Theme.Gold : Theme.LineSoft, 1);
                Theme.Center(g, labels[i], active ? Theme.FB(9.2f) : Theme.F(9.2f), active ? Theme.Ink : Theme.Muted, pill);
                string captured = keys[i];
                AddHit("tab-" + keys[i], pill, delegate { tab = captured; ResetScroll(); });
                cx += 116;
            }
        }

        /* ------------------------------------------------------------------ */
        /* 市场                                                                */
        /* ------------------------------------------------------------------ */

        private void RenderMarket(Graphics g, int x, int y, int width, Team team)
        {
            int gap = 12;
            int cardWidth = (width - gap * 3) / 4;
            DrawSummary(g, x, y, cardWidth, "可用转会预算", TextUtil.Money(App.Save.Budget), Theme.Gold);
            DrawSummary(g, x + cardWidth + gap, y, cardWidth, "工资空间",
                TextUtil.Money(Math.Max(0, App.Save.WageBudget - ClubEngine.WageBill(team, App.Save))), Theme.Green);
            DrawSummary(g, x + (cardWidth + gap) * 2, y, cardWidth, "阵容人数", team.Players.Count + " / " + ClubEngine.MaxSquad, Theme.Ink);
            DrawSummary(g, x + (cardWidth + gap) * 3, y, cardWidth, "转会窗",
                ClubEngine.TransferWindowOpen(App.Save) ? "开放中" : "已关闭",
                ClubEngine.TransferWindowOpen(App.Save) ? Theme.Green : Theme.Red);

            int fy = y + 104;
            string[] posKeys = { "ALL", "GK", "DEF", "MID", "ATT" };
            string[] posLabels = { "全部", "门将", "后卫", "中场", "前锋" };
            int px = x;
            for (int i = 0; i < posKeys.Length; i++)
            {
                Rectangle pill = new Rectangle(px, fy, 62, 28);
                bool active = positionFilter == posKeys[i];
                Theme.FillRounded(g, pill, 7, active ? UiColor.Alpha(Theme.Gold, 30) : Theme.Panel2);
                Theme.StrokeRounded(g, pill, 7, active ? Theme.Gold : Theme.LineSoft, 1);
                Theme.Center(g, posLabels[i], active ? Theme.FB(8.0f) : Theme.F(8.0f), active ? Theme.Gold : Theme.Muted, pill);
                string captured = posKeys[i];
                AddHit("pos-" + captured, pill, delegate { positionFilter = captured; ResetScroll(); });
                px += 68;
            }

            string[] scopeKeys = { "willing", "affordable", "loan", "all" };
            string[] scopeLabels = { "愿意来", "买得起", "租借", "全部" };
            int sx = x + 390;
            for (int i = 0; i < scopeKeys.Length; i++)
            {
                Rectangle pill = new Rectangle(sx, fy, 68, 28);
                bool active = scope == scopeKeys[i];
                Theme.FillRounded(g, pill, 7, active ? UiColor.Alpha(Theme.Blue, 32) : Theme.Panel2);
                Theme.StrokeRounded(g, pill, 7, active ? Theme.Blue : Theme.LineSoft, 1);
                Theme.Center(g, scopeLabels[i], active ? Theme.FB(8.0f) : Theme.F(8.0f), active ? Theme.Blue : Theme.Muted, pill);
                string captured = scopeKeys[i];
                AddHit("scope-" + captured, pill, delegate { scope = captured; ResetScroll(); });
                sx += 74;
            }

            Theme.Text(g, "报价/租借都需要对方俱乐部同意；租借赛季末归队。", Theme.F(7.4f), Theme.Dim, x + 700, fy + 7);

            List<Player> players = MarketPlayers(team);
            int listY = fy + 48;
            int rowHeight = 34;
            int listHeight = Math.Max(460, players.Count * rowHeight + 66);
            Rectangle card = new Rectangle(x, listY, width, listHeight);
            Theme.Card(g, card, 14);
            Theme.Text(g, "可谈判球员", Theme.FB(10.2f), Theme.Ink, x + 20, listY + 16);
            Theme.Text(g, "共 " + players.Count + " 人 · 身价/工资由能力、年龄和位置决定", Theme.F(7.2f), Theme.Dim, x + 110, listY + 18);

            int rowY = listY + 50;
            DrawMarketHeader(g, x, width, rowY);
            Theme.Divider(g, x + 18, rowY + 18, x + width - 18);
            rowY += 26;
            for (int i = 0; i < players.Count; i++)
            {
                Player player = players[i];
                bool blocked;
                double asking = ClubEngine.AskingFor(World, App.Save, player, out blocked);
                string interest = ClubEngine.InterestOf(player, team.Strength);
                double wage = ClubEngine.DemandedWage(player, interest);
                Team club = World.Team(player.TeamId);
                if (i % 2 == 0)
                    Theme.FillRounded(g, new Rectangle(x + 12, rowY - 3, width - 24, rowHeight - 2), 6, Color.FromArgb(13, 22, 38));
                Theme.Text(g, (i + 1).ToString(), Theme.F(7.6f), Theme.Dim, x + 20, rowY + 2);
                Theme.Position(g, new Rectangle(x + 48, rowY, 34, 19), player.Position);
                Theme.Shield(g, new Rectangle(x + 90, rowY, 19, 19), club != null ? club.PrimaryColor : Theme.Panel3,
                    club != null ? club.SecondaryColor : Theme.Line, club != null ? club.Short : "?", false);
                Theme.Text(g, TextUtil.Short(player.Name, 10), Theme.FB(8.8f), Theme.Ink, x + 118, rowY + 2);
                Theme.Text(g, TextUtil.Short(club != null ? club.Short : "自由身", 8), Theme.F(7.6f), Theme.Muted, x + 238, rowY + 3);
                Theme.Text(g, player.Age + " 岁", Theme.F(7.6f), Theme.Muted, x + 322, rowY + 3);
                Theme.Text(g, player.Overall.ToString(), Theme.FB(8.8f), player.Overall >= 85 ? Theme.Gold : Theme.Ink, x + 392, rowY + 2);
                Theme.Text(g, TextUtil.Money(asking), Theme.FB(8.4f), blocked ? Theme.Red : Theme.Gold, x + 442, rowY + 2);
                Theme.Text(g, TextUtil.Money(wage), Theme.F(7.8f), Theme.Muted, x + 542, rowY + 3);
                string interestLabel = interest == "refuse" ? "不来" : interest == "hesitant" ? "犹豫" : "愿意";
                Color interestColor = interest == "refuse" ? Theme.Red : interest == "hesitant" ? Theme.Gold : Theme.Green;
                Theme.Badge(g, new Rectangle(x + 622, rowY + 1, 44, 18), interestLabel, interestColor, true);

                Rectangle button = new Rectangle(x + width - 96, rowY - 1, 72, 24);
                bool enabled = !blocked && interest != "refuse" && ClubEngine.TransferWindowOpen(App.Save) && team.Players.Count < ClubEngine.MaxSquad;
                Theme.Button(g, button, "报价", false, Hover("offer-" + player.Id), enabled);
                string capturedId = player.Id;
                AddHit("offer-" + player.Id, button, delegate { OpenOffer(capturedId); });

                Rectangle loan = new Rectangle(x + width - 164, rowY - 1, 60, 24);
                bool loanEnabled = enabled && ClubEngine.CanLoan(player);
                Theme.Button(g, loan, "租借", false, Hover("loan-" + player.Id), loanEnabled);
                AddHit("loan-" + player.Id, loan, delegate { OpenLoan(capturedId); });
                rowY += rowHeight;
            }
            if (players.Count == 0)
                Theme.Text(g, "没有符合条件的球员，试试切换筛选。", Theme.F(8.4f), Theme.Dim, x + 20, rowY + 8);
            ContentHeight = Math.Max(ContentHeight, listY + listHeight + 24);
        }

        private void DrawSummary(Graphics g, int x, int y, int width, string label, string value, Color color)
        {
            Rectangle card = new Rectangle(x, y, width, 82);
            Theme.Card(g, card, 12);
            Theme.Text(g, label, Theme.F(7.6f), Theme.Muted, x + 16, y + 14);
            Theme.Text(g, value, Theme.FB(15f), color, x + 16, y + 36);
        }

        private void DrawMarketHeader(Graphics g, int x, int width, int rowY)
        {
            Theme.Text(g, "#", Theme.F(7.0f), Theme.Dim, x + 20, rowY);
            Theme.Text(g, "位置", Theme.F(7.0f), Theme.Dim, x + 48, rowY);
            Theme.Text(g, "球员", Theme.F(7.0f), Theme.Dim, x + 90, rowY);
            Theme.Text(g, "俱乐部", Theme.F(7.0f), Theme.Dim, x + 238, rowY);
            Theme.Text(g, "年龄", Theme.F(7.0f), Theme.Dim, x + 322, rowY);
            Theme.Text(g, "能力", Theme.F(7.0f), Theme.Dim, x + 392, rowY);
            Theme.Text(g, "要价", Theme.F(7.0f), Theme.Dim, x + 442, rowY);
            Theme.Text(g, "年薪", Theme.F(7.0f), Theme.Dim, x + 542, rowY);
            Theme.Text(g, "意愿", Theme.F(7.0f), Theme.Dim, x + 622, rowY);
        }

        private List<Player> MarketPlayers(Team team)
        {
            List<Player> all = new List<Player>();
            foreach (Team club in World.Teams)
            {
                if (club.Id == team.Id) continue;
                foreach (Player player in club.Players)
                {
                    if (positionFilter != "ALL" && Positions.Group(player.Position) != positionFilter) continue;
                    string interest = ClubEngine.InterestOf(player, team.Strength);
                    if (scope == "willing" && interest == "refuse") continue;
                    if (scope == "loan" && !ClubEngine.CanLoan(player)) continue;
                    bool blocked;
                    double asking = ClubEngine.AskingFor(World, App.Save, player, out blocked);
                    if (blocked && scope != "all") continue;
                    if (scope == "affordable")
                    {
                        if (asking > App.Save.Budget) continue;
                        if (ClubEngine.WageBill(team, App.Save) + ClubEngine.DemandedWage(player, interest) > App.Save.WageBudget) continue;
                    }
                    else if (scope == "loan")
                    {
                        if (ClubEngine.RequiredLoanFee(player, 0.5) > App.Save.Budget) continue;
                        if (ClubEngine.WageBill(team, App.Save) + ClubEngine.PlayerWage(player) * 0.5 > App.Save.WageBudget) continue;
                    }
                    all.Add(player);
                }
            }
            return all.OrderByDescending(p => p.Overall).ThenBy(p => p.Age).Take(60).ToList();
        }

        /* ------------------------------------------------------------------ */
        /* 报价弹层                                                            */
        /* ------------------------------------------------------------------ */

        public void OpenFirstOfferForTest()
        {
            List<Player> players = MarketPlayers(World.Team(App.Save.TeamId));
            if (players.Count > 0) OpenOffer(players[0].Id);
        }

        public void OpenFirstLoanForTest()
        {
            foreach (Team club in World.Teams)
            {
                if (club.Id == App.Save.TeamId) continue;
                foreach (Player player in club.Players.OrderBy(p => p.Age))
                {
                    if (!ClubEngine.CanLoan(player)) continue;
                    if (ClubEngine.InterestOf(player, World.Team(App.Save.TeamId).Strength) == "refuse") continue;
                    OpenLoan(player.Id);
                    if (loanPlayer != null) return;
                }
            }
        }

        public void OpenFirstRenewForTest()
        {
            Player player = World.Team(App.Save.TeamId).Players.OrderByDescending(p => p.Overall).FirstOrDefault();
            if (player != null) OpenRenew(player.Id);
        }

        public void OpenFirstSaleForTest()
        {
            Team team = World.Team(App.Save.TeamId);
            foreach (Player player in team.Players.OrderByDescending(p => p.Overall))
            {
                OpenSale(player.Id);
                if (saleOffer != null) return;
            }
        }

        private void OpenOffer(string playerId)
        {
            Player player = World.Player(playerId);
            if (player == null) return;
            if (!ClubEngine.TransferWindowOpen(App.Save))
            {
                App.ShowToast("转会窗已关闭");
                return;
            }
            loanPlayer = null;
            saleOffer = null;
            showBudgetAlloc = false;
            offerPlayer = player;
            offerFeedback = "";
            offerSigned = false;
            wagePercent = 100;
            contractYears = 3;
            ClubEngine.Negotiation(World, App.Save, player);
            Invalidate();
        }

        protected override void RenderFixed(Graphics g)
        {
            OverlayActive = offerPlayer != null || loanPlayer != null || saleOffer != null || showBudgetAlloc || renewPlayer != null;
            if (renewPlayer != null) { RenderRenewOverlay(g); return; }
            if (showBudgetAlloc) { RenderBudgetAlloc(g); return; }
            if (saleOffer != null) { RenderSaleOverlay(g); return; }
            if (loanPlayer != null) { RenderLoanOverlay(g); return; }
            if (offerPlayer == null) return;
            Team team = World.Team(App.Save.TeamId);
            Team club = World.Team(offerPlayer.TeamId);
            bool blocked;
            double asking = ClubEngine.AskingFor(World, App.Save, offerPlayer, out blocked);
            double wage = ClubEngine.DemandedWage(offerPlayer, ClubEngine.InterestOf(offerPlayer, team.Strength));
            NegotiationState state;
            App.Save.Negotiations.TryGetValue(offerPlayer.Id, out state);
            double counter = state != null ? state.Counter : 0;

            Theme.DimScreen(g, new Rectangle(0, 0, Width, Height));
            int width = Math.Min(700, Width - 60);
            double clause = ClubEngine.ReleaseClause(App.Save, offerPlayer);
            int height = clause > 0 ? 700 : counter > 0 ? 620 : 560;
            int x = (Width - width) / 2;
            int y = (Height - height) / 2;
            Rectangle panel = new Rectangle(x, y, width, height);
            Theme.FillRounded(g, panel, 16, Theme.Panel);
            Theme.StrokeRounded(g, panel, 16, Theme.Gold, 1.2f);

            Theme.Text(g, "TRANSFER TALKS · " + club.Short, Theme.FB(8.0f), Theme.Gold, x + 26, y + 22);
            Theme.Text(g, "谈判 · " + offerPlayer.Name, Theme.FB(17f), Theme.Ink, x + 26, y + 44);
            Theme.Text(g, offerPlayer.Position + " · " + offerPlayer.Age + " 岁 · 能力 " + offerPlayer.Overall +
                " · 身价 " + TextUtil.Money(ClubEngine.PlayerValue(offerPlayer)),
                Theme.F(8.4f), Theme.Muted, x + 26, y + 88);

            Rectangle info = new Rectangle(x + 26, y + 118, width - 52, 82);
            Theme.FillRounded(g, info, 9, Theme.Panel2);
            Theme.Text(g, "卖方要价", Theme.F(7.4f), Theme.Dim, info.X + 16, info.Y + 12);
            Theme.Text(g, TextUtil.Money(asking), Theme.FB(14f), blocked ? Theme.Red : Theme.Gold, info.X + 16, info.Y + 30);
            Theme.Text(g, "预算 " + TextUtil.Money(App.Save.Budget) + " · 工资空间 " +
                TextUtil.Money(Math.Max(0, App.Save.WageBudget - ClubEngine.WageBill(team, App.Save))),
                Theme.F(7.6f), Theme.Muted, info.X + 220, info.Y + 16);
            Theme.Text(g, "球员年薪 " + TextUtil.Money(wage) + " · 合同 " + ClubEngine.ContractLabel(App.Save, offerPlayer),
                Theme.F(7.6f), Theme.Muted, info.X + 220, info.Y + 38);
            if (blocked)
                Theme.Text(g, "对方标记为非卖品，无法谈判。", Theme.F(7.8f), Theme.Red, info.X + 220, info.Y + 58);
            else if (counter > 0)
                Theme.Text(g, "对方上一轮还价：" + TextUtil.Money(counter), Theme.FB(8.2f), Theme.Gold, info.X + 220, info.Y + 58);

            Theme.Text(g, offerFeedback, Theme.F(8.4f), offerFeedback.StartsWith("已签下") ? Theme.Green : Theme.Red, x + 26, y + 206);
            Theme.Text(g, "个人条款 · 球员要求年薪 " + TextUtil.Money(wage) + " · 合同年限可谈", Theme.FB(8.0f), Theme.Dim, x + 26, y + 232);

            int[] percents = { 90, 100, 110 };
            for (int i = 0; i < percents.Length; i++)
            {
                Rectangle pill = new Rectangle(x + 26 + i * 96, y + 252, 88, 28);
                bool active = wagePercent == percents[i];
                Theme.FillRounded(g, pill, 7, active ? UiColor.Alpha(Theme.Gold, 32) : Theme.Panel2);
                Theme.StrokeRounded(g, pill, 7, active ? Theme.Gold : Theme.LineSoft, 1);
                Theme.Center(g, percents[i] + "%", active ? Theme.FB(8.0f) : Theme.F(8.0f), active ? Theme.Gold : Theme.Muted, pill);
                int captured = percents[i];
                AddHit("wage-" + captured, pill, delegate { wagePercent = captured; }, true);
            }
            int[] years = { 2, 3, 4 };
            for (int i = 0; i < years.Length; i++)
            {
                Rectangle pill = new Rectangle(x + 330 + i * 78, y + 252, 70, 28);
                bool active = contractYears == years[i];
                Theme.FillRounded(g, pill, 7, active ? UiColor.Alpha(Theme.Blue, 32) : Theme.Panel2);
                Theme.StrokeRounded(g, pill, 7, active ? Theme.Blue : Theme.LineSoft, 1);
                Theme.Center(g, years[i] + " 年", active ? Theme.FB(8.0f) : Theme.F(8.0f), active ? Theme.Blue : Theme.Muted, pill);
                int captured = years[i];
                AddHit("years-" + captured, pill, delegate { contractYears = captured; }, true);
            }

            Theme.Text(g, "报价选项", Theme.FB(8.0f), Theme.Dim, x + 26, y + 316);
            string[] labels = { "按要价", "90%", "80%" };
            double[] values = { asking, Math.Round(asking * 0.9 * 10) / 10.0, Math.Round(asking * 0.8 * 10) / 10.0 };
            for (int i = 0; i < 3; i++)
            {
                Rectangle button = new Rectangle(x + 26, y + 340 + i * 50, width - 52, 40);
                bool enabled = !blocked && !offerSigned;
                Theme.Button(g, button, labels[i] + "  " + TextUtil.Money(values[i]), i == 0, Hover("bid-" + i), enabled);
                double captured = values[i];
                AddHit("bid-" + i, button, delegate { SubmitOffer(captured); }, true);
            }

            if (counter > 0)
            {
                Rectangle accept = new Rectangle(x + 26, y + 496, width - 52, 38);
                Theme.Button(g, accept, "接受对方还价 " + TextUtil.Money(counter), false, Hover("accept-counter"), !offerSigned);
                AddHit("accept-counter", accept, AcceptCounter, true);
            }

            if (clause > 0)
            {
                Rectangle clauseButton = new Rectangle(x + 26, y + 544, width - 52, 40);
                Theme.Button(g, clauseButton, "支付解约金 " + TextUtil.Money(clause) + " 直接签下", false,
                    Hover("clause"), App.Save.Budget >= clause);
                AddHit("clause", clauseButton, PayClause, true);
            }

            Rectangle close = new Rectangle(x + width - 96, y + height - 48, 70, 30);
            Theme.GhostButton(g, close, "关闭", Hover("close-offer"));
            AddHit("close-offer", close, delegate { offerPlayer = null; offerFeedback = ""; }, true);
        }

        private void SubmitOffer(double amount)
        {
            if (offerPlayer == null) return;
            double demanded = ClubEngine.DemandedWage(offerPlayer, ClubEngine.InterestOf(offerPlayer, World.Team(App.Save.TeamId).Strength));
            double wageOffer = Math.Round(demanded * wagePercent / 100.0 * 10) / 10.0;
            ClubEngine.OfferOutcome outcome = ClubEngine.MakeOffer(World, App.Save, offerPlayer, amount, wageOffer, contractYears);
            offerFeedback = outcome.Message;
            if (outcome.Status == "accept")
            {
                offerSigned = true;
                App.AutoSave();
                App.ShowToast(outcome.Message);
                App.ShowTransfer("market");
                return;
            }
            App.AutoSave();
            Invalidate();
        }

        private void AcceptCounter()
        {
            if (offerPlayer == null) return;
            double demanded = ClubEngine.DemandedWage(offerPlayer, ClubEngine.InterestOf(offerPlayer, World.Team(App.Save.TeamId).Strength));
            double wageOffer = Math.Round(demanded * wagePercent / 100.0 * 10) / 10.0;
            ClubEngine.OfferOutcome outcome = ClubEngine.AcceptCounter(World, App.Save, offerPlayer, wageOffer, contractYears);
            offerFeedback = outcome.Message;
            if (outcome.Status == "accept")
            {
                offerSigned = true;
                App.AutoSave();
                App.ShowToast(outcome.Message);
                App.ShowTransfer("market");
                return;
            }
            Invalidate();
        }

        private void PayClause()
        {
            if (offerPlayer == null) return;
            ClubEngine.OfferOutcome outcome = ClubEngine.PayReleaseClause(World, App.Save, offerPlayer);
            offerFeedback = outcome.Message;
            if (outcome.Status == "accept")
            {
                offerSigned = true;
                App.AutoSave();
                App.ShowToast(outcome.Message);
                App.ShowTransfer("market");
                return;
            }
            Invalidate();
        }

        /* ------------------------------------------------------------------ */
        /* 预算分配                                                            */
        /* ------------------------------------------------------------------ */

        public void OpenBudgetAllocForTest()
        {
            OpenBudgetAlloc();
        }

        private void OpenBudgetAlloc()
        {
            offerPlayer = null;
            loanPlayer = null;
            saleOffer = null;
            showBudgetAlloc = true;
            budgetFeedback = "";
        }

        private void RenderBudgetAlloc(Graphics g)
        {
            Theme.DimScreen(g, new Rectangle(0, 0, Width, Height));
            int width = 620;
            int height = 390;
            int x = (Width - width) / 2;
            int y = (Height - height) / 2;
            Rectangle panel = new Rectangle(x, y, width, height);
            Theme.FillRounded(g, panel, 16, Theme.Panel);
            Theme.StrokeRounded(g, panel, 16, Theme.Gold, 1.2f);
            Team team = World.Team(App.Save.TeamId);
            Theme.Text(g, "BUDGET ALLOCATION", Theme.FB(8.0f), Theme.Gold, x + 26, y + 22);
            Theme.Text(g, "调整预算分配", Theme.FB(17f), Theme.Ink, x + 26, y + 44);
            Theme.Text(g, "转会预算和工资帽可以互相调拨；工资帽不能低于当前工资支出。", Theme.F(8.0f), Theme.Muted, x + 26, y + 84);

            Rectangle info = new Rectangle(x + 26, y + 112, width - 52, 78);
            Theme.FillRounded(g, info, 9, Theme.Panel2);
            Theme.Text(g, "转会预算", Theme.F(7.6f), Theme.Dim, info.X + 16, info.Y + 12);
            Theme.Text(g, TextUtil.Money(App.Save.Budget), Theme.FB(14f), Theme.Gold, info.X + 16, info.Y + 30);
            Theme.Text(g, "工资帽", Theme.F(7.6f), Theme.Dim, info.X + 250, info.Y + 12);
            Theme.Text(g, TextUtil.Money(App.Save.WageBudget), Theme.FB(14f), Theme.Green, info.X + 250, info.Y + 30);
            Theme.Text(g, "已用 " + TextUtil.Money(ClubEngine.WageBill(team, App.Save)), Theme.F(7.6f), Theme.Muted, info.X + 420, info.Y + 34);

            Rectangle toWage = new Rectangle(x + 26, y + 210, width - 52, 46);
            Theme.Button(g, toWage, "从转会预算划 10M 到工资帽", true, Hover("to-wage"), App.Save.Budget >= 10);
            AddHit("to-wage", toWage, delegate { ShiftBudget(10); }, true);
            Rectangle toTransfer = new Rectangle(x + 26, y + 266, width - 52, 46);
            Theme.Button(g, toTransfer, "从工资帽划 10M 到转会预算", false, Hover("to-transfer"),
                App.Save.WageBudget - 10 >= ClubEngine.WageBill(team, App.Save) + 1);
            AddHit("to-transfer", toTransfer, delegate { ShiftBudget(-10); }, true);

            Theme.Text(g, budgetFeedback, Theme.F(8.2f), budgetFeedback.StartsWith("已把") ? Theme.Green : Theme.Red, x + 26, y + 326);
            Rectangle close = new Rectangle(x + width - 96, y + height - 46, 70, 30);
            Theme.GhostButton(g, close, "关闭", Hover("close-budget"));
            AddHit("close-budget", close, delegate { showBudgetAlloc = false; budgetFeedback = ""; }, true);
        }

        private void ShiftBudget(int amount)
        {
            budgetFeedback = ClubEngine.ShiftBudget(World, App.Save, amount);
            App.AutoSave();
            Invalidate();
        }

        /* ------------------------------------------------------------------ */
        /* 租借                                                                */
        /* ------------------------------------------------------------------ */

        private void OpenLoan(string playerId)
        {
            Player player = World.Player(playerId);
            if (player == null) return;
            if (!ClubEngine.TransferWindowOpen(App.Save)) { App.ShowToast("转会窗已关闭"); return; }
            if (!ClubEngine.CanLoan(player)) { App.ShowToast("对方只愿意出售，不出租"); return; }
            offerPlayer = null;
            saleOffer = null;
            showBudgetAlloc = false;
            loanPlayer = player;
            loanFeedback = "";
            loanShare = 0.5;
            loanBuyOption = 0;
            loanCounterFee = 0;
            loanFee = ClubEngine.RequiredLoanFee(player, loanShare, loanBuyOption);
            Invalidate();
        }

        private void RenderLoanOverlay(Graphics g)
        {
            Team team = World.Team(App.Save.TeamId);
            Team club = World.Team(loanPlayer.TeamId);
            Theme.DimScreen(g, new Rectangle(0, 0, Width, Height));
            int width = Math.Min(720, Width - 60);
            int height = 610;
            int x = (Width - width) / 2;
            int y = (Height - height) / 2;
            Rectangle panel = new Rectangle(x, y, width, height);
            Theme.FillRounded(g, panel, 16, Theme.Panel);
            Theme.StrokeRounded(g, panel, 16, Theme.Blue, 1.2f);

            Theme.Text(g, "LOAN CONTRACT · " + (club != null ? club.Short : "原俱乐部"), Theme.FB(8.0f), Theme.Blue, x + 26, y + 22);
            Theme.Text(g, "租借合同 · " + loanPlayer.Name, Theme.FB(17f), Theme.Ink, x + 26, y + 44);
            Theme.Text(g, loanPlayer.Position + " · " + loanPlayer.Age + " 岁 · 能力 " + loanPlayer.Overall +
                " · 身价 " + TextUtil.Money(ClubEngine.PlayerValue(loanPlayer)) + " · 租借期至赛季末",
                Theme.F(8.4f), Theme.Muted, x + 26, y + 88);
            Theme.Text(g, "租借费、工资承担比例和买断条款都可以谈；母俱乐部会给出还价。", Theme.F(8.0f), Theme.Dim, x + 26, y + 112);

            Rectangle info = new Rectangle(x + 26, y + 136, width - 52, 72);
            Theme.FillRounded(g, info, 9, Theme.Panel2);
            Theme.Text(g, "预算 " + TextUtil.Money(App.Save.Budget) + " · 工资空间 " +
                TextUtil.Money(Math.Max(0, App.Save.WageBudget - ClubEngine.WageBill(team, App.Save))),
                Theme.F(7.8f), Theme.Muted, info.X + 16, info.Y + 12);
            Theme.Text(g, "球员意愿：" +
                (ClubEngine.InterestOf(loanPlayer, team.Strength) == "willing" ? "愿意" : "犹豫") +
                " · 你的报价：租借费 " + TextUtil.Money(loanFee) + " · 工资 " + (int)(loanShare * 100) + "%" +
                (loanBuyOption > 0 ? " · 买断 " + TextUtil.Money(loanBuyOption) : " · 无买断"),
                Theme.F(7.8f), Theme.Ink, info.X + 16, info.Y + 36);
            Theme.Text(g, loanFeedback, Theme.F(8.0f), loanFeedback.StartsWith("已租借") ? Theme.Green : Theme.Red,
                info.X + 16, info.Y + 56);

            Theme.Text(g, "租借费", Theme.FB(8.2f), Theme.Muted, x + 26, y + 226);
            Rectangle feeMinus = new Rectangle(x + 110, y + 218, 44, 30);
            Rectangle feePlus = new Rectangle(x + 298, y + 218, 44, 30);
            Theme.Button(g, feeMinus, "−", false, Hover("loan-fee-minus"), loanFee > 0.5);
            Theme.Button(g, feePlus, "+", false, Hover("loan-fee-plus"), true);
            AddHit("loan-fee-minus", feeMinus, delegate { loanFee = Math.Max(0.5, Math.Round(loanFee * 0.9 * 10) / 10.0); }, true);
            AddHit("loan-fee-plus", feePlus, delegate { loanFee = Math.Round(loanFee * 1.1 * 10) / 10.0; }, true);
            Theme.Center(g, TextUtil.Money(loanFee), Theme.FB(12f), Theme.Gold, new Rectangle(x + 160, y + 218, 132, 30));

            Theme.Text(g, "工资承担", Theme.FB(8.2f), Theme.Muted, x + 26, y + 270);
            double[] shares = { 0.25, 0.5, 0.75, 1.0 };
            for (int i = 0; i < shares.Length; i++)
            {
                Rectangle pill = new Rectangle(x + 110 + i * 66, y + 262, 58, 28);
                bool active = Math.Abs(loanShare - shares[i]) < 0.01;
                Theme.FillRounded(g, pill, 7, active ? UiColor.Alpha(Theme.Gold, 32) : Theme.Panel2);
                Theme.StrokeRounded(g, pill, 7, active ? Theme.Gold : Theme.LineSoft, 1);
                Theme.Center(g, (int)(shares[i] * 100) + "%", active ? Theme.FB(8.0f) : Theme.F(8.0f), active ? Theme.Gold : Theme.Muted, pill);
                double captured = shares[i];
                AddHit("loan-share-" + i, pill, delegate { loanShare = captured; }, true);
            }

            Theme.Text(g, "买断条款", Theme.FB(8.2f), Theme.Muted, x + 26, y + 314);
            double[] options = { 0, Math.Round(ClubEngine.PlayerValue(loanPlayer) * 1.2 * 10) / 10.0, Math.Round(ClubEngine.PlayerValue(loanPlayer) * 1.5 * 10) / 10.0 };
            string[] optionLabels = { "无", "1.2×身价", "1.5×身价" };
            for (int i = 0; i < options.Length; i++)
            {
                Rectangle pill = new Rectangle(x + 110 + i * 104, y + 306, 96, 28);
                bool active = Math.Abs(loanBuyOption - options[i]) < 0.01;
                Theme.FillRounded(g, pill, 7, active ? UiColor.Alpha(Theme.Blue, 32) : Theme.Panel2);
                Theme.StrokeRounded(g, pill, 7, active ? Theme.Blue : Theme.LineSoft, 1);
                Theme.Center(g, optionLabels[i], active ? Theme.FB(8.0f) : Theme.F(8.0f), active ? Theme.Blue : Theme.Muted, pill);
                double captured = options[i];
                AddHit("loan-option-" + i, pill, delegate { loanBuyOption = captured; }, true);
            }

            Rectangle submit = new Rectangle(x + 26, y + 360, width - 52, 44);
            Theme.Button(g, submit, "向母俱乐部提交租借报价", true, Hover("loan-submit"), true);
            AddHit("loan-submit", submit, SubmitLoan, true);

            if (loanCounterFee > 0)
            {
                Rectangle accept = new Rectangle(x + 26, y + 414, width - 52, 38);
                Theme.Button(g, accept, "接受对方还价 " + TextUtil.Money(loanCounterFee), false, Hover("loan-accept"), true);
                AddHit("loan-accept", accept, AcceptLoanCounter, true);
            }

            Rectangle close = new Rectangle(x + width - 96, y + height - 48, 70, 30);
            Theme.GhostButton(g, close, "取消", Hover("close-loan"));
            AddHit("close-loan", close, delegate { loanPlayer = null; loanFeedback = ""; }, true);
        }

        private void SubmitLoan()
        {
            if (loanPlayer == null) return;
            ClubEngine.LoanOutcome outcome = ClubEngine.MakeLoanOffer(World, App.Save, loanPlayer, loanFee, loanShare, loanBuyOption);
            loanFeedback = outcome.Message;
            if (outcome.Status == "accept")
            {
                App.AutoSave();
                App.ShowToast(outcome.Message);
                App.ShowTransfer("market");
                return;
            }
            if (outcome.Status == "counter")
            {
                loanCounterFee = outcome.Fee;
                loanFee = outcome.Fee;
            }
            App.AutoSave();
            Invalidate();
        }

        private void AcceptLoanCounter()
        {
            if (loanPlayer == null || loanCounterFee <= 0) return;
            loanFee = loanCounterFee;
            loanCounterFee = 0;
            SubmitLoan();
        }

        /* ------------------------------------------------------------------ */
        /* 出售报价                                                            */
        /* ------------------------------------------------------------------ */

        private void OpenSale(string playerId)
        {
            Player player = World.Player(playerId);
            if (player == null) return;
            SaleOffer offer = ClubEngine.CreateSaleOffer(World, App.Save, player);
            if (offer == null)
            {
                App.ShowToast(ClubEngine.TransferWindowOpen(App.Save) ? "没有俱乐部愿意报价" : "转会窗已关闭");
                return;
            }
            offerPlayer = null;
            loanPlayer = null;
            showBudgetAlloc = false;
            saleOffer = offer;
            saleFeedback = "";
            Invalidate();
        }

        private void RenderSaleOverlay(Graphics g)
        {
            Player player = World.Player(saleOffer.PlayerId);
            Team buyer = World.Team(saleOffer.BuyerId);
            Theme.DimScreen(g, new Rectangle(0, 0, Width, Height));
            int width = Math.Min(680, Width - 60);
            int height = 470;
            int x = (Width - width) / 2;
            int y = (Height - height) / 2;
            Rectangle panel = new Rectangle(x, y, width, height);
            Theme.FillRounded(g, panel, 16, Theme.Panel);
            Theme.StrokeRounded(g, panel, 16, Theme.Gold, 1.2f);

            Theme.Text(g, "SALE TALKS · " + (buyer != null ? buyer.Short : "买方"), Theme.FB(8.0f), Theme.Gold, x + 26, y + 22);
            Theme.Text(g, "出售 · " + (player != null ? player.Name : ""), Theme.FB(17f), Theme.Ink, x + 26, y + 44);
            if (player != null)
                Theme.Text(g, player.Position + " · " + player.Age + " 岁 · 能力 " + player.Overall + " · 身价 " + TextUtil.Money(ClubEngine.PlayerValue(player)),
                    Theme.F(8.4f), Theme.Muted, x + 26, y + 88);
            Theme.Text(g, "买方俱乐部已经报价。只有你接受，交易才会完成；你只能要求一次加价。",
                Theme.F(8.0f), Theme.Dim, x + 26, y + 112);

            Rectangle info = new Rectangle(x + 26, y + 142, width - 52, 96);
            Theme.FillRounded(g, info, 9, Theme.Panel2);
            Theme.Text(g, "买方报价", Theme.F(7.4f), Theme.Dim, info.X + 16, info.Y + 12);
            Theme.Text(g, TextUtil.Money(saleOffer.Fee), Theme.FB(18f), Theme.Gold, info.X + 16, info.Y + 30);
            Theme.Text(g, (buyer != null ? buyer.Name : "") + " · 预计能谈到 " + TextUtil.Money(saleOffer.MaxFee) + " 左右",
                Theme.F(7.6f), Theme.Muted, info.X + 240, info.Y + 18);
            Theme.Text(g, saleFeedback, Theme.F(8.2f), saleFeedback.StartsWith("已出售") ? Theme.Green : Theme.Red,
                info.X + 240, info.Y + 46);
            Theme.Text(g, "你的阵容：" + World.Team(App.Save.TeamId).Players.Count + " 人（最少 16 人）",
                Theme.F(7.4f), Theme.Dim, info.X + 16, info.Y + 70);

            Rectangle accept = new Rectangle(x + 26, y + 268, width - 52, 44);
            Theme.Button(g, accept, "接受报价 " + TextUtil.Money(saleOffer.Fee), true, Hover("sale-accept"), !saleOffer.Dead);
            if (!saleOffer.Dead) AddHit("sale-accept", accept, AcceptSaleOffer, true);
            Rectangle counter = new Rectangle(x + 26, y + 322, width - 52, 40);
            Theme.Button(g, counter, "要求加价 10%", false, Hover("sale-counter"), !saleOffer.Dead);
            if (!saleOffer.Dead) AddHit("sale-counter", counter, CounterSaleOffer, true);
            Rectangle close = new Rectangle(x + width - 96, y + height - 44, 70, 30);
            Theme.GhostButton(g, close, "取消", Hover("close-sale"));
            AddHit("close-sale", close, delegate { saleOffer = null; saleFeedback = ""; }, true);
        }

        private void AcceptSaleOffer()
        {
            if (saleOffer == null) return;
            string result = ClubEngine.AcceptSale(World, App.Save, saleOffer);
            saleFeedback = result;
            if (result.StartsWith("已出售"))
            {
                App.AutoSave();
                App.ShowToast(result);
                App.ShowTransfer("contracts");
                return;
            }
            Invalidate();
        }

        private void CounterSaleOffer()
        {
            if (saleOffer == null) return;
            string result = ClubEngine.CounterSale(World, App.Save, saleOffer);
            saleFeedback = result;
            if (result.StartsWith("已出售"))
            {
                App.AutoSave();
                App.ShowToast(result);
                App.ShowTransfer("contracts");
                return;
            }
            Invalidate();
        }

        private void BuyOption(string playerId)
        {
            Player player = World.Player(playerId);
            if (player == null) return;
            string result = ClubEngine.ExerciseBuyOption(World, App.Save, player);
            App.AutoSave();
            App.ShowToast(result);
            Invalidate();
        }

        private void LoanOut(string playerId)
        {
            Player player = World.Player(playerId);
            if (player == null) return;
            string result = ClubEngine.LoanOutPlayer(World, App.Save, player);
            App.AutoSave();
            App.ShowToast(result);
            Invalidate();
        }

        /* ------------------------------------------------------------------ */
        /* 合同                                                                */
        /* ------------------------------------------------------------------ */

        private void RenderContracts(Graphics g, int x, int y, int width, Team team)
        {
            List<Player> players = team.Players.OrderBy(p => ClubEngine.ContractEnd(App.Save, p)).ThenByDescending(p => p.Overall).ToList();
            Rectangle card = new Rectangle(x, y, width, Math.Max(560, players.Count * 36 + 112));
            Theme.Card(g, card, 14);
            Theme.Text(g, "合同管理", Theme.FB(10.5f), Theme.Ink, x + 20, y + 18);
            Theme.Text(g, "合同到期的球员会在赛季结束后离队；续约需要支付签字费。标「真实」的是核验过的现实合同，其余按年龄和地位估算。",
                Theme.F(7.4f), Theme.Dim, x + 20, y + 44);

            int rowY = y + 72;
            Theme.Text(g, "球员", Theme.F(7.0f), Theme.Dim, x + 20, rowY);
            Theme.Text(g, "位置", Theme.F(7.0f), Theme.Dim, x + 250, rowY);
            Theme.Text(g, "能力", Theme.F(7.0f), Theme.Dim, x + 326, rowY);
            Theme.Text(g, "合同", Theme.F(7.0f), Theme.Dim, x + 390, rowY);
            Theme.Text(g, "年薪", Theme.F(7.0f), Theme.Dim, x + 476, rowY);
            Theme.Text(g, "士气", Theme.F(7.0f), Theme.Dim, x + 566, rowY);
            Theme.Text(g, "签字费", Theme.F(7.0f), Theme.Dim, x + 646, rowY);
            Theme.Text(g, "解约金", Theme.F(7.0f), Theme.Dim, x + 740, rowY);
            Theme.Divider(g, x + 18, rowY + 20, x + width - 18);
            rowY += 28;

            foreach (Player player in players)
            {
                int years = ClubEngine.ContractEnd(App.Save, player) - App.Save.Season;
                bool expiring = years <= 1;
                if (expiring) Theme.FillRounded(g, new Rectangle(x + 12, rowY - 3, width - 24, 31), 6, UiColor.Alpha(Theme.Red, 12));
                Theme.Shield(g, new Rectangle(x + 20, rowY + 2, 20, 20), team.PrimaryColor, team.SecondaryColor, team.Short, false);
                Theme.Text(g, TextUtil.Short(player.Name, 10), Theme.FB(8.8f), Theme.Ink, x + 50, rowY + 2);
                Theme.Position(g, new Rectangle(x + 250, rowY + 1, 34, 18), player.Position);
                Theme.Text(g, player.Overall.ToString(), Theme.F(8.4f), Theme.Muted, x + 326, rowY + 3);
                bool realContract = ClubEngine.HasRealContract(player) && ClubEngine.ContractEnd(App.Save, player) == player.Contract;
                Theme.Text(g, ClubEngine.ContractLabel(App.Save, player) + (realContract ? " · 真实" : ""),
                    Theme.FB(8.2f), realContract ? Theme.Green : expiring ? Theme.Red : Theme.Muted, x + 390, rowY + 2);
                Theme.Text(g, TextUtil.Money(ClubEngine.PlayerWage(App.Save, player)), Theme.F(8.0f), Theme.Muted, x + 476, rowY + 3);
                Theme.Text(g, ClubEngine.MoraleFor(App.Save, player).ToString(), Theme.F(8.0f), Theme.Muted, x + 566, rowY + 3);
                Theme.Text(g, TextUtil.Money(Math.Round(ClubEngine.PlayerValue(player) * 0.15 * 10) / 10.0),
                    Theme.F(7.8f), Theme.Gold, x + 646, rowY + 3);
                double clause = ClubEngine.ReleaseClause(App.Save, player);
                Theme.Text(g, clause > 0 ? TextUtil.Money(clause) : "无", Theme.F(7.6f), clause > 0 ? Theme.Muted : Theme.Dim,
                    x + 740, rowY + 3);

                Rectangle loanOut = new Rectangle(x + width - 248, rowY - 1, 62, 24);
                LoanRecord activeLoan = App.Save.Loans.FirstOrDefault(l => l.PlayerId == player.Id && l.LoanTeamId == App.Save.TeamId);
                if (activeLoan != null)
                {
                    // 租入球员只能执行/查看买断，不显示续约和出售。
                    string label = activeLoan.BuyOption > 0 ? "买断" : "租借中";
                    bool canBuy = activeLoan.BuyOption > 0 && App.Save.Budget >= activeLoan.BuyOption;
                    Theme.Button(g, loanOut, label, false, Hover("buy-" + player.Id), canBuy);
                    if (canBuy)
                    {
                        string capturedLoan = player.Id;
                        AddHit("buy-" + player.Id, loanOut, delegate { BuyOption(capturedLoan); });
                    }
                    rowY += 36;
                    continue;
                }
                Rectangle renew = new Rectangle(x + width - 104, rowY - 1, 84, 24);
                Theme.Button(g, renew, "续约", false, Hover("renew-" + player.Id), true);
                Rectangle sell = new Rectangle(x + width - 178, rowY - 1, 64, 24);
                Theme.Button(g, sell, "出售", false, Hover("sell-" + player.Id), true);
                bool canLoanOut = ClubEngine.CanLoan(player) && team.Players.Count > ClubEngine.MinSquad;
                Theme.Button(g, loanOut, "外租", false, Hover("loanout-" + player.Id), canLoanOut);
                string captured = player.Id;
                AddHit("renew-" + player.Id, renew, delegate { OpenRenew(captured); });
                AddHit("sell-" + player.Id, sell, delegate { OpenSale(captured); });
                if (canLoanOut)
                {
                    string capturedLoanOut = player.Id;
                    AddHit("loanout-" + player.Id, loanOut, delegate { LoanOut(capturedLoanOut); });
                }
                rowY += 36;
            }
            ContentHeight = Math.Max(ContentHeight, y + card.Height + 24);
        }

        private void OpenRenew(string playerId)
        {
            Player player = World.Player(playerId);
            if (player == null) return;
            offerPlayer = null;
            loanPlayer = null;
            saleOffer = null;
            showBudgetAlloc = false;
            renewPlayer = player;
            renewWagePercent = 100;
            renewYears = 3;
            renewFeedback = "";
            Invalidate();
        }

        private void RenderRenewOverlay(Graphics g)
        {
            double baseWage = ClubEngine.PlayerWage(App.Save, renewPlayer);
            Theme.DimScreen(g, new Rectangle(0, 0, Width, Height));
            int width = 640;
            int height = 440;
            int x = (Width - width) / 2;
            int y = (Height - height) / 2;
            Rectangle panel = new Rectangle(x, y, width, height);
            Theme.FillRounded(g, panel, 16, Theme.Panel);
            Theme.StrokeRounded(g, panel, 16, Theme.Gold, 1.2f);

            Theme.Text(g, "CONTRACT TALKS", Theme.FB(8.0f), Theme.Gold, x + 26, y + 22);
            Theme.Text(g, "续约 · " + renewPlayer.Name, Theme.FB(17f), Theme.Ink, x + 26, y + 44);
            Theme.Text(g, renewPlayer.Position + " · " + renewPlayer.Age + " 岁 · 能力 " + renewPlayer.Overall +
                " · 当前合同 " + ClubEngine.ContractLabel(App.Save, renewPlayer),
                Theme.F(8.4f), Theme.Muted, x + 26, y + 88);
            Theme.Text(g, "签字费 " + TextUtil.Money(Math.Round(ClubEngine.PlayerValue(renewPlayer) * 0.15 * 10) / 10.0) +
                " · 当前年薪 " + TextUtil.Money(baseWage) + " · 工资帽剩余 " +
                TextUtil.Money(Math.Max(0, App.Save.WageBudget - ClubEngine.WageBill(World.Team(App.Save.TeamId), App.Save))),
                Theme.F(8.0f), Theme.Muted, x + 26, y + 112);

            Rectangle info = new Rectangle(x + 26, y + 140, width - 52, 66);
            Theme.FillRounded(g, info, 9, Theme.Panel2);
            Theme.Text(g, "你的报价：年薪 " + TextUtil.Money(baseWage * renewWagePercent / 100.0) + " · 合同 " + renewYears + " 年",
                Theme.FB(9.0f), Theme.Ink, info.X + 16, info.Y + 12);
            Theme.Text(g, renewFeedback, Theme.F(8.2f), renewFeedback.Contains("签字费") ? Theme.Green : Theme.Red,
                info.X + 16, info.Y + 38);

            Theme.Text(g, "年薪", Theme.FB(8.2f), Theme.Muted, x + 26, y + 226);
            int[] percents = { 90, 100, 110 };
            for (int i = 0; i < percents.Length; i++)
            {
                Rectangle pill = new Rectangle(x + 90 + i * 86, y + 218, 78, 28);
                bool active = renewWagePercent == percents[i];
                Theme.FillRounded(g, pill, 7, active ? UiColor.Alpha(Theme.Gold, 32) : Theme.Panel2);
                Theme.StrokeRounded(g, pill, 7, active ? Theme.Gold : Theme.LineSoft, 1);
                Theme.Center(g, percents[i] + "%", active ? Theme.FB(8.0f) : Theme.F(8.0f), active ? Theme.Gold : Theme.Muted, pill);
                int captured = percents[i];
                AddHit("renew-wage-" + captured, pill, delegate { renewWagePercent = captured; }, true);
            }

            Theme.Text(g, "合同年限", Theme.FB(8.2f), Theme.Muted, x + 26, y + 270);
            int[] years = { 2, 3, 4 };
            for (int i = 0; i < years.Length; i++)
            {
                Rectangle pill = new Rectangle(x + 110 + i * 82, y + 262, 72, 28);
                bool active = renewYears == years[i];
                Theme.FillRounded(g, pill, 7, active ? UiColor.Alpha(Theme.Blue, 32) : Theme.Panel2);
                Theme.StrokeRounded(g, pill, 7, active ? Theme.Blue : Theme.LineSoft, 1);
                Theme.Center(g, years[i] + " 年", active ? Theme.FB(8.0f) : Theme.F(8.0f), active ? Theme.Blue : Theme.Muted, pill);
                int captured = years[i];
                AddHit("renew-years-" + captured, pill, delegate { renewYears = captured; }, true);
            }

            Rectangle submit = new Rectangle(x + 26, y + 316, width - 52, 42);
            Theme.Button(g, submit, "提交续约合同", true, Hover("renew-submit"), true);
            AddHit("renew-submit", submit, SubmitRenew, true);
            Rectangle close = new Rectangle(x + width - 96, y + height - 46, 70, 30);
            Theme.GhostButton(g, close, "取消", Hover("close-renew"));
            AddHit("close-renew", close, delegate { renewPlayer = null; renewFeedback = ""; }, true);
        }

        private void SubmitRenew()
        {
            if (renewPlayer == null) return;
            double baseWage = ClubEngine.PlayerWage(App.Save, renewPlayer);
            double wageOffer = Math.Round(baseWage * renewWagePercent / 100.0 * 10) / 10.0;
            string result = ClubEngine.RenewContract(World, App.Save, renewPlayer, wageOffer, renewYears);
            renewFeedback = result;
            if (result.Contains("续约"))
            {
                App.AutoSave();
                App.ShowToast(result);
                App.ShowTransfer("contracts");
                return;
            }
            App.AutoSave();
            Invalidate();
        }

        /* ------------------------------------------------------------------ */
        /* 自由球员 / 记录                                                     */
        /* ------------------------------------------------------------------ */

        private void RenderFreeAgents(Graphics g, int x, int y, int width, Team team)
        {
            List<Player> agents = App.Save.FreeAgents.OrderByDescending(p => p.Overall).ToList();
            Rectangle card = new Rectangle(x, y, width, Math.Max(420, agents.Count * 42 + 110));
            Theme.Card(g, card, 14);
            Theme.Text(g, "自由球员市场", Theme.FB(10.5f), Theme.Ink, x + 20, y + 18);
            Theme.Text(g, "免转会费，只占工资空间。签下后合同 3 年。", Theme.F(7.4f), Theme.Dim, x + 20, y + 44);

            if (agents.Count == 0)
            {
                Theme.Text(g, "目前没有自由球员。赛季结束后会有合同到期的球员进入市场。", Theme.F(8.6f), Theme.Dim, x + 20, y + 84);
                return;
            }
            int rowY = y + 76;
            foreach (Player player in agents)
            {
                Theme.Position(g, new Rectangle(x + 20, rowY, 34, 20), player.Position);
                Theme.Text(g, TextUtil.Short(player.Name, 12), Theme.FB(9.0f), Theme.Ink, x + 64, rowY + 1);
                Theme.Text(g, player.Age + " 岁 · 能力 " + player.Overall + " · " + TextUtil.Money(ClubEngine.PlayerWage(player)) + "/年",
                    Theme.F(7.6f), Theme.Muted, x + 64, rowY + 20);
                Rectangle sign = new Rectangle(x + width - 96, rowY + 4, 72, 26);
                Theme.Button(g, sign, "签下", true, Hover("free-" + player.Id), true);
                string captured = player.Id;
                AddHit("free-" + player.Id, sign, delegate { SignFree(captured); });
                rowY += 42;
            }
            ContentHeight = Math.Max(ContentHeight, y + card.Height + 20);
        }

        private void SignFree(string playerId)
        {
            Player player = App.Save.FreeAgents.FirstOrDefault(p => p.Id == playerId);
            if (player == null) return;
            string result = ClubEngine.SignFreeAgent(World, App.Save, player);
            App.AutoSave();
            App.ShowToast(result);
            Invalidate();
        }

        private void RenderHistory(Graphics g, int x, int y, int width)
        {
            Rectangle card = new Rectangle(x, y, width, Math.Max(420, App.Save.TransferLog.Count * 34 + 100));
            Theme.Card(g, card, 14);
            Theme.Text(g, "最近转会", Theme.FB(10.5f), Theme.Ink, x + 20, y + 18);
            Theme.Text(g, "你的买卖和其他俱乐部之间的交易都会记录在这里。", Theme.F(7.4f), Theme.Dim, x + 20, y + 44);
            int rowY = y + 76;
            if (App.Save.TransferLog.Count == 0)
                Theme.Text(g, "还没有转会记录。", Theme.F(8.6f), Theme.Dim, x + 20, rowY);
            foreach (TransferRecord record in App.Save.TransferLog)
            {
                string kindLabel = record.Kind == "ai" ? "AI" : record.Incoming ? "买入" : "卖出";
                Color kindColor = record.Kind == "ai" ? Theme.Blue : record.Incoming ? Theme.Green : Theme.Gold;
                Theme.Badge(g, new Rectangle(x + 20, rowY, 48, 18), kindLabel, kindColor, true);
                Theme.Text(g, record.PlayerName, Theme.FB(8.8f), Theme.Ink, x + 82, rowY);
                Theme.Text(g, record.Club, Theme.F(7.6f), Theme.Muted, x + 260, rowY + 1);
                Theme.Right(g, (record.Incoming ? "-" : "+") + TextUtil.Money(record.Fee), Theme.FB(8.4f),
                    record.Incoming ? Theme.Red : Theme.Green, new Rectangle(x + width - 170, rowY - 2, 130, 20));
                rowY += 34;
            }
            ContentHeight = Math.Max(ContentHeight, y + card.Height + 20);
        }
    }
}
