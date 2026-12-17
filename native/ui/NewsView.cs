using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace FiveLeagues
{
    /// <summary>
    /// AI 新闻中心：按类别筛选、头条卡片、全文阅读、赛后声音和球迷评论区。
    /// 所有内容都由 Newsroom 在比赛结束后从比赛事件与本地语料生成。
    /// </summary>
    public class NewsView : AppView
    {
        private const int Pad = 30;
        private const int HeroHeight = 232;
        private const int CardHeight = 126;

        private string selectedId = "";
        private string filter = "all";
        private int visibleCount = 24;

        private static readonly string[] FilterKeys = { "all", "mine", "report", "fan", "column", "press", "roundup", "drama" };
        private static readonly string[] FilterLabels = { "全部", "我的球队", "战报", "球迷", "评论", "发布会", "综述", "动态" };

        public override string Title { get { return "新闻"; } }
        public override string NavKey { get { return "news"; } }

        public NewsView(MainForm app) : base(app) { }

        protected override void Render(Graphics g)
        {
            if (!string.IsNullOrEmpty(selectedId))
            {
                RenderDetail(g);
                return;
            }
            RenderList(g);
        }

        /* ------------------------------------------------------------------ */
        /* 列表                                                                */
        /* ------------------------------------------------------------------ */

        private void RenderList(Graphics g)
        {
            int W = Width;
            League league = World.LeagueById[App.Save.LeagueId];
            Theme.Text(g, "AI NEWSROOM · " + league.Short + " · " + App.Save.Season + "/" + (App.Save.Season + 1),
                Theme.FB(8.2f), Theme.Gold, Pad, 16);
            Theme.Text(g, "新闻中心", Theme.FB(23f), Theme.Ink, Pad, 38);
            Theme.Text(g, "全联赛每场比赛后自动生成战报、评论员专栏、球迷看台与赛后发布会。",
                Theme.F(9.0f), Theme.Muted, Pad, 94);
            Theme.Text(g, "本地 AI 新闻室 · " + Newsroom.CorpusSummary,
                Theme.F(7.4f), Theme.Dim, Pad, 124);

            List<NewsArticle> articles = App.Save.NewsArticles.Where(a => a != null).ToList();
            int unread = articles.Count(a => !a.Read);
            Rectangle readAll = new Rectangle(W - Pad - 118, 116, 118, 32);
            Theme.Button(g, readAll, unread > 0 ? "全部已读" : "已全部读完", false, Hover("news-readall"), unread > 0);
            if (unread > 0)
            {
                AddHit("news-readall", readAll, delegate
                {
                    Newsroom.MarkAllRead(App.Save);
                    App.AutoSave();
                    Invalidate();
                });
                Theme.Right(g, unread + " 未读", Theme.F(7.6f), Theme.Gold,
                    new Rectangle(readAll.X - 104, readAll.Y + 8, 98, 18));
            }

            int tabGap = 8;
            int tabWidth = Math.Max(68, (W - Pad * 2 - tabGap * (FilterKeys.Length - 1)) / FilterKeys.Length);
            int tabY = 150;
            for (int i = 0; i < FilterKeys.Length; i++)
            {
                string key = FilterKeys[i];
                string label = FilterLabels[i];
                int count = Filter(articles, key).Count;
                Rectangle tab = new Rectangle(Pad + i * (tabWidth + tabGap), tabY, tabWidth, 34);
                bool active = filter == key;
                bool hover = Hover("news-tab-" + key);
                Theme.FillRounded(g, tab, 9, active ? UiColor.Alpha(Theme.Gold, 30) : (hover ? Theme.Panel3 : Theme.Panel2));
                Theme.StrokeRounded(g, tab, 9, active ? Theme.Gold : (hover ? Theme.Line : Theme.LineSoft), active ? 1.4f : 1f);
                Theme.Text(g, label, active ? Theme.FB(7.8f) : Theme.F(7.8f), active ? Theme.Ink : Theme.Muted,
                    tab.X + 10, tab.Y + 6);
                Theme.Text(g, count.ToString(), Theme.F(6.8f), active ? Theme.Gold : Theme.Dim, tab.X + 10, tab.Y + 20);

                string captured = key;
                AddHit("news-tab-" + key, tab, delegate
                {
                    filter = captured;
                    visibleCount = 24;
                    ScrollY = 0;
                    selectedId = "";
                    Invalidate();
                });
            }

            List<NewsArticle> shown = Filter(articles, filter);
            if (shown.Count == 0)
            {
                Rectangle empty = new Rectangle(Pad, 210, W - Pad * 2, 170);
                Theme.Card(g, empty, 14);
                Theme.Text(g, filter == "mine" ? "我的球队还没有新闻" : "这个栏目还没有新闻",
                    Theme.FB(16f), Theme.Muted, Pad + 24, 246);
                Theme.Text(g, "踢完一场比赛后，AI 新闻室会自动把稿件送到这里。",
                    Theme.F(9f), Theme.Dim, Pad + 24, 282);
                ContentHeight = Math.Max(Height, 430);
                return;
            }

            int heroY = 202;
            NewsArticle top = shown.FirstOrDefault(IsAiGenerated) ?? shown[0];
            DrawHero(g, top, new Rectangle(Pad, heroY, W - Pad * 2, HeroHeight));

            List<NewsArticle> feed = shown.Where(a => !object.ReferenceEquals(a, top)).Take(visibleCount).ToList();
            int feedY = heroY + HeroHeight + 26;
            int gap = 14;
            int colWidth = (W - Pad * 2 - gap) / 2;
            for (int i = 0; i < feed.Count; i++)
            {
                int col = i % 2;
                int row = i / 2;
                Rectangle card = new Rectangle(Pad + col * (colWidth + gap), feedY + row * (CardHeight + gap), colWidth, CardHeight);
                DrawCard(g, feed[i], card);
            }

            int y = feedY + ((feed.Count + 1) / 2) * (CardHeight + gap);
            if (shown.Count > 1 + visibleCount)
            {
                Rectangle more = new Rectangle((W - 180) / 2, y + 4, 180, 38);
                Theme.Button(g, more, "加载更多稿件", false, Hover("news-more"), true);
                AddHit("news-more", more, delegate
                {
                    visibleCount += 24;
                    Invalidate();
                });
                y += 58;
            }

            Theme.Text(g, "以上内容由游戏内本地语料生成，属于虚构报道；请勿当作现实足球新闻。",
                Theme.F(7.2f), Theme.Dim, Pad, y + 12);
            ContentHeight = Math.Max(Height, y + 54);
        }

        private void DrawHero(Graphics g, NewsArticle article, Rectangle card)
        {
            bool hover = Hover("news-open-" + article.Id);
            Theme.Card(g, card, hover ? Theme.Panel2 : Theme.Panel, hover ? Theme.Gold : Theme.LineSoft);
            Theme.Text(g, article.Source + " · " + CategoryLabel(article.Category) + " · 第 " + article.Round + " 轮",
                Theme.FB(7.6f), ToneColor(article.Tone), card.X + 24, card.Y + 16);
            string badge = IsAiGenerated(article) ? "AI 头条" : "动态";
            Rectangle badgeRect = new Rectangle(card.Right - 96, card.Y + 12, 76, 22);
            Theme.FillRounded(g, badgeRect, 11, UiColor.Alpha(Theme.Gold, 26));
            Theme.Center(g, badge, Theme.FB(6.8f), Theme.Gold, badgeRect);
            if (!article.Read)
            {
                Theme.FillRounded(g, new Rectangle(card.Right - 116, card.Y + 20, 7, 7), 4, Theme.Red);
            }

            Theme.Text(g, TextUtil.Short(article.Title, 46), Theme.FB(17f), Theme.Ink, card.X + 24, card.Y + 44);
            int bodyY = card.Y + 88;
            if (!string.IsNullOrEmpty(article.Deck))
            {
                Theme.Text(g, article.Deck, Theme.F(8.6f), Theme.Gold, card.X + 24, card.Y + 88);
                bodyY = card.Y + 124;
            }
            string body = TextUtil.Short(article.Body, 78);
            Theme.Text(g, body, Theme.F(8.8f), Theme.Muted, card.X + 24, bodyY);
            string meta = "阅读全文";
            if (article.Comments != null && article.Comments.Count > 0)
                meta += "　·　" + article.Comments.Count + " 条球迷热议";
            if (article.Quotes != null && article.Quotes.Count > 0)
                meta += "　·　" + article.Quotes.Count + " 条赛后声音";
            Theme.Text(g, meta, Theme.F(7.4f), Theme.Dim, card.X + 24, card.Bottom - 26);

            string id = article.Id;
            AddHit("news-open-" + id, card, delegate { OpenArticle(id); });
        }

        private void DrawCard(Graphics g, NewsArticle article, Rectangle card)
        {
            bool hover = Hover("news-open-" + article.Id);
            Theme.Card(g, card, hover ? Theme.Panel2 : Theme.Panel, hover ? Theme.Gold : Theme.LineSoft);
            Theme.Text(g, article.Source + " · " + CategoryLabel(article.Category) + " · 第 " + article.Round + " 轮",
                Theme.F(6.9f), ToneColor(article.Tone), card.X + 16, card.Y + 12);
            if (!article.Read)
                Theme.FillRounded(g, new Rectangle(card.Right - 20, card.Y + 18, 6, 6), 3, Theme.Red);
            Theme.Text(g, TextUtil.Short(article.Title, 38), Theme.FB(9.6f), Theme.Ink, card.X + 16, card.Y + 32);
            string summary = !string.IsNullOrEmpty(article.Deck) ? article.Deck : TextUtil.Short(article.Body, 56);
            Theme.Text(g, TextUtil.Short(summary, 60), Theme.F(7.5f), Theme.Muted, card.X + 16, card.Y + 56);
            string bottom = "";
            if (article.Comments != null && article.Comments.Count > 0)
                bottom = article.Comments.Count + " 条评论";
            if (article.Quotes != null && article.Quotes.Count > 0)
                bottom += (bottom.Length > 0 ? " · " : "") + article.Quotes.Count + " 条声音";
            if (bottom.Length > 0) Theme.Text(g, bottom, Theme.F(6.8f), Theme.Dim, card.X + 16, card.Bottom - 24);

            string id = article.Id;
            AddHit("news-open-" + id, card, delegate { OpenArticle(id); });
        }

        /* ------------------------------------------------------------------ */
        /* 详情                                                                */
        /* ------------------------------------------------------------------ */

        private void RenderDetail(Graphics g)
        {
            NewsArticle article = FindArticle(selectedId);
            if (article == null)
            {
                selectedId = "";
                RenderList(g);
                return;
            }

            int W = Width;
            int width = Math.Min(930, W - Pad * 2);
            int x = (W - width) / 2;
            Rectangle back = new Rectangle(Pad, 18, 148, 34);
            Theme.Button(g, back, "← 返回新闻中心", false, Hover("news-back"), true);
            AddHit("news-back", back, delegate
            {
                selectedId = "";
                ScrollY = 0;
                Invalidate();
            });
            Theme.Text(g, "AI NEWSROOM / 报道详情", Theme.F(7.2f), Theme.Dim, W - Pad - 180, 27);

            float y = 72;
            y += Paragraph(g, article.Source + " · " + CategoryLabel(article.Category) + " · " +
                (string.IsNullOrEmpty(article.Competition) ? "" : article.Competition + " · ") +
                "第 " + article.Round + " 轮" + (string.IsNullOrEmpty(article.Date) ? "" : " · " + article.Date),
                Theme.FB(8.0f), ToneColor(article.Tone), x, y, width);
            y += 12;

            y += Paragraph(g, article.Title, Theme.FB(21f), Theme.Ink, x, y, width);
            y += 8;
            if (!string.IsNullOrEmpty(article.Deck))
            {
                y += Paragraph(g, article.Deck, Theme.F(9.4f), Theme.Gold, x, y, width);
                y += 8;
            }
            if (!string.IsNullOrEmpty(article.Byline))
                y += Paragraph(g, article.Byline + " · 本地语料生成", Theme.F(7.4f), Theme.Dim, x, y, width);
            y += 10;
            Divider(g, x, (int)y, x + width);
            y += 20;

            List<string> paragraphs = article.Paragraphs;
            if (paragraphs == null || paragraphs.Count == 0)
                paragraphs = string.IsNullOrEmpty(article.Body) ? new List<string>() : new List<string> { article.Body };
            foreach (string paragraph in paragraphs)
            {
                if (string.IsNullOrEmpty(paragraph)) continue;
                y += Paragraph(g, paragraph, Theme.F(9.8f), Theme.Ink, x, y, width);
                y += 12;
            }

            if (article.Quotes != null && article.Quotes.Count > 0)
            {
                y += 10;
                y += Paragraph(g, "赛后声音", Theme.FB(13f), Theme.Ink, x, y, width);
                y += 26;
                foreach (NewsQuote quote in article.Quotes)
                {
                    if (quote == null) continue;
                    float textHeight = Measure(g, quote.Text, Theme.F(9.0f), width - 58);
                    int quoteHeight = 56 + (int)Math.Ceiling(textHeight);
                    Rectangle quoteCard = new Rectangle(x, (int)y, width, quoteHeight);
                    Theme.Card(g, quoteCard, Theme.Panel, Theme.LineSoft);
                    Theme.FillRounded(g, new Rectangle(quoteCard.X + 16, quoteCard.Y + 18, 3, quoteCard.Height - 36), 2, Theme.Gold);
                    Theme.Text(g, quote.Speaker, Theme.FB(8.2f), Theme.Ink, quoteCard.X + 34, quoteCard.Y + 12);
                    Theme.Text(g, quote.Role, Theme.F(6.8f), Theme.Dim,
                        new Rectangle(quoteCard.X + 34 + 110, quoteCard.Y + 14, 240, 18));
                    Paragraph(g, quote.Text, Theme.F(9.0f), Theme.Muted, quoteCard.X + 34, quoteCard.Y + 34, width - 54);
                    y += quoteHeight + 12;
                }
            }

            if (article.Comments != null && article.Comments.Count > 0)
            {
                y += 6;
                y += Paragraph(g, "球迷热议 · " + article.Comments.Count + " 条", Theme.FB(13f), Theme.Ink, x, y, width);
                y += 28;
                foreach (NewsComment comment in article.Comments)
                {
                    if (comment == null) continue;
                    float textHeight = Measure(g, comment.Text, Theme.F(8.9f), width - 86);
                    int commentHeight = 44 + (int)Math.Ceiling(textHeight) + 12;
                    Rectangle commentCard = new Rectangle(x, (int)y, width, commentHeight);
                    Theme.Card(g, commentCard, Theme.Panel, Theme.LineSoft);
                    Rectangle avatar = new Rectangle(commentCard.X + 16, commentCard.Y + 14, 30, 30);
                    Theme.FillRounded(g, avatar, 15, UiColor.Alpha(Theme.Blue, 80));
                    string initial = string.IsNullOrEmpty(comment.Author) ? "球" : comment.Author.Substring(0, 1);
                    Theme.Center(g, initial, Theme.FB(9.0f), Theme.Ink, avatar);
                    Theme.Text(g, comment.Author, Theme.FB(8.4f), Theme.Ink, commentCard.X + 56, commentCard.Y + 10);
                    string handle = string.IsNullOrEmpty(comment.Handle) ? "" : "  " + comment.Handle;
                    string badgeText = string.IsNullOrEmpty(comment.Badge) ? "" : "  ·  " + comment.Badge;
                    Theme.Text(g, handle + badgeText, Theme.F(6.8f), Theme.Dim, commentCard.X + 56, commentCard.Y + 26);
                    Theme.Right(g, "♡ " + comment.Likes, Theme.F(7.0f), Theme.Dim,
                        new Rectangle(commentCard.Right - 96, commentCard.Y + 12, 80, 18));
                    Paragraph(g, comment.Text, Theme.F(8.9f), Theme.Muted, commentCard.X + 56, commentCard.Y + 44, width - 82);
                    y += commentHeight + 10;
                }
            }

            y += 12;
            Divider(g, x, (int)y, x + width);
            y += 16;
            y += Paragraph(g, "AI 生成说明：本稿由游戏内本地语料、比赛事件、技术统计与积分榜生成，" +
                "人物发言与评论均为游戏内虚构，不代表现实中的俱乐部、球员、教练或媒体。",
                Theme.F(7.2f), Theme.Dim, x, y, width);
            ContentHeight = Math.Max(Height, (int)y + 50);
        }

        /* ------------------------------------------------------------------ */
        /* 交互与工具                                                          */
        /* ------------------------------------------------------------------ */

        private void OpenArticle(string id)
        {
            NewsArticle article = FindArticle(id);
            if (article == null) return;
            selectedId = article.Id;
            if (!article.Read)
            {
                article.Read = true;
                App.AutoSave();
            }
            ScrollY = 0;
            Invalidate();
        }

        private NewsArticle FindArticle(string id)
        {
            if (App.Save.NewsArticles == null) return null;
            return App.Save.NewsArticles.FirstOrDefault(a => a != null && a.Id == id);
        }

        private List<NewsArticle> Filter(List<NewsArticle> articles, string key)
        {
            string teamId = App.Save.TeamId;
            if (key == "mine")
                return articles.Where(a => a.HomeId == teamId || a.AwayId == teamId || a.ClubId == teamId ||
                    a.OpponentId == teamId).ToList();
            if (key == "report") return articles.Where(a => a.Category == "比赛").ToList();
            if (key == "fan") return articles.Where(a => a.Category == "球迷").ToList();
            if (key == "column") return articles.Where(a => a.Category == "评论").ToList();
            if (key == "press") return articles.Where(a => a.Category == "发布会").ToList();
            if (key == "roundup") return articles.Where(a => a.Category == "综述").ToList();
            if (key == "drama") return articles.Where(a => !IsAiGenerated(a)).ToList();
            return articles;
        }

        private bool IsAiGenerated(NewsArticle article)
        {
            if (article == null) return false;
            string category = article.Category ?? "";
            return category == "比赛" || category == "球迷" || category == "评论" ||
                category == "发布会" || category == "综述";
        }

        private string CategoryLabel(string category)
        {
            if (category == "比赛") return "战报";
            if (category == "球迷") return "球迷看台";
            if (category == "评论") return "评论专栏";
            if (category == "发布会") return "赛后发布会";
            if (category == "综述") return "本轮综述";
            if (category == "更衣室") return "更衣室动态";
            if (category == "转会") return "转会动态";
            return string.IsNullOrEmpty(category) ? "新闻" : category;
        }

        private Color ToneColor(string tone)
        {
            if (tone == "win") return Theme.Green;
            if (tone == "loss") return Theme.Red;
            if (tone == "draw") return Theme.Gold;
            return Theme.Blue;
        }

        private void Divider(Graphics g, int x, int y, int right)
        {
            Theme.Divider(g, x, y, right);
        }

        private float Measure(Graphics g, string text, Font font, float width)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            using (StringFormat format = new StringFormat())
            {
                format.Trimming = StringTrimming.None;
                SizeF size = g.MeasureString(text, font, new SizeF(Math.Max(20, width), 100000f), format);
                return size.Height;
            }
        }

        private float Paragraph(Graphics g, string text, Font font, Color color, float x, float y, float width)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            using (SolidBrush brush = new SolidBrush(color))
            using (StringFormat format = new StringFormat())
            {
                format.Trimming = StringTrimming.None;
                SizeF size = g.MeasureString(text, font, new SizeF(Math.Max(20, width), 100000f), format);
                g.DrawString(text, font, brush, new RectangleF(x, y, width, size.Height + 3), format);
                return size.Height;
            }
        }

        /* ------------------------------------------------------------------ */
        /* 自测辅助                                                            */
        /* ------------------------------------------------------------------ */

        public string OpenFirstForTest()
        {
            List<NewsArticle> articles = App.Save.NewsArticles.Where(a => a != null).ToList();
            if (articles.Count == 0) return "";
            NewsArticle first = articles[0];
            OpenArticle(first.Id);
            return first.Id;
        }

        /// <summary>自测用：打开一篇同时包含引语和球迷评论的战报，方便截到完整详情。</summary>
        public string OpenRichestForTest()
        {
            string teamId = App.Save.TeamId;
            List<NewsArticle> articles = App.Save.NewsArticles
                .Where(a => a != null && a.Category == "比赛" && a.Comments != null && a.Comments.Count > 0 &&
                    a.Quotes != null && a.Quotes.Count > 0)
                .OrderByDescending(a => (a.HomeId == teamId || a.AwayId == teamId) ? 100 : 0)
                .ThenByDescending(a => (a.Comments != null ? a.Comments.Count : 0) + (a.Quotes != null ? a.Quotes.Count : 0))
                .ToList();
            NewsArticle best = articles.FirstOrDefault();
            if (best == null) return OpenFirstForTest();
            OpenArticle(best.Id);
            return best.Id;
        }

        public void BackForTest()
        {
            selectedId = "";
            ScrollY = 0;
            Invalidate();
        }

        public int VisibleArticleCountForTest()
        {
            return App.Save.NewsArticles.Count(a => a != null);
        }
    }
}
