using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;

namespace FiveLeagues
{
    /* ------------------------------------------------------------------ */
    /* 世界数据（由 tools/export-native-data.ts 从网页版导出）              */
    /* ------------------------------------------------------------------ */

    public class World
    {
        public string GeneratedAt;
        public List<League> Leagues = new List<League>();
        public List<Team> Teams = new List<Team>();

        public Dictionary<string, Team> TeamById = new Dictionary<string, Team>();
        public Dictionary<string, League> LeagueById = new Dictionary<string, League>();
        public Dictionary<string, Player> PlayerById = new Dictionary<string, Player>();
        public Dictionary<string, List<Team>> TeamsByLeague = new Dictionary<string, List<Team>>();

        public void Index()
        {
            TeamById.Clear();
            LeagueById.Clear();
            PlayerById.Clear();
            TeamsByLeague.Clear();

            foreach (League league in Leagues)
            {
                LeagueById[league.Id] = league;
                TeamsByLeague[league.Id] = new List<Team>();
            }
            foreach (Team team in Teams)
            {
                TeamById[team.Id] = team;
                if (!TeamsByLeague.ContainsKey(team.LeagueId))
                    TeamsByLeague[team.LeagueId] = new List<Team>();
                TeamsByLeague[team.LeagueId].Add(team);
                foreach (Player player in team.Players)
                {
                    player.TeamId = team.Id;
                    PlayerById[player.Id] = player;
                }
            }
            foreach (List<Team> list in TeamsByLeague.Values)
                list.Sort((a, b) => b.Strength.CompareTo(a.Strength));
        }

        public Team Team(string id)
        {
            Team team;
            return TeamById.TryGetValue(id, out team) ? team : null;
        }

        public Player Player(string id)
        {
            Player player;
            return PlayerById.TryGetValue(id, out player) ? player : null;
        }
    }

    public class League
    {
        public string Id;
        public string Name;
        public string Short;
        public string Country;
        public string NameLocale;
        public int Tier = 1;
    }

    public class Team
    {
        public string Id;
        public string LeagueId;
        public string Name;
        public string Short;
        public string City;
        public string Stadium;
        public int Strength;
        public string Color1;
        public string Color2;
        public List<Player> Players = new List<Player>();

        public Color PrimaryColor { get { return UiColor.Parse(Color1, Color.FromArgb(64, 120, 220)); } }
        public Color SecondaryColor { get { return UiColor.Parse(Color2, Color.White); } }

        public double AverageOverall
        {
            get
            {
                if (Players.Count == 0) return 0;
                List<Player> top = Players.OrderByDescending(p => p.Overall).Take(11).ToList();
                return top.Average(p => p.Overall);
            }
        }

        public Player BestPlayer
        {
            get { return Players.OrderByDescending(p => p.Overall).FirstOrDefault(); }
        }
    }

    public class Player
    {
        public string Id;
        public string Name;
        public string Position;
        public int Age;
        public int Overall;
        public Attributes Attributes = new Attributes();
        public string TeamId;
        /// <summary>真实合同到期年份（0 表示没有收录，由引擎按年龄生成）。</summary>
        public int Contract;

        public string PositionCn { get { return Positions.Label(Position); } }
        public string Group { get { return Positions.Group(Position); } }
        public bool IsGoalkeeper { get { return Position == "GK"; } }
    }

    public class Attributes
    {
        public int Pace;
        public int Strength;
        public int Stamina;
        public int Technique;
        public int Passing;
        public int Finishing;
        public int Defending;
        public int Positioning;
        public int Vision;
        public int Decisions;

        public int Get(string key)
        {
            switch (key)
            {
                case "pace": return Pace;
                case "strength": return Strength;
                case "stamina": return Stamina;
                case "technique": return Technique;
                case "passing": return Passing;
                case "finishing": return Finishing;
                case "defending": return Defending;
                case "positioning": return Positioning;
                case "vision": return Vision;
                case "decisions": return Decisions;
                default: return 0;
            }
        }
    }

