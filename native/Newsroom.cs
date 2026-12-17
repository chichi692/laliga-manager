using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace FiveLeagues
{
    /// <summary>新闻语料库：媒体画像、虚构评论员、俱乐部档案和原创句式。</summary>
    public class NewsCorpus
    {
        public int Version;
        public string GeneratedBy;
        public string Description;
        public List<MediaOutlet> Outlets = new List<MediaOutlet>();
        public List<PunditProfile> Pundits = new List<PunditProfile>();
        public List<ClubLore> Clubs = new List<ClubLore>();
        public List<RivalryLore> Rivalries = new List<RivalryLore>();
        public List<string> FanNames = new List<string>();
        public List<string> FanHandles = new List<string>();
        public Dictionary<string, string[]> Banks = new Dictionary<string, string[]>();
    }

    public class MediaOutlet
    {
        public string LeagueId;
        public string Name;
        public string Type;
        public string Style;
    }

    public class PunditProfile
    {
        public string LeagueId;
        public string Name;
        public string Former;
        public string Style;
        public string Catchphrase;
    }

    public class ClubLore
    {
        public string Id;
        public string Name;
        public string Short;
        public string Nickname;
        public string City;
        public string Stadium;
        public string LeagueId;
    }

    public class RivalryLore
    {
        public string A;
        public string B;
        public string Name;
        public int Level;
        public string Reason;
    }

    /// <summary>
    /// 本地 AI 新闻室。完全离线运行：用比赛事件、技术统计、积分榜和语料库生成
    /// 战报、评论员专栏、球迷看台和赛后发布会。生成是确定性的，同一场比赛不会
    /// 因为重开游戏而出现完全不同的稿件。
    /// </summary>
    public static class Newsroom
    {
        private const int MaxArticles = 600;
        private const string CorpusResource = "news_corpus.json";

        private static NewsCorpus corpus;
        private static Dictionary<string, ClubLore> clubsById = new Dictionary<string, ClubLore>();
        private static Dictionary<string, List<MediaOutlet>> outletsByLeague = new Dictionary<string, List<MediaOutlet>>();
        private static Dictionary<string, List<PunditProfile>> punditsByLeague = new Dictionary<string, List<PunditProfile>>();
        private static Dictionary<string, RivalryLore> rivalriesByPair = new Dictionary<string, RivalryLore>();
        private static List<MediaOutlet> allOutlets = new List<MediaOutlet>();
        private static List<PunditProfile> allPundits = new List<PunditProfile>();

        private static readonly HashSet<string> KnownTokens = new HashSet<string>(new string[]
        {
            "as", "away", "biggest_score", "biggest_win", "bottom_team", "cards_away", "cards_home",
            "competition", "decided_by", "derby_name", "draw_count", "draw_dominant", "draw_other",
            "draw_shots_against", "draw_shots_for", "draw_xg_against", "draw_xg_for",
            "games", "goal_minute", "goals", "hero", "home", "hs",
            "league", "loser", "loser_rank", "loser_score", "margin", "matchup", "on_target_away",
            "on_target_diff", "on_target_home", "on_target_loser", "opp_score", "opponent", "poss_away",
            "poss_home", "poss_loser", "poss_winner", "pundit", "red_minute", "red_player", "red_team",
            "round", "score", "shots_away", "shots_home", "shots_loser", "shots_winner", "team",
            "team_score", "top_gap", "top_team", "total_goals", "upset", "venue", "weather", "winner",
            "winner_count", "winner_rank", "winner_score", "xg_away", "xg_home", "xg_loser",
            "xg_total", "xg_winner"
        });

        private static readonly Regex TokenPattern = new Regex(@"\{([a-zA-Z0-9_]+)\}", RegexOptions.Compiled);

        public static NewsCorpus Corpus
        {
            get
            {
                if (corpus == null) LoadCorpus();
                return corpus;
            }
        }

        public static int TemplateCount
        {
            get
            {
                NewsCorpus data = Corpus;
                int count = 0;
                foreach (string[] list in data.Banks.Values)
                    if (list != null) count += list.Length;
                return count;
            }
        }

        public static string CorpusSummary
        {
            get
            {
                NewsCorpus data = Corpus;
                return data.Clubs.Count + " 家俱乐部 · " + data.Outlets.Count + " 家媒体 · " +
                    data.Pundits.Count + " 位评论员 · " + TemplateCount + " 条句式";
            }
        }

        private static void LoadCorpus()
        {
            string json = null;
            Assembly assembly = Assembly.GetExecutingAssembly();
            using (Stream stream = assembly.GetManifestResourceStream(CorpusResource))
            {
                if (stream != null)
                {
                    using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                        json = reader.ReadToEnd();
                }
            }

            if (string.IsNullOrEmpty(json))
            {
                string[] candidates = new string[]
                {
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "news_corpus.json"),
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "data", "news_corpus.json"),
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "native", "data", "news_corpus.json")
                };
                foreach (string candidate in candidates)
                {
                    if (File.Exists(candidate))
                    {
                        json = File.ReadAllText(candidate, Encoding.UTF8);
                        break;
                    }
                }
            }

            if (string.IsNullOrEmpty(json))
                throw new InvalidOperationException("缺少内置新闻语料 news_corpus.json");

            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            NewsCorpus loaded = serializer.Deserialize<NewsCorpus>(json);
            if (loaded == null || loaded.Banks == null || loaded.Banks.Count == 0)
                throw new InvalidOperationException("新闻语料损坏");

            if (loaded.Outlets == null) loaded.Outlets = new List<MediaOutlet>();
            if (loaded.Pundits == null) loaded.Pundits = new List<PunditProfile>();
            if (loaded.Clubs == null) loaded.Clubs = new List<ClubLore>();
            if (loaded.Rivalries == null) loaded.Rivalries = new List<RivalryLore>();
            if (loaded.FanNames == null) loaded.FanNames = new List<string>();
            if (loaded.FanHandles == null) loaded.FanHandles = new List<string>();
            corpus = loaded;

            clubsById.Clear();
            outletsByLeague.Clear();
            punditsByLeague.Clear();
            rivalriesByPair.Clear();
            allOutlets = new List<MediaOutlet>(corpus.Outlets);
            allPundits = new List<PunditProfile>(corpus.Pundits);

            foreach (ClubLore club in corpus.Clubs)
                if (!string.IsNullOrEmpty(club.Id)) clubsById[club.Id] = club;
            foreach (MediaOutlet outlet in corpus.Outlets)
            {
                if (string.IsNullOrEmpty(outlet.LeagueId)) continue;
                if (!outletsByLeague.ContainsKey(outlet.LeagueId))
                    outletsByLeague[outlet.LeagueId] = new List<MediaOutlet>();
                outletsByLeague[outlet.LeagueId].Add(outlet);
            }
            foreach (PunditProfile pundit in corpus.Pundits)
            {
                if (string.IsNullOrEmpty(pundit.LeagueId)) continue;
                if (!punditsByLeague.ContainsKey(pundit.LeagueId))
                    punditsByLeague[pundit.LeagueId] = new List<PunditProfile>();
                punditsByLeague[pundit.LeagueId].Add(pundit);
            }
            foreach (RivalryLore rivalry in corpus.Rivalries)
            {
                if (string.IsNullOrEmpty(rivalry.A) || string.IsNullOrEmpty(rivalry.B)) continue;
                rivalriesByPair[PairKey(rivalry.A, rivalry.B)] = rivalry;
            }
        }

        private static string PairKey(string a, string b)
        {
            return string.CompareOrdinal(a, b) <= 0 ? a + "|" + b : b + "|" + a;
        }

        /// <summary>自测用：验证语料完整、所有占位符都有生成器支持。</summary>
        public static string SelfCheck()
        {
            NewsCorpus data = Corpus;
            if (data.Outlets.Count < 30) throw new Exception("新闻语料媒体数量不足");
            if (data.Pundits.Count < 20) throw new Exception("新闻语料评论员数量不足");
            if (data.Clubs.Count != 96) throw new Exception("新闻语料俱乐部档案不完整：" + data.Clubs.Count);
            if (data.FanNames.Count < 30 || data.FanHandles.Count < 30) throw new Exception("新闻语料球迷账号不足");
            if (data.Banks.Count < 100) throw new Exception("新闻语气句式库不足");
            foreach (KeyValuePair<string, string[]> bank in data.Banks)
            {
                if (bank.Value == null || bank.Value.Length == 0)
                    throw new Exception("空语料组：" + bank.Key);
                foreach (string template in bank.Value)
                {
                    foreach (Match match in TokenPattern.Matches(template))
                    {
                        if (!KnownTokens.Contains(match.Groups[1].Value))
                            throw new Exception("未知占位符 " + match.Groups[1].Value + "，来自 " + bank.Key);
                    }
                }
            }
            return "corpus=outlets:" + data.Outlets.Count + "/pundits:" + data.Pundits.Count +
                "/clubs:" + data.Clubs.Count + "/rivalries:" + data.Rivalries.Count +
                "/fan:" + data.FanNames.Count + "/banks:" + data.Banks.Count +
                "/templates:" + TemplateCount;
        }

        /* ------------------------------------------------------------------ */
        /* 文章入口                                                            */
        /* ------------------------------------------------------------------ */

        public static void BuildMatchFeed(World world, SaveGame save, Fixture fixture, MatchResultData result, string competition)
        {
            if (world == null || save == null || fixture == null || result == null) return;
            Team home = world.Team(fixture.HomeId);
            Team away = world.Team(fixture.AwayId);
            if (home == null || away == null) return;
            if (save.NewsArticles == null) save.NewsArticles = new List<NewsArticle>();

            MatchFacts facts = BuildFacts(world, save, fixture, result, competition);
            string key = facts.Key;
            if (save.NewsArticles.Any(a => a != null && a.FixtureKey == key && a.Category == "比赛"))
                return;

            Rng rng = new Rng(ClubEngine.Hash("ai-news:" + key));
            List<NewsComment> comments = BuildFanComments(facts, rng, facts.UserMatch ? 7 : 5);

            NewsArticle report = BuildReport(facts, rng, comments);
            ApplyCompetitionTone(report, facts);
            AddArticle(save, report, facts.UserMatch);

            NewsArticle fan = BuildFanArticle(facts, rng, comments);
            ApplyCompetitionTone(fan, facts);
            AddArticle(save, fan, facts.UserMatch);

            if (facts.UserMatch || facts.IsMarquee)
            {
                NewsArticle column = BuildPunditArticle(facts, rng, comments);
                ApplyCompetitionTone(column, facts);
                AddArticle(save, column, facts.UserMatch);
            }

            if (facts.UserMatch)
            {
                NewsArticle presser = BuildPressConference(facts, rng, comments);
                ApplyCompetitionTone(presser, facts);
                AddArticle(save, presser, true);
            }

            Trim(save);
        }

        public static void BuildRoundReview(World world, SaveGame save, int round)
        {
            if (world == null || save == null) return;
            if (save.NewsArticles == null) save.NewsArticles = new List<NewsArticle>();
            if (save.NewsArticles.Any(a => a != null && a.Category == "综述" && a.Season == save.Season && a.Round == round))
                return;

            League league = world.LeagueById.ContainsKey(save.LeagueId) ? world.LeagueById[save.LeagueId] : null;
            if (league == null) return;
            List<Fixture> games = save.Fixtures.Where(f => f.Round == round && f.Played).ToList();
            if (games.Count < 3) return;

            List<TableRow> table = Engine.BuildTable(world, save);
            if (table.Count == 0) return;
            Team top = world.Team(table[0].TeamId);
            Team bottom = world.Team(table[table.Count - 1].TeamId);
            if (top == null || bottom == null) return;

            int goals = games.Sum(f => f.HomeGoals + f.AwayGoals);
            int wins = games.Count(f => f.HomeGoals != f.AwayGoals);
            int draws = games.Count - wins;
            int topGap = table.Count > 1 ? table[0].Points - table[1].Points : table[0].Points;

            Fixture biggest = games.OrderByDescending(f => Math.Abs(f.HomeGoals - f.AwayGoals))
                .ThenByDescending(f => f.HomeGoals + f.AwayGoals).First();
            Team biggestHome = world.Team(biggest.HomeId);
            Team biggestAway = world.Team(biggest.AwayId);
            string biggestWin = biggestHome.Short + " " + biggest.HomeGoals + "-" + biggest.AwayGoals + " " + biggestAway.Short;
            string biggestScore = biggest.HomeGoals + "-" + biggest.AwayGoals;

            Fixture upsetGame = null;
            int upsetGap = 0;
            foreach (Fixture game in games)
            {
                if (game.HomeGoals == game.AwayGoals) continue;
                Team home = world.Team(game.HomeId);
                Team away = world.Team(game.AwayId);
                if (home == null || away == null) continue;
                Team winner = game.HomeGoals > game.AwayGoals ? home : away;
                Team loser = game.HomeGoals > game.AwayGoals ? away : home;
                int gap = loser.Strength - winner.Strength;
                if (gap > upsetGap) { upsetGap = gap; upsetGame = game; }
            }
            string upset = "";
            if (upsetGame != null && upsetGap >= 4)
            {
                Team home = world.Team(upsetGame.HomeId);
                Team away = world.Team(upsetGame.AwayId);
                Team winner = upsetGame.HomeGoals > upsetGame.AwayGoals ? home : away;
                Team loser = upsetGame.HomeGoals > upsetGame.AwayGoals ? away : home;
                upset = winner.Short + " 击败 " + loser.Short;
            }

            Dictionary<string, string> tokens = BaseRoundTokens();
            tokens["league"] = league.Short;
            tokens["round"] = round.ToString(CultureInfo.InvariantCulture);
            tokens["top_team"] = top.Short;
            tokens["bottom_team"] = bottom.Short;
            tokens["biggest_win"] = biggestWin;
            tokens["biggest_score"] = biggestScore;
            tokens["upset"] = upset;
            tokens["top_gap"] = topGap > 0 ? topGap.ToString(CultureInfo.InvariantCulture) : "";
            tokens["games"] = games.Count.ToString(CultureInfo.InvariantCulture);
            tokens["winner_count"] = wins.ToString(CultureInfo.InvariantCulture);
            tokens["draw_count"] = draws.ToString(CultureInfo.InvariantCulture);
            tokens["goals"] = goals.ToString(CultureInfo.InvariantCulture);

            Rng rng = new Rng(ClubEngine.Hash("ai-news:review:" + save.Season + ":" + round));
            string title = Pick("round_headline", rng, tokens, upset.Length == 0);
            string lead = Pick("round_lead", rng, tokens, upset.Length == 0);
            List<string> resultLines = new List<string>();
            foreach (Fixture game in games.OrderBy(f => f.Date).ThenBy(f => f.HomeId))
            {
                Team home = world.Team(game.HomeId);
                Team away = world.Team(game.AwayId);
                if (home == null || away == null) continue;
                resultLines.Add(home.Short + " " + game.HomeGoals + "-" + game.AwayGoals + " " + away.Short);
            }
            string scores = "本轮比分：" + string.Join("；", resultLines.ToArray());

            List<string> bodyKeys = new List<string>();
            for (int i = 0; i < 2; i++)
            {
                string picked = PickUnique("round_body", bodyKeys, rng, tokens);
                if (!string.IsNullOrEmpty(picked)) bodyKeys.Add(picked);
            }

            List<string> paragraphs = new List<string>();
            if (!string.IsNullOrEmpty(lead)) paragraphs.Add(lead);
            paragraphs.Add(scores);
            paragraphs.AddRange(bodyKeys);
            string note = Pick("round_note", rng, tokens, upset.Length == 0);
            if (!string.IsNullOrEmpty(note)) paragraphs.Add(note);

            NewsArticle article = new NewsArticle();
            article.Id = "review:" + save.Season + ":" + round;
            article.Source = "AI 编辑室";
            article.Title = title;
            article.Deck = "本轮 " + games.Count + " 场 · " + goals + " 球 · " + wins + " 场胜负";
            article.Byline = "本地语料生成";
            article.Body = string.Join("\n\n", paragraphs.ToArray());
            article.Paragraphs = paragraphs;
            article.Category = "综述";
            article.Tone = "neutral";
            article.ClubId = "";
            article.HomeId = "";
            article.AwayId = "";
            article.FixtureKey = "round:" + save.Season + ":" + round;
            article.Competition = league.Short;
            article.Season = save.Season;
            article.Round = round;
            article.Date = RoundDateString(save, round);
            article.Importance = 2;
            article.Read = false;
            AddArticle(save, article, true);
            Trim(save);
        }

        public static string LeagueLabel(SaveGame save)
        {
            if (save == null) return "联赛";
            if (save.LeagueId == "pl") return "英超";
            if (save.LeagueId == "laliga") return "西甲";
            if (save.LeagueId == "seriea") return "意甲";
            if (save.LeagueId == "bundesliga") return "德甲";
            if (save.LeagueId == "ligue1") return "法甲";
            if (save.LeagueId == "pl2") return "英冠";
            if (save.LeagueId == "laliga2") return "西乙";
            if (save.LeagueId == "seriea2") return "意乙";
            if (save.LeagueId == "bundesliga2") return "德乙";
            if (save.LeagueId == "ligue12") return "法乙";
            return "联赛";
        }

        /// <summary>二级联赛沿用所属国家的媒体和评论员画像。</summary>
        private static string MediaLeagueId(string leagueId)
        {
            if (string.IsNullOrEmpty(leagueId)) return "";
            if (leagueId.EndsWith("2", StringComparison.Ordinal) && leagueId.Length > 1)
                return leagueId.Substring(0, leagueId.Length - 1);
            return leagueId;
        }

        public static string FixtureKeyFor(SaveGame save, Fixture fixture, string competition)
        {
            if (save == null || fixture == null) return "";
            if (string.IsNullOrEmpty(competition)) competition = LeagueLabel(save);
            return save.Season + "|" + competition + "|" + fixture.Round + "|" + fixture.HomeId + "|" +
                fixture.AwayId + "|" + (fixture.Date ?? "") + (fixture.Replay ? "|r" : "");
        }

        public static List<NewsArticle> ForFixture(SaveGame save, Fixture fixture, string competition)
        {
            if (save == null || fixture == null || save.NewsArticles == null) return new List<NewsArticle>();
            string key = FixtureKeyFor(save, fixture, competition);
            return save.NewsArticles.Where(a => a != null && a.FixtureKey == key).ToList();
        }

        /// <summary>取第一段并压成单行，用于赛后弹窗等单行摘要位置。</summary>
        public static string FirstParagraph(NewsArticle article)
        {
            if (article == null) return "";
            string text = article.Paragraphs != null && article.Paragraphs.Count > 0 ? article.Paragraphs[0] : article.Body;
            if (string.IsNullOrEmpty(text)) return "";
            return text.Replace("\r", " ").Replace("\n", " ").Trim();
        }

        public static string RivalFanLine(NewsArticle fanArticle, string userTeamId)
        {
            if (fanArticle == null || fanArticle.Comments == null) return "";
            NewsComment comment = fanArticle.Comments.FirstOrDefault(c => c != null &&
                !string.IsNullOrEmpty(c.ClubId) && c.ClubId != userTeamId);
            if (comment == null) return "";
            string author = string.IsNullOrEmpty(comment.Badge) ? comment.Author : comment.Badge;
            return author + "：" + comment.Text;
        }

        public static int UnreadCount(SaveGame save)
        {
            if (save == null || save.NewsArticles == null) return 0;
            return save.NewsArticles.Count(a => a != null && !a.Read);
        }

        public static void MarkAllRead(SaveGame save)
        {
            if (save == null || save.NewsArticles == null) return;
            foreach (NewsArticle article in save.NewsArticles)
                if (article != null) article.Read = true;
        }

        public static void Trim(SaveGame save)
        {
            if (save == null || save.NewsArticles == null) return;
            while (save.NewsArticles.Count > MaxArticles)
                save.NewsArticles.RemoveAt(save.NewsArticles.Count - 1);
        }

        private static void AddArticle(SaveGame save, NewsArticle article, bool headline)
        {
            if (article == null) return;
            save.NewsArticles.Insert(0, article);
            if (headline && save.News != null)
            {
                save.News.Insert(0, article.Source + "：" + article.Title);
                while (save.News.Count > 80) save.News.RemoveAt(save.News.Count - 1);
            }
        }

        /* ------------------------------------------------------------------ */
        /* 比赛事实                                                            */
        /* ------------------------------------------------------------------ */

        private class MatchFacts
        {
            public World World;
            public SaveGame Save;
            public Fixture Fixture;
            public MatchResultData Result;
            public Team Home;
            public Team Away;
            public Team User;
            public Team Winner;
            public Team Loser;
            public Team RedTeam;
            public League League;
            public string Competition = "";
            public string Key = "";
            public string OutletName = "";
            public string OutletType = "";
            public string PunditName = "";
            public string PunditFormer = "";
            public string PunditStyle = "";
            public string Hero = "";
            public string HeroTeamId = "";
            public string RivalryName = "";
            public int RivalryLevel;
            public int HomeGoals;
            public int AwayGoals;
            public int TotalGoals;
            public int Margin;
            public int LateMinute;
            public int LastGoalMinute;
            public int WinnerRank;
            public int LoserRank;
            public int HomeRank;
            public int AwayRank;
            public bool UserMatch;
            public bool IsLeague;
            public bool IsCup;
            public bool IsEurope;
            public bool IsEuropeLeaguePhase;
            public bool NeedsReplay;
            public bool WentToExtraTime;
            public bool Penalties;
            public int HomePenalties;
            public int AwayPenalties;
            public bool Draw;
            public bool IsDerby;
            public bool Goalless;
            public bool Comeback;
            public bool LateWinner;
            public bool Rout;
            public bool CleanSheet;
            public bool HighScoring;
            public bool Upset;
            public bool RedCard;
            public MatchEvent RedEvent;
            public List<MatchEvent> Goals = new List<MatchEvent>();
            public Dictionary<string, int> Positions = new Dictionary<string, int>();

            public bool IsMarquee
            {
                get
                {
                    if (UserMatch || IsDerby || Margin >= 4 || Comeback || LateWinner) return true;
                    if (IsLeague && HomeRank > 0 && AwayRank > 0)
                    {
                        if (HomeRank <= 6 && AwayRank <= 6) return true;
                        if (HomeRank >= 15 && AwayRank >= 15) return true;
                    }
                    return false;
                }
            }
        }

        private static MatchFacts BuildFacts(World world, SaveGame save, Fixture fixture, MatchResultData result, string competition)
        {
            MatchFacts facts = new MatchFacts();
            facts.World = world;
            facts.Save = save;
            facts.Fixture = fixture;
            facts.Result = result;
            facts.Home = world.Team(fixture.HomeId);
            facts.Away = world.Team(fixture.AwayId);
            facts.User = world.Team(save.TeamId);
            facts.UserMatch = fixture.Involves(save.TeamId);
            facts.HomeGoals = result.HomeGoals;
            facts.AwayGoals = result.AwayGoals;
            facts.League = world.LeagueById != null && world.LeagueById.ContainsKey(save.LeagueId) ? world.LeagueById[save.LeagueId] : null;
            facts.IsLeague = save.Fixtures != null && save.Fixtures.Contains(fixture);
            facts.Competition = string.IsNullOrEmpty(competition) ? LeagueLabel(save) : competition;
            facts.Key = FixtureKeyFor(save, fixture, facts.Competition);
            bool cup = facts.Competition.Contains("杯");
            facts.IsCup = cup;
            facts.IsEurope = !cup && (facts.Competition.Contains("欧冠") || facts.Competition.Contains("欧洲"));
            facts.IsEuropeLeaguePhase = facts.IsEurope && save.Europe != null && save.Europe.Fixtures != null &&
                save.Europe.Fixtures.Contains(fixture);
            // 杯赛/欧冠淘汰赛在生成新闻前已经结算完加时和点球，必须按最终晋级者叙事。
            facts.WentToExtraTime = fixture.ExtraTimePlayed;
            if (facts.WentToExtraTime)
            {
                facts.HomeGoals += fixture.HomeExtraGoals;
                facts.AwayGoals += fixture.AwayExtraGoals;
            }
            facts.HomePenalties = fixture.HomePenalties;
            facts.AwayPenalties = fixture.AwayPenalties;
            facts.Penalties = facts.HomePenalties > 0 || facts.AwayPenalties > 0;
            facts.Draw = facts.HomeGoals == facts.AwayGoals && !facts.Penalties;
            if (facts.HomeGoals > facts.AwayGoals) { facts.Winner = facts.Home; facts.Loser = facts.Away; }
            else if (facts.AwayGoals > facts.HomeGoals) { facts.Winner = facts.Away; facts.Loser = facts.Home; }
            else if (facts.Penalties)
            {
                facts.Winner = facts.HomePenalties > facts.AwayPenalties ? facts.Home : facts.Away;
                facts.Loser = facts.Winner == facts.Home ? facts.Away : facts.Home;
            }
            facts.TotalGoals = facts.HomeGoals + facts.AwayGoals;
            facts.Margin = Math.Abs(facts.HomeGoals - facts.AwayGoals);
            facts.Goalless = facts.TotalGoals == 0;
            facts.CleanSheet = facts.Draw ? facts.TotalGoals == 0 : (facts.HomeGoals == 0 || facts.AwayGoals == 0);
            facts.HighScoring = facts.TotalGoals >= 6;
            facts.NeedsReplay = facts.IsCup && !facts.WentToExtraTime && !facts.Penalties && CupEngine.NeedsReplay(fixture);

            facts.Goals = result.Events != null
                ? result.Events.Where(e => e != null && e.Type == "goal").OrderBy(e => e.Minute).ToList()
                : new List<MatchEvent>();

            facts.RedEvent = result.Events != null
                ? result.Events.Where(e => e != null && e.Type == "red").OrderBy(e => e.Minute).LastOrDefault()
                : null;
            facts.RedCard = facts.RedEvent != null;
            if (facts.RedEvent != null) facts.RedTeam = world.Team(facts.RedEvent.TeamId);

            facts.Comeback = false;
            facts.LateWinner = false;
            facts.LateMinute = 0;
            facts.LastGoalMinute = 0;
            int h = 0, a = 0;
            foreach (MatchEvent goal in facts.Goals)
            {
                int beforeH = h, beforeA = a;
                if (goal.TeamId == facts.Home.Id) h++; else if (goal.TeamId == facts.Away.Id) a++;
                if (facts.Winner != null)
                {
                    bool winnerHome = facts.Winner.Id == facts.Home.Id;
                    bool behind = winnerHome ? h < a : a < h;
                    if (behind) facts.Comeback = true;
                    if (goal.TeamId == facts.Winner.Id)
                    {
                        facts.LastGoalMinute = goal.Minute;
                        bool tiedBefore = beforeH == beforeA;
                        int afterH = h, afterA = a;
                        bool winnerAheadAfter = winnerHome ? afterH > afterA : afterA > afterH;
                        if (goal.Minute >= 85 && tiedBefore && winnerAheadAfter && facts.Margin == 1)
                        {
                            facts.LateWinner = true;
                            facts.LateMinute = goal.Minute;
                        }
                    }
                }
            }
            if (facts.LastGoalMinute == 0 && facts.Goals.Count > 0)
                facts.LastGoalMinute = facts.Goals[facts.Goals.Count - 1].Minute;

            facts.Rout = facts.Winner != null && facts.Margin >= 3;
            facts.Upset = facts.Winner != null && facts.Loser != null &&
                facts.Winner.Strength + 4 <= facts.Loser.Strength;

            RivalryLore rivalry = FindRivalry(facts.Home.Id, facts.Away.Id);
            if (rivalry != null)
            {
                facts.IsDerby = true;
                facts.RivalryName = rivalry.Name;
                facts.RivalryLevel = rivalry.Level;
            }

            if (facts.IsLeague)
            {
                List<TableRow> table = Engine.BuildTable(world, save);
                for (int i = 0; i < table.Count; i++)
                    if (!facts.Positions.ContainsKey(table[i].TeamId)) facts.Positions[table[i].TeamId] = i + 1;
                facts.HomeRank = PositionOf(facts, facts.Home.Id);
                facts.AwayRank = PositionOf(facts, facts.Away.Id);
                if (facts.Winner != null)
                {
                    facts.WinnerRank = PositionOf(facts, facts.Winner.Id);
                    facts.LoserRank = PositionOf(facts, facts.Loser.Id);
                }
            }

            facts.Hero = PickHero(world, facts, facts.Winner);
            facts.HeroTeamId = facts.Winner != null ? facts.Winner.Id : facts.Home.Id;

            Rng rng = new Rng(ClubEngine.Hash("ai-news-pick:" + facts.Key));
            MediaOutlet outlet = PickOutlet(MediaLeagueId(save.LeagueId), rng);
            if (outlet != null)
            {
                facts.OutletName = outlet.Name;
                facts.OutletType = outlet.Type;
            }
            PunditProfile pundit = PickPundit(MediaLeagueId(save.LeagueId), rng);
            if (pundit != null)
            {
                facts.PunditName = pundit.Name;
                facts.PunditFormer = pundit.Former;
                facts.PunditStyle = pundit.Style;
            }
            return facts;
        }

        private static int PositionOf(MatchFacts facts, string teamId)
        {
            int position;
            return facts.Positions.TryGetValue(teamId, out position) ? position : 0;
        }

        private static string PickHero(World world, MatchFacts facts, Team side)
        {
            if (facts.Goals.Count > 0)
            {
                var group = facts.Goals
                    .Where(g => side != null ? g.TeamId == side.Id : true)
                    .GroupBy(g => g.PlayerId)
                    .OrderByDescending(g => g.Count())
                    .ThenByDescending(g => g.Max(e => e.Minute))
                    .FirstOrDefault();
                if (group != null && !string.IsNullOrEmpty(group.Key))
                {
                    string name = PlayerName(world, facts.Save, group.Key);
                    if (!string.IsNullOrEmpty(name)) return name;
                }
            }
            if (side != null && side.Players.Count > 0)
            {
                Player best = side.Players.OrderByDescending(p => p.Overall).FirstOrDefault();
                if (best != null) return best.Name;
            }
            if (facts.TotalGoals == 0) return "双方门将";
            Player fallback = facts.Home.Players.OrderByDescending(p => p.Overall).FirstOrDefault();
            return fallback != null ? fallback.Name : facts.Home.Short + "球员";
        }

        private static string SideHero(World world, SaveGame save, MatchFacts facts, string teamId)
        {
            Team side = world.Team(teamId);
            if (side == null) return facts.Hero;
            if (facts.Goals.Any(g => g.TeamId == teamId))
            {
                MatchEvent goal = facts.Goals.Where(g => g.TeamId == teamId)
                    .GroupBy(g => g.PlayerId).OrderByDescending(g => g.Count()).First().FirstOrDefault();
                if (goal != null)
                {
                    string name = PlayerName(world, save, goal.PlayerId);
                    if (!string.IsNullOrEmpty(name)) return name;
                }
            }
            if (side.Players.Count > 0)
            {
                Player best = side.Players.OrderByDescending(p => p.Overall).FirstOrDefault();
                if (best != null) return best.Name;
            }
            return facts.Hero;
        }

        private static string PlayerName(World world, SaveGame save, string playerId)
        {
            if (string.IsNullOrEmpty(playerId)) return "";
            Player player = world.Player(playerId);
            if (player != null) return player.Name;
            foreach (Team team in world.Teams)
            {
                foreach (Player candidate in team.Players)
                    if (candidate.Id == playerId) return candidate.Name;
            }
            if (save != null)
            {
                foreach (Player candidate in save.TransfersIn)
                    if (candidate.Id == playerId) return candidate.Name;
                foreach (Player candidate in save.FreeAgents)
                    if (candidate.Id == playerId) return candidate.Name;
                foreach (Player candidate in save.Youth)
                    if (candidate.Id == playerId) return candidate.Name;
                foreach (List<Player> list in save.WorldAdditions.Values)
                    foreach (Player candidate in list)
                        if (candidate.Id == playerId) return candidate.Name;
            }
            return "";
        }

        private static RivalryLore FindRivalry(string a, string b)
        {
            EnsureCorpusIndex();
            RivalryLore rivalry;
            return rivalriesByPair.TryGetValue(PairKey(a, b), out rivalry) ? rivalry : null;
        }

        private static void EnsureCorpusIndex()
        {
            if (corpus == null) LoadCorpus();
        }

        private static MediaOutlet PickOutlet(string leagueId, Rng rng)
        {
            EnsureCorpusIndex();
            List<MediaOutlet> list;
            if (!outletsByLeague.TryGetValue(leagueId ?? "", out list) || list.Count == 0) list = allOutlets;
            if (list == null || list.Count == 0) return null;
            return list[rng.Next(list.Count)];
        }

        private static PunditProfile PickPundit(string leagueId, Rng rng)
        {
            EnsureCorpusIndex();
            List<PunditProfile> list;
            if (!punditsByLeague.TryGetValue(leagueId ?? "", out list) || list.Count == 0) list = allPundits;
            if (list == null || list.Count == 0) return null;
            return list[rng.Next(list.Count)];
        }

        /* ------------------------------------------------------------------ */
        /* 代币替换                                                            */
        /* ------------------------------------------------------------------ */

        private static Dictionary<string, string> BaseTokens(MatchFacts f)
        {
            Dictionary<string, string> t = new Dictionary<string, string>();
            string home = f.Home.Short;
            string away = f.Away.Short;
            string winner = f.Winner != null ? f.Winner.Short : home;
            string loser = f.Loser != null ? f.Loser.Short : away;
            int winnerGoals = f.Winner != null ? (f.Winner.Id == f.Home.Id ? f.HomeGoals : f.AwayGoals) : f.HomeGoals;
            int loserGoals = f.Loser != null ? (f.Loser.Id == f.Home.Id ? f.HomeGoals : f.AwayGoals) : f.AwayGoals;
            string score = f.Draw ? f.HomeGoals + "-" + f.AwayGoals : winnerGoals + "-" + loserGoals;
            string matchup = home + " " + f.HomeGoals + "-" + f.AwayGoals + " " + away;
            if (f.Penalties)
            {
                string penalty = "（点球 " + f.HomePenalties + "-" + f.AwayPenalties + "）";
                score += penalty;
                matchup += penalty;
            }

            t["home"] = home;
            t["away"] = away;
            t["hs"] = f.HomeGoals.ToString(CultureInfo.InvariantCulture);
            t["as"] = f.AwayGoals.ToString(CultureInfo.InvariantCulture);
            t["score"] = score;
            t["matchup"] = matchup;
            t["winner"] = winner;
            t["loser"] = loser;
            t["winner_score"] = winnerGoals.ToString(CultureInfo.InvariantCulture);
            t["loser_score"] = loserGoals.ToString(CultureInfo.InvariantCulture);
            t["margin"] = f.Margin.ToString(CultureInfo.InvariantCulture);
            t["total_goals"] = f.TotalGoals.ToString(CultureInfo.InvariantCulture);
            t["hero"] = string.IsNullOrEmpty(f.Hero) ? "全场最佳" : f.Hero;
            t["league"] = f.League != null ? f.League.Short : "联赛";
            t["round"] = f.Fixture.Round.ToString(CultureInfo.InvariantCulture);
            t["venue"] = f.Home.Stadium;
            t["weather"] = string.IsNullOrEmpty(f.Result.Weather) ? "晴" : f.Result.Weather;
            t["derby_name"] = f.IsDerby ? f.RivalryName : "这场对决";
            t["pundit"] = string.IsNullOrEmpty(f.PunditName) ? "评论员" : f.PunditName;
            t["red_minute"] = f.RedEvent != null ? f.RedEvent.Minute.ToString(CultureInfo.InvariantCulture) : "";
            t["red_player"] = f.RedEvent != null ? PlayerName(f.World, f.Save, f.RedEvent.PlayerId) : "";
            t["red_team"] = f.RedTeam != null ? f.RedTeam.Short : "";
            t["goal_minute"] = f.LateMinute > 0 ? f.LateMinute.ToString(CultureInfo.InvariantCulture) :
                (f.LastGoalMinute > 0 ? f.LastGoalMinute.ToString(CultureInfo.InvariantCulture) : "90");
            t["team"] = home;
            t["opponent"] = away;
            t["team_score"] = f.HomeGoals.ToString(CultureInfo.InvariantCulture);
            t["opp_score"] = f.AwayGoals.ToString(CultureInfo.InvariantCulture);
            t["winner_rank"] = f.WinnerRank > 0 ? f.WinnerRank.ToString(CultureInfo.InvariantCulture) : "";
            t["loser_rank"] = f.LoserRank > 0 ? f.LoserRank.ToString(CultureInfo.InvariantCulture) : "";
            t["draw_dominant"] = "";
            t["draw_other"] = "";
            t["draw_shots_for"] = "";
            t["draw_shots_against"] = "";
            t["draw_xg_for"] = "";
            t["draw_xg_against"] = "";

            MatchStats s = f.Result.Stats ?? new MatchStats();
            if (f.Draw)
            {
                double xgEdge = s.XgHome - s.XgAway;
                int shotEdge = s.ShotsHome - s.ShotsAway;
                bool homeDominant = xgEdge >= 0.45 || shotEdge >= 5 || (xgEdge >= 0.2 && shotEdge >= 3);
                bool awayDominant = xgEdge <= -0.45 || shotEdge <= -5 || (xgEdge <= -0.2 && shotEdge <= -3);
                if (homeDominant && !awayDominant)
                {
                    t["draw_dominant"] = f.Home.Short;
                    t["draw_other"] = f.Away.Short;
                    t["draw_shots_for"] = s.ShotsHome.ToString(CultureInfo.InvariantCulture);
                    t["draw_shots_against"] = s.ShotsAway.ToString(CultureInfo.InvariantCulture);
                    t["draw_xg_for"] = s.XgHome.ToString("0.00", CultureInfo.InvariantCulture);
                    t["draw_xg_against"] = s.XgAway.ToString("0.00", CultureInfo.InvariantCulture);
                }
                else if (awayDominant && !homeDominant)
                {
                    t["draw_dominant"] = f.Away.Short;
                    t["draw_other"] = f.Home.Short;
                    t["draw_shots_for"] = s.ShotsAway.ToString(CultureInfo.InvariantCulture);
                    t["draw_shots_against"] = s.ShotsHome.ToString(CultureInfo.InvariantCulture);
                    t["draw_xg_for"] = s.XgAway.ToString("0.00", CultureInfo.InvariantCulture);
                    t["draw_xg_against"] = s.XgHome.ToString("0.00", CultureInfo.InvariantCulture);
                }
            }
            t["poss_home"] = s.PossessionHome.ToString(CultureInfo.InvariantCulture);
            t["poss_away"] = (100 - s.PossessionHome).ToString(CultureInfo.InvariantCulture);
            t["poss_winner"] = (f.Winner != null ? (f.Winner.Id == f.Home.Id ? s.PossessionHome : 100 - s.PossessionHome) : s.PossessionHome).ToString(CultureInfo.InvariantCulture);
            t["poss_loser"] = (f.Loser != null ? (f.Loser.Id == f.Home.Id ? s.PossessionHome : 100 - s.PossessionHome) : s.PossessionHome).ToString(CultureInfo.InvariantCulture);
            t["shots_home"] = s.ShotsHome.ToString(CultureInfo.InvariantCulture);
            t["shots_away"] = s.ShotsAway.ToString(CultureInfo.InvariantCulture);
            t["shots_winner"] = (f.Winner != null ? (f.Winner.Id == f.Home.Id ? s.ShotsHome : s.ShotsAway) : s.ShotsHome).ToString(CultureInfo.InvariantCulture);
            t["shots_loser"] = (f.Loser != null ? (f.Loser.Id == f.Home.Id ? s.ShotsHome : s.ShotsAway) : s.ShotsAway).ToString(CultureInfo.InvariantCulture);
            t["on_target_home"] = s.OnTargetHome.ToString(CultureInfo.InvariantCulture);
            t["on_target_away"] = s.OnTargetAway.ToString(CultureInfo.InvariantCulture);
            t["on_target_loser"] = (f.Loser != null ? (f.Loser.Id == f.Home.Id ? s.OnTargetHome : s.OnTargetAway) : s.OnTargetAway).ToString(CultureInfo.InvariantCulture);
            t["on_target_diff"] = Math.Abs(s.OnTargetHome - s.OnTargetAway).ToString(CultureInfo.InvariantCulture);
            t["xg_home"] = s.XgHome.ToString("0.00", CultureInfo.InvariantCulture);
            t["xg_away"] = s.XgAway.ToString("0.00", CultureInfo.InvariantCulture);
            t["xg_winner"] = (f.Winner != null ? (f.Winner.Id == f.Home.Id ? s.XgHome : s.XgAway) : s.XgHome).ToString("0.00", CultureInfo.InvariantCulture);
            t["xg_loser"] = (f.Loser != null ? (f.Loser.Id == f.Home.Id ? s.XgHome : s.XgAway) : s.XgAway).ToString("0.00", CultureInfo.InvariantCulture);
            t["xg_total"] = (s.XgHome + s.XgAway).ToString("0.00", CultureInfo.InvariantCulture);
            t["competition"] = string.IsNullOrEmpty(f.Competition) ? "赛事" : f.Competition;
            t["decided_by"] = f.Penalties ? "点球大战" : f.WentToExtraTime ? "加时赛" : "";
            t["cards_home"] = s.CardsHome.ToString(CultureInfo.InvariantCulture);
            t["cards_away"] = s.CardsAway.ToString(CultureInfo.InvariantCulture);

            /* 本轮综述专用；普通战报里为空，选句式时会跳过含这些占位符的模板。 */
            t["biggest_score"] = "";
            t["biggest_win"] = "";
            t["bottom_team"] = "";
            t["draw_count"] = "";
            t["games"] = "";
            t["goals"] = "";
            t["top_gap"] = "";
            t["top_team"] = "";
            t["upset"] = "";
            t["winner_count"] = "";
            return t;
        }

        private static Dictionary<string, string> BaseRoundTokens()
        {
            Dictionary<string, string> t = new Dictionary<string, string>();
            t["league"] = "";
            t["round"] = "";
            t["top_team"] = "";
            t["bottom_team"] = "";
            t["biggest_win"] = "";
            t["biggest_score"] = "";
            t["upset"] = "";
            t["top_gap"] = "";
            t["games"] = "";
            t["winner_count"] = "";
            t["draw_count"] = "";
            t["goals"] = "";
            return t;
        }

        private static Dictionary<string, string> CommentTokens(MatchFacts f, string sideId)
        {
            Dictionary<string, string> t = BaseTokens(f);
            if (string.IsNullOrEmpty(sideId)) return t;
            Team side = f.World.Team(sideId);
            if (side == null) return t;
            Team opponent = side.Id == f.Home.Id ? f.Away : f.Home;
            t["team"] = side.Short;
            t["opponent"] = opponent.Short;
            t["team_score"] = (side.Id == f.Home.Id ? f.HomeGoals : f.AwayGoals).ToString(CultureInfo.InvariantCulture);
            t["opp_score"] = (side.Id == f.Home.Id ? f.AwayGoals : f.HomeGoals).ToString(CultureInfo.InvariantCulture);
            t["hero"] = SideHero(f.World, f.Save, f, side.Id);
            return t;
        }

        private static string Fill(string template, Dictionary<string, string> tokens)
        {
            if (string.IsNullOrEmpty(template)) return "";
            return TokenPattern.Replace(template, delegate(Match match)
            {
                string value;
                return tokens.TryGetValue(match.Groups[1].Value, out value) ? (value ?? "") : "";
            });
        }

        private static string Pick(string bankKey, Rng rng, Dictionary<string, string> tokens, bool avoidOptional = false)
        {
            string[] bank = Bank(bankKey);
            if (bank == null || bank.Length == 0) return "";
            List<string> candidates = new List<string>();
            foreach (string template in bank)
            {
                if (string.IsNullOrEmpty(template)) continue;
                bool valid = true;
                foreach (Match match in TokenPattern.Matches(template))
                {
                    string token = match.Groups[1].Value;
                    if (!tokens.ContainsKey(token)) { valid = false; break; }
                    string value;
                    tokens.TryGetValue(token, out value);
                    if (string.IsNullOrEmpty(value) &&
                        (token == "upset" || token == "biggest_win" || token == "biggest_score" ||
                         token == "top_team" || token == "bottom_team" || token == "top_gap" ||
                         token == "winner_rank" || token == "loser_rank" || token == "red_player" ||
                         token == "red_team" || token == "red_minute" || token == "goal_minute" ||
                         token == "draw_dominant" || token == "draw_other" ||
                         token == "draw_shots_for" || token == "draw_shots_against" ||
                         token == "draw_xg_for" || token == "draw_xg_against"))
                    {
                        valid = false;
                        break;
                    }
                }
                if (valid) candidates.Add(template);
            }
            if (candidates.Count == 0)
            {
                /* 没有完整上下文时退回到第一条，至少不会输出空文章。 */
                candidates.Add(bank[rng.Next(bank.Length)]);
            }
            return Fill(candidates[rng.Next(candidates.Count)], tokens);
        }

        private static string PickUnique(string bankKey, List<string> used, Rng rng, Dictionary<string, string> tokens)
        {
            string[] bank = Bank(bankKey);
            if (bank == null || bank.Length == 0) return "";
            for (int attempt = 0; attempt < 8; attempt++)
            {
                string candidate = Pick(bankKey, rng, tokens);
                if (string.IsNullOrEmpty(candidate)) continue;
                if (!used.Contains(candidate)) return candidate;
            }
            return Pick(bankKey, rng, tokens);
        }

        private static string[] Bank(string key)
        {
            NewsCorpus data = Corpus;
            string[] bank;
            return data.Banks.TryGetValue(key, out bank) ? bank : null;
        }

        /* ------------------------------------------------------------------ */
        /* 战报、看台、评论、发布会                                            */
        /* ------------------------------------------------------------------ */

        private static NewsArticle BuildReport(MatchFacts f, Rng rng, List<NewsComment> comments)
        {
            Dictionary<string, string> t = BaseTokens(f);
            string angle = ReportAngle(f);
            string titleKey = "headline_" + TitleSuffix(angle);
            string leadKey = "lead_" + LeadSuffix(angle);
            string title = Pick(titleKey, rng, t);
            if (string.IsNullOrEmpty(title)) title = f.Home.Short + " " + f.HomeGoals + "-" + f.AwayGoals + " " + f.Away.Short;

            string lead = Pick(leadKey, rng, t);
            string storyKey = StoryKey(f, angle);
            string story = Pick(storyKey, rng, t);
            string stats = Pick(StatsKey(f), rng, t);
            string context = f.Draw ? DrawContext(f) : ContextPick(f, rng, t);

            List<string> paragraphs = new List<string>();
            if (!string.IsNullOrEmpty(lead)) paragraphs.Add(lead);
            if (!string.IsNullOrEmpty(story)) paragraphs.Add(story);
            if (f.Penalties)
            {
                paragraphs.Add("双方在120分钟内战成 " + f.Result.HomeGoals + "-" + f.Result.AwayGoals +
                    "，点球大战 " + f.HomePenalties + "-" + f.AwayPenalties + "，" +
                    (f.Winner != null ? f.Winner.Short : "胜者") + "胜出。");
            }
            else if (f.WentToExtraTime)
            {
                paragraphs.Add("双方90分钟战成 " + f.Result.HomeGoals + "-" + f.Result.AwayGoals +
                    "，加时赛结束后 " + f.Home.Short + " " + f.HomeGoals + "-" + f.AwayGoals + " " + f.Away.Short +
                    "，" + (f.Winner != null ? f.Winner.Short : "胜者") + "胜出。");
            }
            if (!string.IsNullOrEmpty(stats)) paragraphs.Add(stats);
            if (!string.IsNullOrEmpty(context)) paragraphs.Add(context);

            List<NewsQuote> quotes = new List<NewsQuote>();
            if (f.Draw)
            {
                List<string> usedManagerQuotes = new List<string>();
                quotes.Add(MakeManagerQuote(f, f.Home, "manager_draw", rng, t, usedManagerQuotes));
                quotes.Add(MakeManagerQuote(f, f.Away, "manager_draw", rng, t, usedManagerQuotes));
                quotes.Add(MakePunditQuote(f, "pundit_quote_draw", rng, t));
            }
            else
            {
                string winKey = WinnerManagerKey(angle);
                quotes.Add(MakeManagerQuote(f, f.Winner, winKey, rng, t));
                quotes.Add(MakeManagerQuote(f, f.Loser, "manager_loss", rng, t));
                quotes.Add(MakePunditQuote(f, "pundit_quote_win", rng, t));
            }

            NewsArticle article = NewArticle(f, "比赛", f.OutletName, title, paragraphs, quotes, comments.Take(3).ToList(),
                f.UserMatch ? 4 : (f.IsMarquee ? 3 : 1));
            article.Deck = BuildDeck(f);
            article.Byline = string.IsNullOrEmpty(f.OutletType) ? "赛后报道" : f.OutletType + " · 赛后报道";
            return article;
        }

        private static NewsArticle BuildFanArticle(MatchFacts f, Rng rng, List<NewsComment> comments)
        {
            Dictionary<string, string> t = BaseTokens(f);
            bool userLost = f.UserMatch && f.User != null && f.Winner != null && f.Winner.Id != f.User.Id;
            bool userWon = f.UserMatch && f.User != null && f.Winner != null && f.Winner.Id == f.User.Id;

            string titleKey;
            if (f.Draw) titleKey = f.TotalGoals == 0 ? "fan_headline_goalless" : "fan_headline_draw";
            else if (userLost) titleKey = "fan_headline_loss";
            else titleKey = "fan_headline_win";
            string title = Pick(titleKey, rng, t);

            string introKey;
            if (f.Draw) introKey = f.TotalGoals == 0 ? "fan_intro_goalless" : "fan_intro_draw";
            else if (userLost) introKey = "fan_intro_loss";
            else if (f.IsDerby) introKey = "fan_intro_derby";
            else if (f.Comeback) introKey = "fan_intro_comeback";
            else if (f.LateWinner) introKey = "fan_intro_late";
            else if (f.Rout) introKey = "fan_intro_rout";
            else introKey = "fan_intro_win";
            if (f.Draw && f.IsDerby) introKey = "fan_intro_draw";
            string intro = Pick(introKey, rng, t);

            List<string> paragraphs = new List<string>();
            if (!string.IsNullOrEmpty(intro)) paragraphs.Add(intro);
            if (f.UserMatch && f.User != null && !string.IsNullOrEmpty(f.User.Short))
            {
                string mood = f.Draw ? "一分让看台的情绪很复杂" : (userWon ? "三分让看台暂时忘记了此前的争吵" :
                    "失利让看台的耐心继续下降");
                paragraphs.Add(f.User.Short + " 球迷会赛后给出的反馈很直接：" + mood + "。下面是本场最热的几条看台评论，立场不同，情绪都是真实的。");
            }
            else
            {
                paragraphs.Add("看台的声音从来不是比赛的背景音。下面是本场最热的几条评论，来自双方球迷和中立看台。");
            }

            NewsArticle article = NewArticle(f, "球迷",
                f.UserMatch && f.User != null ? f.User.Short + " 球迷会" : "看台观察",
                title, paragraphs, new List<NewsQuote>(), comments,
                f.UserMatch ? 3 : (f.IsDerby ? 2 : 1));
            article.Deck = "精选 " + comments.Count + " 条看台评论 · 双方球迷与中立视角";
            article.Byline = "看台观察员";
            return article;
        }

        private static NewsArticle BuildPunditArticle(MatchFacts f, Rng rng, List<NewsComment> comments)
        {
            Dictionary<string, string> t = BaseTokens(f);
            bool userLost = f.UserMatch && f.User != null && f.Winner != null && f.Winner.Id != f.User.Id;
            string titleKey, leadKey, quoteKey;
            if (f.Draw)
            {
                titleKey = "pundit_headline_draw";
                leadKey = "pundit_lead_draw";
                quoteKey = "pundit_quote_draw";
            }
            else if (userLost)
            {
                titleKey = "pundit_headline_loss";
                leadKey = "pundit_lead_loss";
                quoteKey = "pundit_quote_loss";
            }
            else
            {
                titleKey = "pundit_headline_win";
                leadKey = "pundit_lead_win";
                quoteKey = "pundit_quote_win";
            }

            string title = Pick(titleKey, rng, t);
            string lead = Pick(leadKey, rng, t);
            List<string> used = new List<string>();
            List<string> paragraphs = new List<string>();
            if (!string.IsNullOrEmpty(lead)) paragraphs.Add(lead);
            string bodyBank = f.Draw ? "pundit_body_draw" : "pundit_body";
            for (int i = 0; i < 2; i++)
            {
                string body = PickUnique(bodyBank, used, rng, t);
                if (!string.IsNullOrEmpty(body)) { paragraphs.Add(body); used.Add(body); }
            }
            string close = Pick(f.Draw ? "pundit_close_draw" : "pundit_close", rng, t);
            if (!string.IsNullOrEmpty(close)) paragraphs.Add(close);

            List<NewsQuote> quotes = new List<NewsQuote>();
            quotes.Add(MakePunditQuote(f, quoteKey, rng, t));

            List<NewsComment> columnComments = comments.Where(c => c != null && string.IsNullOrEmpty(c.ClubId)).Take(2).ToList();
            if (columnComments.Count == 0) columnComments = comments.Take(2).ToList();

            NewsArticle article = NewArticle(f, "评论", f.PunditName + " · 专栏", title, paragraphs, quotes, columnComments,
                f.UserMatch ? 3 : 2);
            article.Deck = BuildDeck(f);
            article.Byline = string.IsNullOrEmpty(f.PunditFormer) ? "特约评论员" : f.PunditFormer + "｜" + f.PunditStyle;
            return article;
        }

        private static NewsArticle BuildPressConference(MatchFacts f, Rng rng, List<NewsComment> comments)
        {
            Dictionary<string, string> t = BaseTokens(f);
            Team side = f.User != null ? f.User : f.Home;
            string sideHero = side != null ? SideHero(f.World, f.Save, f, side.Id) : f.Hero;
            t["hero"] = sideHero;
            if (side != null) t["team"] = side.Short;
            string titleKey = f.Draw ? "press_title_draw" : (f.Winner != null && f.Winner.Id == side.Id ? "press_title_win" : "press_title_loss");
            string title = Pick(titleKey, rng, t);
            string answerKey = f.Draw ? "press_answer_draw" : (f.Winner != null && f.Winner.Id == side.Id ? "press_answer_win" : "press_answer_loss");

            string[] questions = Bank("press_question");
            if (questions == null || questions.Length < 10) questions = new string[] { "请评价今天的比赛。", "你怎么看球员的表现？", "下一场怎么准备？" };

            List<string> paragraphs = new List<string>();
            paragraphs.Add("问：" + Fill(questions[0], t) + "\n答：" + Pick(answerKey, rng, t));
            paragraphs.Add("问：" + Fill(questions[1], t) + "\n答：" + Pick("press_answer_hero", rng, t));
            paragraphs.Add("问：" + Fill(questions[8], t) + "\n答：" + Pick("press_answer_next", rng, t));
            paragraphs.Add("问：" + Fill(questions[5], t) + "\n答：" + Pick("press_answer_fans", rng, t));

            List<NewsQuote> quotes = new List<NewsQuote>();
            string specialKey = f.Draw ? "manager_draw" : (f.Winner != null && f.Winner.Id == side.Id ? WinnerManagerKey(ReportAngle(f)) : "manager_loss");
            quotes.Add(MakeManagerQuote(f, side, specialKey, rng, t));
            if (!f.Draw && side != null)
            {
                Player hero = FindPlayer(f.World, f.Save, side.Players, sideHero);
                if (hero != null && hero.Name == sideHero)
                {
                    NewsQuote q = new NewsQuote();
                    q.Speaker = sideHero;
                    q.Role = "球员";
                    q.TeamId = side.Id;
                    q.Text = Pick(f.Winner != null && f.Winner.Id == side.Id ? "player_hero" : "player_loss", rng, t);
                    quotes.Add(q);
                }
            }

            NewsArticle article = NewArticle(f, "发布会", "赛后发布会", title, paragraphs, quotes, comments.Take(2).ToList(), 3);
            article.Deck = "赛后发布会 · 四个问题 · " + (string.IsNullOrEmpty(sideHero) ? "主帅回应" : "主帅与" + sideHero);
            article.Byline = "媒体室";
            return article;
        }

        private static Player FindPlayer(World world, SaveGame save, List<Player> players, string name)
        {
            if (players != null)
                foreach (Player player in players)
                    if (player.Name == name) return player;
            if (players == null || players.Count == 0) return null;
            return players.OrderByDescending(p => p.Overall).FirstOrDefault();
        }

        private static NewsArticle NewArticle(MatchFacts f, string category, string source, string title,
            List<string> paragraphs, List<NewsQuote> quotes, List<NewsComment> comments, int importance)
        {
            NewsArticle article = new NewsArticle();
            article.Id = f.Key + ":" + category;
            article.Source = string.IsNullOrEmpty(source) ? "AI 编辑室" : source;
            article.Title = title;
            article.Body = string.Join("\n\n", paragraphs.ToArray());
            article.Paragraphs = paragraphs;
            article.Quotes = quotes ?? new List<NewsQuote>();
            article.Comments = comments ?? new List<NewsComment>();
            article.Category = category;
            article.Tone = UserOrHomeTone(f);
            article.ClubId = f.UserMatch && f.User != null ? f.User.Id : f.Home.Id;
            article.HomeId = f.Home.Id;
            article.AwayId = f.Away.Id;
            article.OpponentId = f.UserMatch && f.User != null ?
                (f.User.Id == f.Home.Id ? f.Away.Id : f.Home.Id) : "";
            article.FixtureKey = f.Key;
            article.Competition = f.Competition;
            article.Season = f.Save.Season;
            article.Round = f.Fixture.Round;
            article.Date = string.IsNullOrEmpty(f.Fixture.Date) ? RoundDateString(f.Save, f.Fixture.Round) : f.Fixture.Date;
            article.Importance = importance;
            article.Read = false;
            return article;
        }

        private static string UserOrHomeTone(MatchFacts f)
        {
            int gf, ga;
            if (f.UserMatch && f.User != null)
            {
                gf = f.User.Id == f.Home.Id ? f.HomeGoals : f.AwayGoals;
                ga = f.User.Id == f.Home.Id ? f.AwayGoals : f.HomeGoals;
            }
            else
            {
                gf = f.HomeGoals;
                ga = f.AwayGoals;
            }
            return gf > ga ? "win" : gf < ga ? "loss" : "draw";
        }

        private static string ReportAngle(MatchFacts f)
        {
            if (f.Draw)
            {
                if (f.TotalGoals == 0) return "goalless";
                if (f.IsDerby) return "derby_draw";
                return "draw";
            }
            if (f.IsDerby) return "derby_win";
            if (f.Comeback) return "comeback";
            if (f.LateWinner) return "late";
            if (f.Rout) return "rout";
            if (f.RedCard) return "red";
            if (f.Upset) return "upset";
            return "win";
        }

        private static string TitleSuffix(string angle)
        {
            if (angle == "derby_win") return "derby_win";
            if (angle == "derby_draw") return "derby_draw";
            if (angle == "upset") return "upset_win";
            return angle;
        }

        private static string LeadSuffix(string angle)
        {
            if (angle == "derby_win") return "derby";
            if (angle == "derby_draw") return "draw";
            if (angle == "upset") return "upset";
            return angle;
        }

        private static string StoryKey(MatchFacts f, string angle)
        {
            if (f.Draw) return f.TotalGoals == 0 ? "story_goalless" : "story_draw";
            if (angle == "rout") return "story_rout";
            if (angle == "comeback") return "story_comeback";
            if (angle == "late") return "story_late";
            if (angle == "red") return "story_red";
            if (angle == "derby_win") return "story_derby";
            if (angle == "upset") return "story_upset";
            if (f.CleanSheet) return "story_clean_sheet";
            if (f.HighScoring) return "story_high_scoring";
            return "story_standard_win";
        }

        private static string StatsKey(MatchFacts f)
        {
            MatchStats s = f.Result.Stats ?? new MatchStats();
            if (f.Draw)
            {
                // 射门 25-4、xG 3.7-0.4 却打平，不能写成“数据几乎打成平手”。
                double xgEdge = Math.Abs(s.XgHome - s.XgAway);
                int shotEdge = Math.Abs(s.ShotsHome - s.ShotsAway);
                if (xgEdge >= 0.45 || shotEdge >= 5 || (xgEdge >= 0.2 && shotEdge >= 3))
                    return "stats_draw_frustrated";
                return "stats_balanced_draw";
            }
            double wXg = f.Winner.Id == f.Home.Id ? s.XgHome : s.XgAway;
            double lXg = f.Winner.Id == f.Home.Id ? s.XgAway : s.XgHome;
            int wPoss = f.Winner.Id == f.Home.Id ? s.PossessionHome : 100 - s.PossessionHome;
            if (wXg - lXg >= 0.7) return "stats_xg_dominant";
            if (lXg - wXg >= 0.5) return "stats_xg_wasteful";
            if (wPoss < 50) return "stats_clinical";
            if (s.CardsHome + s.CardsAway >= 7) return "stats_cards";
            if (!string.IsNullOrEmpty(f.Result.Weather) && f.Result.Weather != "晴") return "stats_weather";
            return "stats_balanced";
        }

        private static string ContextPick(MatchFacts f, Rng rng, Dictionary<string, string> t)
        {
            if (!f.IsLeague)
            {
                if (f.IsCup) return Pick(f.NeedsReplay ? "context_cup_replay" : "context_cup", rng, t);
                if (f.IsEurope) return Pick(f.IsEuropeLeaguePhase ? "context_europe_league" : "context_europe", rng, t);
                return Pick("context_round", rng, t);
            }
            string key;
            if (f.IsDerby) key = "context_derby";
            else if (f.LoserRank >= 16) key = "context_relegation";
            else if (f.WinnerRank > 0 && f.WinnerRank <= 2 && f.LoserRank > 0 && f.LoserRank <= 6) key = "context_title_race";
            else if ((f.WinnerRank > 0 && f.WinnerRank <= 6) || (f.LoserRank > 0 && f.LoserRank <= 6)) key = "context_top_four";
            else if (f.WinnerRank >= 16) key = "context_pressure";
            else if (f.WinnerRank >= 12 && f.LoserRank >= 12) key = "context_pressure";
            else key = "context_midtable";
            return Pick(key, rng, t);
        }

        private static string DrawContext(MatchFacts f)
        {
            if (f.NeedsReplay)
                return "按照杯赛规则，这场平局还没有决定晋级。双方将择日重赛，胜者才能继续前进。";
            if (f.IsDerby)
                return "这是一场谁都不愿意输的" + f.RivalryName + "，平局让两边都带着不甘离开。";
            if (f.IsEuropeLeaguePhase)
                return "欧冠联赛阶段的一场平局，让两队在积分榜上的位置继续挤在一起，谁都没能真正拉开距离。";
            if (!f.IsLeague)
                return "这场" + f.Competition + "比赛的悬念还在，下一回合会给出答案。";
            if (f.HomeRank > 0 && f.AwayRank > 0)
                return f.Home.Short + "目前排第" + f.HomeRank + "位，" + f.Away.Short + "排第" + f.AwayRank +
                    "位。一分让双方都留在了原来的区间，谁也没能真正拉开距离。";
            return "一分对双方都算不上解决，真正的答案要等到下一场。";
        }

        private static string WinnerManagerKey(string angle)
        {
            if (angle == "derby_win") return "manager_derby";
            if (angle == "late") return "manager_late";
            if (angle == "comeback") return "manager_comeback";
            if (angle == "rout") return "manager_rout";
            return "manager_win";
        }

        private static NewsQuote MakeManagerQuote(MatchFacts f, Team team, string bankKey, Rng rng, Dictionary<string, string> t,
            List<string> used = null)
        {
            NewsQuote quote = new NewsQuote();
            quote.Speaker = (team != null ? team.Short : f.Home.Short) + "主帅";
            quote.Role = "赛后发布会";
            quote.TeamId = team != null ? team.Id : "";
            quote.Text = used != null ? PickUnique(bankKey, used, rng, t) : Pick(bankKey, rng, t);
            if (used != null) used.Add(quote.Text);
            return quote;
        }

        private static NewsQuote MakePunditQuote(MatchFacts f, string bankKey, Rng rng, Dictionary<string, string> t)
        {
            NewsQuote quote = new NewsQuote();
            quote.Speaker = f.PunditName;
            quote.Role = "评论员";
            quote.TeamId = "";
            quote.Text = Pick(bankKey, rng, t);
            return quote;
        }

        private static string BuildDeck(MatchFacts f)
        {
            MatchStats s = f.Result.Stats ?? new MatchStats();
            return "控球 " + s.PossessionHome + "%-" + (100 - s.PossessionHome) + "% · 射门 " +
                s.ShotsHome + "-" + s.ShotsAway + " · 射正 " + s.OnTargetHome + "-" + s.OnTargetAway +
                " · xG " + s.XgHome.ToString("0.00", CultureInfo.InvariantCulture) + "-" +
                s.XgAway.ToString("0.00", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// 杯赛/欧冠不能用联赛专用说法。先套联赛句式再统一改写“三分、积分榜、联赛”，
        /// 避免逐条复制模板时漏掉某句。
        /// </summary>
        private static void ApplyCompetitionTone(NewsArticle article, MatchFacts f)
        {
            if (article == null || f == null || f.IsLeague) return;
            article.Title = CompetitionText(article.Title, f);
            article.Deck = CompetitionText(article.Deck, f);
            if (article.Paragraphs != null)
                for (int i = 0; i < article.Paragraphs.Count; i++)
                    article.Paragraphs[i] = CompetitionText(article.Paragraphs[i], f);
            article.Body = string.Join("\n\n", article.Paragraphs != null ? article.Paragraphs.ToArray() : new string[0]);
            if (article.Quotes != null)
                foreach (NewsQuote quote in article.Quotes)
                    if (quote != null) quote.Text = CompetitionText(quote.Text, f);
            if (article.Comments != null)
                foreach (NewsComment comment in article.Comments)
                    if (comment != null) comment.Text = CompetitionText(comment.Text, f);
        }

        private static string CompetitionText(string text, MatchFacts f)
        {
            if (string.IsNullOrEmpty(text)) return text;
            string competition = f.IsEurope ? "欧冠" : "杯赛";
            string value = text.Replace("这三分", "这场胜利");
            value = value.Replace("三分", "胜利");
            value = value.Replace("积分榜", "晋级形势");
            value = value.Replace("联赛阶段", "__LEAGUE_PHASE__");
            value = value.Replace("联赛", competition);
            value = value.Replace("__LEAGUE_PHASE__", "联赛阶段");
            if (f.Draw)
            {
                value = value.Replace("拿到了一分", "拿到了一场平局");
                value = value.Replace("带走了一分", "带走了一场平局");
                value = value.Replace("这一分", "这一场平局");
                value = value.Replace("各取一分", "各取一场平局");
                value = value.Replace("一分", "平局");
            }
            return value;
        }

        /* ------------------------------------------------------------------ */
        /* 球迷评论                                                            */
        /* ------------------------------------------------------------------ */

        private static List<NewsComment> BuildFanComments(MatchFacts f, Rng rng, int target)
        {
            List<NewsComment> list = new List<NewsComment>();
            List<string> usedNames = new List<string>();
            List<string> usedHandles = new List<string>();
            HashSet<string> usedTexts = new HashSet<string>();
            int maxTries = target * 4 + 6;

            /* 先放双方球迷，再放中立看台。每条评论都基于自己的主队视角。 */
            List<string> sides = new List<string>();
            if (f.Draw)
            {
                sides.Add(f.Home.Id);
                sides.Add(f.Away.Id);
                sides.Add("");
                sides.Add("");
            }
            else
            {
                sides.Add(f.Winner.Id);
                sides.Add(f.Loser.Id);
                sides.Add(f.Winner.Id);
                sides.Add("");
                sides.Add(f.Loser.Id);
            }
            if (f.IsDerby) sides.Add(f.Winner != null && rng.Next(2) == 0 ? f.Winner.Id : f.Home.Id);
            while (sides.Count < target) sides.Add(sides.Count % 2 == 0 ? "" : (f.Winner != null ? f.Winner.Id : f.Home.Id));

            int inserted = 0;
            for (int i = 0; i < sides.Count && inserted < target; i++)
            {
                string sideId = sides[i];
                bool neutral = string.IsNullOrEmpty(sideId);
                string bankKey = CommentBank(f, sideId, neutral, i, inserted, rng);
                Dictionary<string, string> t = CommentTokens(f, sideId);
                string text = PickAvoidDuplicates(bankKey, rng, t, usedTexts, maxTries);
                if (string.IsNullOrEmpty(text))
                    text = PickAvoidDuplicates(neutral ? "fan_neutral" : (f.Draw ? "fan_draw" : "fan_win"), rng, t, usedTexts, maxTries);
                if (string.IsNullOrEmpty(text)) continue;

                string author = PickFanName(rng, usedNames);
                string handle = PickFanHandle(rng, usedHandles);
                NewsComment comment = new NewsComment();
                comment.Author = author;
                comment.Handle = handle;
                comment.Text = text;
                comment.ClubId = sideId;
                comment.Badge = neutral ? "中立球迷" :
                    (f.World.Team(sideId) != null ? f.World.Team(sideId).Short + "球迷" : "球迷");
                comment.Likes = 4 + rng.Next(486);
                list.Add(comment);
                usedTexts.Add(text);
                inserted++;
            }
            return list.OrderByDescending(c => c.Likes).ToList();
        }

        private static string CommentBank(MatchFacts f, string sideId, bool neutral, int index, int inserted, Rng rng)
        {
            if (neutral)
            {
                if (f.TotalGoals == 0 && rng.Next(2) == 0) return "fan_goalless";
                if (f.Result.Stats != null && f.Result.Stats.CardsHome + f.Result.Stats.CardsAway >= 6 && rng.Next(3) == 0) return "fan_ref";
                if (!string.IsNullOrEmpty(f.Result.Weather) && f.Result.Weather != "晴" && rng.Next(4) == 0) return "fan_weather";
                return "fan_neutral";
            }
            Team side = f.World.Team(sideId);
            if (side == null) return "fan_neutral";
            bool isWinner = f.Winner != null && f.Winner.Id == sideId;
            bool isLoser = f.Loser != null && f.Loser.Id == sideId;
            if (f.Draw)
            {
                if (f.TotalGoals == 0) return (index % 3 == 0) ? "fan_goalless" : "fan_draw";
                return "fan_draw";
            }
            if (isWinner)
            {
                if (f.IsDerby && index == inserted && rng.Next(2) == 0) return "fan_derby";
                if (f.LateWinner && rng.Next(2) == 0) return "fan_late";
                if (f.Comeback && rng.Next(2) == 0) return "fan_comeback";
                if (f.Rout && rng.Next(2) == 0) return "fan_rout";
                if (f.RedCard && f.RedEvent != null && f.RedEvent.TeamId == f.Loser.Id && rng.Next(2) == 0) return "fan_red";
                if (rng.Next(3) == 0) return "fan_hero";
                return "fan_win";
            }
            if (isLoser)
            {
                if (f.RedCard && f.RedEvent != null && f.RedEvent.TeamId == f.Loser.Id) return "fan_red";
                MatchStats s = f.Result.Stats ?? new MatchStats();
                double loserXg = f.Loser.Id == f.Home.Id ? s.XgHome : s.XgAway;
                double winnerXg = f.Winner.Id == f.Home.Id ? s.XgHome : s.XgAway;
                if (loserXg - winnerXg >= 0.4 && rng.Next(2) == 0) return "fan_xg";
                if (rng.Next(4) == 0) return "fan_board";
                if (rng.Next(4) == 0) return "fan_goalkeeper";
                return "fan_loss";
            }
            return "fan_neutral";
        }

        private static string PickAvoidDuplicates(string bankKey, Rng rng, Dictionary<string, string> tokens, HashSet<string> used, int maxTries)
        {
            for (int i = 0; i < maxTries; i++)
            {
                string text = Pick(bankKey, rng, tokens);
                if (!string.IsNullOrEmpty(text) && !used.Contains(text)) return text;
            }
            return Pick(bankKey, rng, tokens);
        }

        private static string PickFanName(Rng rng, List<string> used)
        {
            List<string> names = Corpus.FanNames;
            if (names == null || names.Count == 0) return "球迷";
            for (int i = 0; i < 12; i++)
            {
                string name = names[rng.Next(names.Count)];
                if (!used.Contains(name)) { used.Add(name); return name; }
            }
            return names[rng.Next(names.Count)];
        }

        private static string PickFanHandle(Rng rng, List<string> used)
        {
            List<string> handles = Corpus.FanHandles;
            if (handles == null || handles.Count == 0) return "@fan";
            for (int i = 0; i < 12; i++)
            {
                string handle = handles[rng.Next(handles.Count)];
                if (!used.Contains(handle)) { used.Add(handle); return handle; }
            }
            return handles[rng.Next(handles.Count)];
        }

        /* ------------------------------------------------------------------ */
        /* 小工具                                                              */
        /* ------------------------------------------------------------------ */

        private static string RoundDateString(SaveGame save, int round)
        {
            try
            {
                return Career.RoundDate(save, Math.Max(1, round)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }
            catch
            {
                return "";
            }
        }
    }
}