    /* ------------------------------------------------------------------ */
    /* 位置与战术                                                          */
    /* ------------------------------------------------------------------ */

    public static class Positions
    {
        public static readonly string[] Keys = { "GK", "CB", "LB", "RB", "DM", "CM", "AM", "LW", "RW", "ST" };

        public static string Label(string position)
        {
            switch (position)
            {
                case "GK": return "门将";
                case "CB": return "中卫";
                case "LB": return "左后卫";
                case "RB": return "右后卫";
                case "DM": return "后腰";
                case "CM": return "中场";
                case "AM": return "前腰";
                case "LW": return "左边锋";
                case "RW": return "右边锋";
                case "ST": return "前锋";
                default: return position;
            }
        }

        public static string Group(string position)
        {
            if (position == "GK") return "GK";
            if (position == "CB" || position == "LB" || position == "RB") return "DEF";
            if (position == "DM" || position == "CM" || position == "AM") return "MID";
            return "ATT";
        }

        public static double Fit(string slot, string actual)
        {
            if (slot == actual) return 1.0;
            if (slot == "GK" || actual == "GK") return 0.10;
            if (Group(slot) == Group(actual)) return 0.84;
            if (IsAdjacent(slot, actual)) return 0.70;
            return 0.52;
        }

        private static bool IsAdjacent(string slot, string actual)
        {
            string[] list;
            switch (slot)
            {
                case "CB": list = new string[] { "LB", "RB", "DM" }; break;
                case "LB": list = new string[] { "CB", "RB", "LW", "DM" }; break;
                case "RB": list = new string[] { "CB", "LB", "RW", "DM" }; break;
                case "DM": list = new string[] { "CB", "CM", "LB", "RB" }; break;
                case "CM": list = new string[] { "DM", "AM" }; break;
                case "AM": list = new string[] { "CM", "LW", "RW", "ST" }; break;
                case "LW": list = new string[] { "RW", "ST", "AM", "LB" }; break;
                case "RW": list = new string[] { "LW", "ST", "AM", "RB" }; break;
                case "ST": list = new string[] { "LW", "RW", "AM" }; break;
                default: list = new string[] { }; break;
            }
            return list.Contains(actual);
        }
    }

    public class Tactics
    {
        public string Formation = "4-3-3";
        public int Pressing = 50;
        public int LineHeight = 50;
        public int Tempo = 50;
        public int Width = 50;
        public string Passing = "mixed";
        public string SetPiece = "near";

        public Tactics Clone()
        {
            return new Tactics
            {
                Formation = Formation,
                Pressing = Pressing,
                LineHeight = LineHeight,
                Tempo = Tempo,
                Width = Width,
                Passing = Passing,
                SetPiece = SetPiece
            };
        }
    }

    public static class Formations
    {
        public static readonly string[] Ids = { "4-3-3", "4-4-2", "4-2-3-1", "3-5-2" };

        public static string[] Slots(string id)
        {
            switch (id)
            {
                case "4-4-2": return new string[] { "GK", "RB", "CB", "CB", "LB", "RW", "CM", "CM", "LW", "ST", "ST" };
                case "4-2-3-1": return new string[] { "GK", "RB", "CB", "CB", "LB", "DM", "DM", "LW", "AM", "RW", "ST" };
                case "3-5-2": return new string[] { "GK", "CB", "CB", "CB", "RB", "LB", "DM", "CM", "AM", "ST", "ST" };
                default: return new string[] { "GK", "RB", "CB", "CB", "LB", "DM", "CM", "CM", "RW", "ST", "LW" };
            }
        }

        public static string Description(string id)
        {
            switch (id)
            {
                case "4-4-2": return "双前锋，走边路传中，中场人数吃紧";
                case "4-2-3-1": return "双后腰保护，前腰串联，控球稳但反击少";
                case "3-5-2": return "三中卫加边翼卫，中场人数优势，边路空当大";
                default: return "攻守平衡，边锋负责拉开宽度";
            }
        }

        /// <summary>球员在 4-3-3 之类的阵型图中的坐标（0-1，纵向上方是对方球门）。</summary>
        public static PointF[] Coordinates(string id)
        {
            switch (id)
            {
                case "4-4-2":
                    return new PointF[] {
                        new PointF(0.50f,0.92f), new PointF(0.82f,0.74f), new PointF(0.62f,0.75f), new PointF(0.38f,0.75f), new PointF(0.18f,0.74f),
                        new PointF(0.82f,0.50f), new PointF(0.60f,0.52f), new PointF(0.40f,0.52f), new PointF(0.18f,0.50f),
                        new PointF(0.40f,0.27f), new PointF(0.60f,0.27f)
                    };
                case "4-2-3-1":
                    return new PointF[] {
                        new PointF(0.50f,0.92f), new PointF(0.82f,0.74f), new PointF(0.62f,0.75f), new PointF(0.38f,0.75f), new PointF(0.18f,0.74f),
                        new PointF(0.58f,0.58f), new PointF(0.42f,0.58f),
                        new PointF(0.80f,0.38f), new PointF(0.50f,0.38f), new PointF(0.20f,0.38f), new PointF(0.50f,0.20f)
                    };
                case "3-5-2":
                    return new PointF[] {
                        new PointF(0.50f,0.92f), new PointF(0.68f,0.76f), new PointF(0.50f,0.78f), new PointF(0.32f,0.76f),
                        new PointF(0.84f,0.55f), new PointF(0.16f,0.55f), new PointF(0.58f,0.58f), new PointF(0.42f,0.58f), new PointF(0.50f,0.40f),
                        new PointF(0.40f,0.22f), new PointF(0.60f,0.22f)
                    };
                default:
                    return new PointF[] {
                        new PointF(0.50f,0.92f), new PointF(0.82f,0.76f), new PointF(0.62f,0.78f), new PointF(0.38f,0.78f), new PointF(0.18f,0.76f),
                        new PointF(0.50f,0.60f), new PointF(0.64f,0.50f), new PointF(0.36f,0.50f),
                        new PointF(0.80f,0.30f), new PointF(0.50f,0.24f), new PointF(0.20f,0.30f)
                    };
            }
        }
    }

    /* ------------------------------------------------------------------ */
    /* 赛季存档                                                            */
    /* ------------------------------------------------------------------ */

    public class Fixture
    {
        public int Round;
        public string HomeId;
        public string AwayId;
        public int HomeGoals;
        public int AwayGoals;
        public bool Played;
        public bool Postponed;
        public int HomePenalties;
        public int AwayPenalties;
        public int HomeExtraGoals;
        public int AwayExtraGoals;
        public bool ExtraTimePlayed;
        public string Date;
        /// <summary>杯赛重赛标记；重赛在客场一方的主场进行。</summary>
        public bool Replay;
        /// <summary>重赛对应原始平局的索引（CupState.Fixtures 下标）。</summary>
        public int ReplayOf = -1;
        /// <summary>赛程备注：改期原因、重赛说明等。</summary>
        public string Note = "";

        public bool Involves(string teamId)
        {
            return HomeId == teamId || AwayId == teamId;
        }
    }

    public class TableRow
    {
        public string TeamId;
        public int Played;
        public int Won;
        public int Drawn;
        public int Lost;
        public int GoalsFor;
        public int GoalsAgainst;
        public int Points;

        public int GoalDifference { get { return GoalsFor - GoalsAgainst; } }
    }

    public class ResultRecord
    {
        public int Round;
        public string OpponentId;
        public bool Home;
        public int GoalsFor;
        public int GoalsAgainst;
        public string Date;
        /// <summary>联赛 / 国内杯赛 / 欧冠。</summary>
        public string Competition = "联赛";
        /// <summary>联赛轮次、杯赛阶段或欧冠阶段的可读名称。</summary>
        public string Stage = "";
        /// <summary>W / D / L；淘汰赛点球晋级按最终晋级结果记录。</summary>
        public string Outcome = "";
    }

    /// <summary>跨赛事比赛入口使用的下一场比赛描述。</summary>
    public class UserMatchInfo
    {
        public string Competition = "";
        public string Stage = "";
        public string Date = "";
        public Fixture Fixture;
        public bool IsLeague { get { return Competition == "联赛"; } }
        public bool IsCup { get { return Competition == "国内杯赛"; } }
        public bool IsEurope { get { return Competition == "欧冠"; } }
    }

    public class SaveGame
    {
        public int Version = 1;
        public int Season = 2026;
        public string LeagueId;
        public string TeamId;
        public string StartDate;
        public string CurrentDate = "";
        public List<string> RoundDates = new List<string>();
        public List<Fixture> Fixtures = new List<Fixture>();
        public List<ResultRecord> Results = new List<ResultRecord>();
        /// <summary>跨联赛、杯赛和欧冠的最近战绩，用于连胜/连败、状态和触发事件。</summary>
        public List<ResultRecord> FormResults = new List<ResultRecord>();
        public Dictionary<string, int> Scorers = new Dictionary<string, int>();
        public Dictionary<string, int> Assists = new Dictionary<string, int>();
        public Dictionary<string, int> YellowCards = new Dictionary<string, int>();
        public Dictionary<string, int> RedCards = new Dictionary<string, int>();
        public Dictionary<string, int> CleanSheets = new Dictionary<string, int>();
        public int CurrentRound;
        public string Phase = "season";
        public Tactics Tactics = new Tactics();
        public List<string> Lineup = new List<string>();
        public int Budget = 60;
        public int Confidence = 60;
        public int FanSupport = 60;
        public int Reputation = 50;
        public int Morale = 60;
        public string Objective = "中游";
        public int ObjectiveRank = 10;
        public List<string> News = new List<string>();
        public bool FirstSeason = true;

        /* 合同、转会与阵容变更 */
        public Dictionary<string, int> Contracts = new Dictionary<string, int>();
        public Dictionary<string, double> ReleaseClauses = new Dictionary<string, double>();
        public Dictionary<string, double> Wages = new Dictionary<string, double>();
        public Dictionary<string, int> PlayerMorale = new Dictionary<string, int>();
        public Dictionary<string, int> Fitness = new Dictionary<string, int>();
        /// <summary>比赛状态（0-100）：训练和比赛维持，长期只休息会生锈。</summary>
        public Dictionary<string, int> Sharpness = new Dictionary<string, int>();
        public Dictionary<string, int> Injuries = new Dictionary<string, int>();
        /// <summary>伤病开始日期与预计复出日期；恢复按真实日历日判断。</summary>
        public Dictionary<string, string> InjuryStart = new Dictionary<string, string>();
        public Dictionary<string, string> InjuryUntil = new Dictionary<string, string>();
        public Dictionary<string, int> Suspensions = new Dictionary<string, int>();
        public Dictionary<string, int> Appearances = new Dictionary<string, int>();
        /// <summary>本赛季出场数（赛季开始清空，用于青训承诺等赛季内统计）。</summary>
        public Dictionary<string, int> SeasonAppearances = new Dictionary<string, int>();
        public Dictionary<string, Attributes> PlayerEdits = new Dictionary<string, Attributes>();
        public Dictionary<string, int> PlayerOverall = new Dictionary<string, int>();
        public string TrainingPlan = "balanced";
        public int TacticalFamiliarity = 62;
        public string LastFormation = "4-3-3";
        public Dictionary<string, int> PlayerLastPlayed = new Dictionary<string, int>();
        public Dictionary<string, int> MissedRounds = new Dictionary<string, int>();
        public List<string> TransferRequests = new List<string>();
        public Dictionary<string, int> Potential = new Dictionary<string, int>();
        public List<string> Unhappy = new List<string>();
        public List<Player> TransfersIn = new List<Player>();
        public List<string> TransfersOut = new List<string>();
        public Dictionary<string, List<Player>> WorldAdditions = new Dictionary<string, List<Player>>();
        public List<Player> FreeAgents = new List<Player>();
        public List<TransferRecord> TransferLog = new List<TransferRecord>();
        public Dictionary<string, NegotiationState> Negotiations = new Dictionary<string, NegotiationState>();
        public List<LoanRecord> Loans = new List<LoanRecord>();
        public List<Scout> Scouts = new List<Scout>();
        public List<Scout> ScoutCandidates = new List<Scout>();
        public List<Player> ScoutProspects = new List<Player>();
        public int WageBudget = 0;
        public int YouthLevel = 1;
        public List<Player> Youth = new List<Player>();
        public int GateRevenue = 0;
        public int SeasonTicketRevenue = 0;
        public int BudgetRequestUsedSeason = 0;
        public int WageRequestUsedSeason = 0;
        public int FanDayRound = -99;
        public int FanBlockSeason = 0;
        public int WinStreakMilestone = 0;
        public int LossStreakMilestone = 0;
        public bool Sacked;
        public string SackedReason = "";
        public int SackedSeason;
        public int SackedRound;
        public string SackedDate = "";
        public int ScoutMissionRound = -1;
        public string ScoutOpponent = "";
        public string ScoutAdvice = "";
        public bool ScoutCorrect;
        public bool ScoutAdopted;
        /// <summary>最近一次赛前分析采纳/拒绝获得教练组信任的轮次，防止反复点击刷信任。</summary>
        public int ScoutTrustRound = -1;
        public string PromisedPlayerId = "";
        public int PromiseRound = -1;
        public List<ClubMessage> Messages = new List<ClubMessage>();
        /// <summary>人际关系状态：只保存玩家队里的核心演员（球员/队长）。</summary>
        public Dictionary<string, ActorState> Actors = new Dictionary<string, ActorState>();
        public string CaptainId = "";
        /// <summary>玩家队上一轮实际首发的 11 人（关系系统按真实出场判断）。</summary>
        public List<string> LastLineup = new List<string>();
        /// <summary>每支球队上一场比赛的实际出场名单（含替补），用于轮换和出场统计。</summary>
        public Dictionary<string, List<string>> LastAppeared = new Dictionary<string, List<string>>();
        /// <summary>每日动态事件（按日期排序，最新在前）。</summary>
        public List<DayEvent> DayEvents = new List<DayEvent>();
        /// <summary>上次生成动态的日期，避免重复生成。</summary>
        public string EventCursor = "";
        /// <summary>本轮新生成、还没看过的事件数。</summary>
        public int UnreadEvents;
        public List<BoardPromise> BoardPromises = new List<BoardPromise>();
        public List<Faction> Factions = new List<Faction>();
        /// <summary>教练组信任：影响分析师准确率、训练效果和年轻人的成长。</summary>
        public int CoachTrust = 55;
        public List<SponsorOffer> SponsorOffers = new List<SponsorOffer>();
        public SponsorOffer Sponsor;
        public EuropeState Europe;
        public CupState Cup;
        /// <summary>最近一次国际比赛日窗口：轮次与本次被征召的自家球员。</summary>
        public int InternationalRound = 0;
        public bool InternationalPending = false;
        public List<InternationalCallup> InternationalDuty = new List<InternationalCallup>();
        public List<string> InternationalLines = new List<string>();
        public List<AiTransfer> AiTransfers = new List<AiTransfer>();
        public List<NewsArticle> NewsArticles = new List<NewsArticle>();
        public Dictionary<string, int> AiBudgets = new Dictionary<string, int>();
        public Dictionary<string, int> AiWageBudgets = new Dictionary<string, int>();
        public Dictionary<string, List<Player>> AiYouth = new Dictionary<string, List<Player>>();
        public Dictionary<string, SponsorOffer> AiSponsors = new Dictionary<string, SponsorOffer>();
        public Dictionary<string, string> TeamLeagueOverrides = new Dictionary<string, string>();
        public int TvRevenue;
        public int TransferSpend;
        public int TransferIncome;
        public int AgentFees;
        public int SigningBonuses;
        public int SponsorIncome;
    }

    /* ------------------------------------------------------------------ */
    /* 人际关系                                                            */
    /* ------------------------------------------------------------------ */

    /// <summary>一条具体诉求：出场时间、位置、合同、战术、待遇……</summary>
    public class Grievance
    {
        public string Type = "minutes";
        public int Pressure;
        public int Since;
        public bool Public;
        public string Note = "";
    }

    /// <summary>一条关系记忆：玩家做过什么、球员记不记得。</summary>
    public class RelationshipMemory
    {
        public int Round;
        public string Type = "";
        public int Delta;
        public string Note = "";
    }

    /// <summary>一个“会跟主教练打交道的人”：球员、队长（以后还有经纪人/董事会/球迷/媒体）。</summary>
    public class ActorState
    {
        public string Id = "";
        public string Kind = "player";
        public int Trust = 50;
        public int Respect = 50;
        public int Patience = 100;
        /// <summary>行动等级 0-6，阶段一最多到 3（经纪人放话）。</summary>
        public int Level;
        public int LevelRound;
        public bool Public;
        public int PromisedRound = -1;
        public int BrokenPromises;
        /// <summary>安抚带来的临时缓冲，每周衰减。</summary>
        public int Comfort;
        public int LastTalkRound = -99;
        public List<Grievance> Grievances = new List<Grievance>();
        public List<RelationshipMemory> Memories = new List<RelationshipMemory>();
    }

    /// <summary>每日动态的一条事件：可只是通知，也可以带 1-2 个可点击的处理选项。</summary>
    public class DayEvent
    {
        public string Id = "";
        public string Date = "";
        public int Round;
        /// <summary>player / agent / media / board / fans / staff / interest / faction / neutral</summary>
        public string Type = "neutral";
        public int Severity = 1;
        public string ActorId = "";
        public string Title = "";
        public string Body = "";
        public bool Resolved;
        public string Chosen = "";
        public List<EventOption> Options = new List<EventOption>();
    }

    public class EventOption
    {
        public string Key = "";
        public string Label = "";

        public EventOption() { }

        public EventOption(string key, string label) { Key = key; Label = label; }
    }

    /// <summary>董事会承诺：赛季目标、培养年轻人、下一轮必胜等，到期兑现/失约影响信心。</summary>
    public class BoardPromise
    {
        public string Type = "";
        public string Description = "";
        public int Target;
        public int Progress;
        public int CreatedRound;
        public int DueRound = 38;
        public string Status = "open";
        public int Reward = 4;
        public int Penalty = 5;
    }

    /// <summary>更衣室派系：按国籍/地域分成 2-3 拨人，派系领袖的不满会传染。</summary>
    public class Faction
    {
        public string Name = "";
        public List<string> MemberIds = new List<string>();
        public string LeaderId = "";
        public int Cohesion = 60;
    }

    public class NewsArticle
    {
        public string Id;
        public string Source;
        public string Title;
        /// <summary>兼容旧存档的纯文本正文；新文章同时保存分段。</summary>
        public string Body;
        public string Deck;
        public string Byline;
        public string Category;
        public string Tone;
        public string ClubId;
        public string HomeId;
        public string AwayId;
        public string OpponentId;
        public string FixtureKey;
        public string Competition;
        public int Season;
        public int Round;
        public string Date;
        public int Importance;
        public bool Read;
        public List<string> Paragraphs = new List<string>();
        public List<NewsQuote> Quotes = new List<NewsQuote>();
        public List<NewsComment> Comments = new List<NewsComment>();
    }

    /// <summary>赛后发布会或评论席上的一句话。</summary>
    public class NewsQuote
    {
        public string Speaker;
        public string Role;
        public string Text;
        public string TeamId;
    }

    /// <summary>球迷评论：名称、账号、支持球队、内容和点赞数。</summary>
    public class NewsComment
    {
        public string Author;
        public string Handle;
        public string ClubId;
        public string Badge;
        public string Text;
        public int Likes;
    }

    public class AiTransfer
    {
        public string PlayerId;
        public string FromId;
        public string ToId;
        public double Fee;
        public int Season;
        public int Round;
    }

    public class EuropeState
    {
        public bool Active;
        public List<string> TeamIds = new List<string>();
        public List<Fixture> Fixtures = new List<Fixture>();
        public int CompletedMatchdays;
        public bool Finished;
        public List<Fixture> Knockout = new List<Fixture>();
        public int KnockoutStage;
        public bool LeagueFinished;
        public bool UserAlive = true;
        public string Champion;
    }

    public class CupState
    {
        public bool Active;
        public string Name;
        public List<string> TeamIds = new List<string>();
        public List<string> ByeIds = new List<string>();
        public List<Fixture> Fixtures = new List<Fixture>();
        public List<Fixture> Replays = new List<Fixture>();
        public int Stage = 1;
        public bool UserAlive;
        public bool Finished;
        public string Champion;
    }

    /// <summary>一次国际比赛日窗口里的征召记录（只保存球员与摘要，正文在新闻/邮件里）。</summary>
    public class InternationalCallup
    {
        public string PlayerId;
        public string PlayerName;
        public string TeamId;
        public string Nation;
        public int Minutes;
        public int Goals;
        /// <summary>归队时需要扣掉的体能。</summary>
        public int Fatigue;
        /// <summary>国家队期间受伤的缺阵轮次，0 表示健康归队。</summary>
        public int InjuryWeeks;
    }

    public class SponsorOffer
    {
        public string Id;
        public string Name;
        public int Fixed;
        public string Condition;
        public int TargetRank;
        public int Bonus;
        public int Penalty;
        public string Description;
    }

    public class NegotiationState
    {
        public double Floor;
        public double Counter;
        public int Rounds;
        public bool Dead;
        /// <summary>谈判开始时球员所属俱乐部；旧存档可能为空。</summary>
        public string FromTeamId;
    }

    public class TransferRecord
    {
        public int Season;
        public int Round;
        public bool Incoming;
        public string PlayerName;
        public string Club;
        public double Fee;
        public string Kind = "transfer";
    }

    public class LoanRecord
    {
        public string PlayerId;
        public string PlayerName;
        public string ParentTeamId;
        public string LoanTeamId;
        public double Fee;
        public double WageShare;
        public double BuyOption;
        public int StartSeason;
        public int EndSeason;
        public bool WasPurchased;
    }

    public class Scout
    {
        public string Id;
        public string Name;
        public string Region;
        public int Level;
        public double Wage;
        public int AssignmentRounds;
        public string Specialty;
    }

    public class SaleOffer
    {
        public string PlayerId;
        public string BuyerId;
        public double Fee;
        public double MaxFee;
        public bool Dead;
        public int Round;
    }

    public class ClubMessage
    {
        public string Id;
        public string From;
        public string Role;
        public string Subject;
        public string Body;
        public int Season;
        public int Round;
        public bool Read;
        public string Kind;
    }

    /* ------------------------------------------------------------------ */
    /* 比赛模型                                                            */
    /* ------------------------------------------------------------------ */

    public class MatchEvent
    {
        public int Minute;
        public string Type;
        public string TeamId;
        public string PlayerId;
        public string AssistId;
        public double Xg;
        public string Text;
        public Scene Scene;
    }

    public class Scene
    {
        public string Kind;
        public List<PointF> BallPath = new List<PointF>();
        public List<ScenePlayer> Players = new List<ScenePlayer>();
        public PointF Shot;
    }

    public class ScenePlayer
    {
        public string TeamId;
        public string Role;
        public float X;
        public float Y;
    }

    /// <summary>一次暂停指挥：类型决定选项，选项由比赛状态机解释。</summary>
    public class PendingDecision
    {
        public int Minute;
        public int AttackerIndex;
        public string Kind;
        public double Xg;
        public string Side;
        public string ShooterId;
        public string ShooterName;
        public string KeeperId;
        public string AttackerName;

        /// <summary>shot / var / tired / card，不同比赛抽到的类型不一样。</summary>
        public string Type = "shot";
        public string Title = "";
        public string Subtitle = "";
        public List<DecisionOption> Options = new List<DecisionOption>();

        /* VAR 复核用：等球员落位后再结算这个进球 */
        public bool GoalPending;
        public string GoalAssistId;

        /* 体能事件用 */
        public string OutId;
        public string OutName;
        public string InId;
        public string InName;
    }

    public class DecisionOption
    {
        public string Key;
        public string Label;
        public string Hint;

        public DecisionOption() { }

        public DecisionOption(string key, string label, string hint)
        {
            Key = key; Label = label; Hint = hint;
        }
    }

    public class MatchStats
    {
        public int PossessionHome;
        public int ShotsHome;
        public int ShotsAway;
        public int OnTargetHome;
        public int OnTargetAway;
        public double XgHome;
        public double XgAway;
        public int CornersHome;
        public int CornersAway;
        public int CardsHome;
        public int CardsAway;
    }

    public class MatchResultData
    {
        public string HomeId;
        public string AwayId;
        public int HomeGoals;
        public int AwayGoals;
        public List<MatchEvent> Events = new List<MatchEvent>();
        public MatchStats Stats = new MatchStats();
        public List<string> HomeLineup = new List<string>();
        public List<string> AwayLineup = new List<string>();
        /// <summary>本场首发的 11 人，用于"承诺首发"等判定。</summary>
        public List<string> HomeStarted = new List<string>();
        public List<string> AwayStarted = new List<string>();
        /// <summary>本场所有出场球员：首发 + 替补登场，被换下/红牌球员也保留。</summary>
        public List<string> HomeAppeared = new List<string>();
        public List<string> AwayAppeared = new List<string>();
        public string Weather = "晴";
        public string Referee = "正常";
    }

    /* ------------------------------------------------------------------ */
    /* 小工具                                                              */
    /* ------------------------------------------------------------------ */

    public static class UiColor
    {
        public static Color Parse(string hex, Color fallback)
        {
            if (string.IsNullOrEmpty(hex)) return fallback;
            try
            {
                return ColorTranslator.FromHtml(hex);
            }
            catch
            {
                return fallback;
            }
        }

        public static Color Alpha(Color color, int alpha)
        {
            return Color.FromArgb(Math.Max(0, Math.Min(255, alpha)), color.R, color.G, color.B);
        }

        public static Color Mix(Color a, Color b, double amount)
        {
            amount = Math.Max(0, Math.Min(1, amount));
            return Color.FromArgb(
                (int)(a.R + (b.R - a.R) * amount),
                (int)(a.G + (b.G - a.G) * amount),
                (int)(a.B + (b.B - a.B) * amount));
        }
    }

    public static class TextUtil
    {
        public static string Short(string text, int max)
        {
            if (string.IsNullOrEmpty(text)) return "";
            if (text.Length <= max) return text;
            return text.Substring(0, Math.Max(1, max - 1)) + "…";
        }

        public static string Money(int millions)
        {
            return "€" + millions.ToString(CultureInfo.InvariantCulture) + "M";
        }

        public static string Money(double millions)
        {
            if (millions >= 1000) return "€" + (millions / 1000).ToString("0.00") + "B";
            if (millions >= 100) return "€" + Math.Round(millions) + "M";
            if (millions < 1) return "€" + Math.Round(millions * 1000) + "K";
            return "€" + millions.ToString("0.0") + "M";
        }

        public static string Ordinal(int n)
        {
            return "第 " + n.ToString(CultureInfo.InvariantCulture);
        }

        public static string DateCn(DateTime date)
        {
            return date.Month + "月" + date.Day + "日";
        }

        public static string DateLong(DateTime date)
        {
            string[] week = { "周日", "周一", "周二", "周三", "周四", "周五", "周六" };
            return date.Month + "月" + date.Day + "日 · " + week[(int)date.DayOfWeek];
        }
    }
}
