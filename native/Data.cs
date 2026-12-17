using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace FiveLeagues
{
    public static class Data
    {
        public static World LoadWorld()
        {
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;

            string json = null;
            Assembly assembly = Assembly.GetExecutingAssembly();
            using (Stream stream = assembly.GetManifestResourceStream("world.json"))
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
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "world.json"),
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "data", "world.json"),
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "native", "data", "world.json")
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
                throw new InvalidOperationException("缺少内置球队数据 world.json");

            World world = serializer.Deserialize<World>(json);
            if (world == null || world.Teams == null || world.Teams.Count == 0)
                throw new InvalidOperationException("球队数据损坏");
            SecondDivisions.Add(world);
            world.Index();
            return world;
        }
    }

    public static class Storage
    {
        // 启动配置（settings.json）始终放在本机用户目录；账号和存档的根目录可以切换。
        public static readonly string BootRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FiveLeaguesManager");

        public static string BaseRoot = BootRoot;

        public static string Root = BaseRoot;
        public static string CurrentUser = "游客";

        private static string SavePath { get { return Path.Combine(Root, "career.json"); } }
        private static string BackupPath { get { return Path.Combine(Root, "career.backup.json"); } }

        public static bool HasLegacySave()
        {
            return File.Exists(Path.Combine(BaseRoot, "career.json"));
        }

        public static void SetAccount(string username)
        {
            CurrentUser = username;
            Root = Path.Combine(BaseRoot, "users", SafeKey(username));
            Directory.CreateDirectory(Root);
            string legacy = Path.Combine(BaseRoot, "career.json");
            if (!File.Exists(SavePath) && File.Exists(legacy))
            {
                try { File.Copy(legacy, SavePath); } catch { }
            }
        }

        public static void SetGuest()
        {
            CurrentUser = "游客";
            Root = BaseRoot;
        }

        /// <summary>数据根目录切换后，把当前登录账号的存档指针重新指向新目录。</summary>
        public static void RefreshRootForCurrentUser()
        {
            if (string.IsNullOrEmpty(CurrentUser) || CurrentUser == "游客") SetGuest();
            else SetAccount(CurrentUser);
        }

        private static string SafeKey(string username)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(username ?? "guest"));
                StringBuilder builder = new StringBuilder();
                for (int i = 0; i < 8; i++) builder.Append(hash[i].ToString("x2"));
                return builder.ToString();
            }
        }

        public static bool HasSave()
        {
            return File.Exists(SavePath);
        }

        public static void Save(SaveGame save)
        {
            Directory.CreateDirectory(Root);
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            string json = serializer.Serialize(save);
            string temp = SavePath + ".tmp";
            try
            {
                File.WriteAllText(temp, json, Encoding.UTF8);
                if (TryLoad(temp) == null)
                    throw new InvalidOperationException("存档写入后校验失败");
                // 先保证新档可读，再轮转备份；损坏的主档不能覆盖已有的好备份。
                if (File.Exists(SavePath) && TryLoad(SavePath) != null)
                {
                    try { File.Copy(SavePath, BackupPath, true); }
                    catch { }
                }
                ReplaceFile(temp, SavePath);
            }
            finally
            {
                TryDelete(temp);
            }
        }

        private static void ReplaceFile(string temp, string target)
        {
            try
            {
                if (File.Exists(target)) File.Replace(temp, target, null);
                else File.Move(temp, target);
            }
            catch
            {
                File.Copy(temp, target, true);
                TryDelete(temp);
            }
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch { }
        }

        public static SaveGame Load()
        {
            SaveGame save = TryLoad(SavePath);
            if (save != null) return save;
            return TryLoad(BackupPath);
        }

        public static string SlotPath(int slot) { return Path.Combine(Root, "career-slot" + slot + ".json"); }
        public static bool SlotExists(int slot) { return File.Exists(SlotPath(slot)); }

        public static void SaveSlot(SaveGame save, int slot)
        {
            Directory.CreateDirectory(Root);
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            string path = SlotPath(slot);
            string temp = path + ".tmp";
            try
            {
                File.WriteAllText(temp, serializer.Serialize(save), Encoding.UTF8);
                if (TryLoad(temp) == null)
                    throw new InvalidOperationException("槽位写入后校验失败");
                if (File.Exists(path) && TryLoad(path) != null)
                {
                    try { File.Copy(path, path + ".backup", true); } catch { }
                }
                ReplaceFile(temp, path);
            }
            finally
            {
                TryDelete(temp);
            }
        }

        public static SaveGame LoadSlot(int slot)
        {
            string path = SlotPath(slot);
            SaveGame save = TryLoad(path);
            if (save != null) return save;
            return TryLoad(path + ".backup");
        }

        public static void DeleteSlot(int slot)
        {
            string path = SlotPath(slot);
            TryDelete(path);
            TryDelete(path + ".backup");
            TryDelete(path + ".tmp");
        }

        private static SaveGame TryLoad(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                serializer.MaxJsonLength = int.MaxValue;
                SaveGame save = serializer.Deserialize<SaveGame>(File.ReadAllText(path, Encoding.UTF8));
                if (save == null) return null;
                if (save.Tactics == null) save.Tactics = new Tactics();
                if (save.Fixtures == null) save.Fixtures = new List<Fixture>();
                if (save.RoundDates == null) save.RoundDates = new List<string>();
                if (save.Results == null) save.Results = new List<ResultRecord>();
                if (save.FormResults == null) save.FormResults = new List<ResultRecord>();
                if (save.Scorers == null) save.Scorers = new Dictionary<string, int>();
                if (save.Lineup == null) save.Lineup = new List<string>();
                if (save.News == null) save.News = new List<string>();
                if (save.Contracts == null) save.Contracts = new Dictionary<string, int>();
                // v2：合同改成「真实数据 + 合理估计」，旧存档里按哈希随机出来的合同要重算一次。
                if (save.Version < 2)
                {
                    save.Contracts.Clear();
                    save.Version = 2;
                }
                // v3：人际关系系统，旧存档里的「不高兴/申请离队」映射成行动等级。
                if (save.Version < 3)
                {
                    if (save.Unhappy != null && save.Actors != null)
                    {
                        foreach (string id in save.Unhappy)
                        {
                            ActorState actor = new ActorState();
                            actor.Id = id;
                            actor.Kind = "player";
                            actor.Level = 1;
                            actor.LevelRound = save.CurrentRound;
                            actor.Patience = 60;
                            Grievance grievance = new Grievance();
                            grievance.Type = "minutes";
                            grievance.Pressure = 60;
                            grievance.Since = save.CurrentRound;
                            actor.Grievances.Add(grievance);
                            save.Actors[id] = actor;
                        }
                    }
                    save.Version = 3;
                }
                if (save.Version < 4)
                {
                    save.EventCursor = "";
                    save.Version = 4;
                }
                if (string.IsNullOrEmpty(save.EventCursor) && save.RoundDates != null && save.RoundDates.Count > 0)
                    save.EventCursor = Career.RoundDate(save, Math.Max(1, save.CurrentRound)).ToString("yyyy-MM-dd");
                if (save.Assists == null) save.Assists = new Dictionary<string, int>();
                if (save.YellowCards == null) save.YellowCards = new Dictionary<string, int>();
                if (save.RedCards == null) save.RedCards = new Dictionary<string, int>();
                if (save.CleanSheets == null) save.CleanSheets = new Dictionary<string, int>();
                if (save.Wages == null) save.Wages = new Dictionary<string, double>();
                if (save.ReleaseClauses == null) save.ReleaseClauses = new Dictionary<string, double>();
                if (save.PlayerMorale == null) save.PlayerMorale = new Dictionary<string, int>();
                if (save.Fitness == null) save.Fitness = new Dictionary<string, int>();
                if (save.Sharpness == null) save.Sharpness = new Dictionary<string, int>();
                if (save.Injuries == null) save.Injuries = new Dictionary<string, int>();
                if (save.InjuryStart == null) save.InjuryStart = new Dictionary<string, string>();
                if (save.InjuryUntil == null) save.InjuryUntil = new Dictionary<string, string>();
                if (save.Suspensions == null) save.Suspensions = new Dictionary<string, int>();

                // v5：跨赛事战绩链、真实日期伤病、董事会下课状态。
                // 旧档的“伤停 N 轮”按当前轮次换算成预计复出日期，然后统一走日期制。
                if (save.Version < 5)
                {
                    DateTime referenceDate;
                    if (!DateTime.TryParse(save.CurrentDate, out referenceDate) &&
                        !DateTime.TryParse(save.StartDate, out referenceDate))
                        referenceDate = new DateTime(2026, 8, 15);
                    if (save.RoundDates != null && save.RoundDates.Count > 0)
                    {
                        int index = Math.Max(1, Math.Min(save.RoundDates.Count, save.CurrentRound));
                        DateTime roundDate;
                        if (DateTime.TryParse(save.RoundDates[index - 1], out roundDate) && roundDate > referenceDate)
                            referenceDate = roundDate;
                    }
                    if (string.IsNullOrEmpty(save.CurrentDate))
                        save.CurrentDate = referenceDate.ToString("yyyy-MM-dd");
                    foreach (KeyValuePair<string, int> pair in save.Injuries)
                    {
                        if (pair.Value <= 0) continue;
                        save.InjuryStart[pair.Key] = referenceDate.ToString("yyyy-MM-dd");
                        save.InjuryUntil[pair.Key] = referenceDate.AddDays(pair.Value * 7).ToString("yyyy-MM-dd");
                    }
                    save.Injuries.Clear();

                    if (save.FormResults.Count == 0 && save.Results.Count > 0)
                    {
                        foreach (ResultRecord result in save.Results)
                        {
                            if (result == null) continue;
                            ResultRecord record = new ResultRecord();
                            record.Round = result.Round;
                            record.OpponentId = result.OpponentId;
                            record.Home = result.Home;
                            record.GoalsFor = result.GoalsFor;
                            record.GoalsAgainst = result.GoalsAgainst;
                            record.Date = result.Date;
                            record.Competition = "联赛";
                            record.Stage = result.Round > 0 ? "第 " + result.Round + " 轮" : "";
                            record.Outcome = result.GoalsFor > result.GoalsAgainst ? "W" :
                                result.GoalsFor == result.GoalsAgainst ? "D" : "L";
                            save.FormResults.Add(record);
                        }
                    }

                    save.WinStreakMilestone = ClubEngine.CurrentStreak(save, "W");
                    save.LossStreakMilestone = ClubEngine.CurrentStreak(save, "L");
                    save.Version = 5;
                }
                if (string.IsNullOrEmpty(save.CurrentDate))
                {
                    DateTime fallbackDate;
                    if (!DateTime.TryParse(save.StartDate, out fallbackDate))
                        fallbackDate = new DateTime(2026, 8, 15);
                    if (save.RoundDates != null && save.RoundDates.Count > 0 && save.CurrentRound > 0)
                    {
                        int index = Math.Min(save.RoundDates.Count, save.CurrentRound);
                        DateTime roundDate;
                        if (DateTime.TryParse(save.RoundDates[index - 1], out roundDate))
                            fallbackDate = roundDate;
                    }
                    save.CurrentDate = fallbackDate.ToString("yyyy-MM-dd");
                }
                if (save.Appearances == null) save.Appearances = new Dictionary<string, int>();
                if (save.SeasonAppearances == null) save.SeasonAppearances = new Dictionary<string, int>();
                if (save.PlayerEdits == null) save.PlayerEdits = new Dictionary<string, Attributes>();
                if (save.PlayerOverall == null) save.PlayerOverall = new Dictionary<string, int>();
                if (string.IsNullOrEmpty(save.TrainingPlan)) save.TrainingPlan = "balanced";
                if (save.TacticalFamiliarity <= 0) save.TacticalFamiliarity = 62;
                if (string.IsNullOrEmpty(save.LastFormation)) save.LastFormation = save.Tactics != null ? save.Tactics.Formation : "4-3-3";
                if (save.PlayerLastPlayed == null) save.PlayerLastPlayed = new Dictionary<string, int>();
                if (save.MissedRounds == null) save.MissedRounds = new Dictionary<string, int>();
                if (save.TransferRequests == null) save.TransferRequests = new List<string>();
                if (save.Potential == null) save.Potential = new Dictionary<string, int>();
                if (save.Unhappy == null) save.Unhappy = new List<string>();
                if (save.TransfersIn == null) save.TransfersIn = new List<Player>();
                if (save.TransfersOut == null) save.TransfersOut = new List<string>();
                if (save.WorldAdditions == null) save.WorldAdditions = new Dictionary<string, List<Player>>();
                if (save.FreeAgents == null) save.FreeAgents = new List<Player>();
                if (save.TransferLog == null) save.TransferLog = new List<TransferRecord>();
                if (save.Negotiations == null) save.Negotiations = new Dictionary<string, NegotiationState>();
                if (save.Loans == null) save.Loans = new List<LoanRecord>();
                if (save.ScoutMissionRound < -1) save.ScoutMissionRound = -1;
                if (save.Scouts == null) save.Scouts = new List<Scout>();
                if (save.ScoutCandidates == null) save.ScoutCandidates = new List<Scout>();
                if (save.ScoutProspects == null) save.ScoutProspects = new List<Player>();
                if (save.Youth == null) save.Youth = new List<Player>();
                if (save.Messages == null) save.Messages = new List<ClubMessage>();
                if (save.SponsorOffers == null) save.SponsorOffers = new List<SponsorOffer>();
                if (save.AiTransfers == null) save.AiTransfers = new List<AiTransfer>();
                if (save.NewsArticles == null) save.NewsArticles = new List<NewsArticle>();
                for (int articleIndex = 0; articleIndex < save.NewsArticles.Count; articleIndex++)
                {
                    NewsArticle article = save.NewsArticles[articleIndex];
                    if (article == null) continue;
                    if (string.IsNullOrEmpty(article.Id))
                        article.Id = "legacy:" + save.Season + ":" + article.Round + ":" + articleIndex;
                    if (article.Paragraphs == null) article.Paragraphs = new List<string>();
                    if (article.Paragraphs.Count == 0 && !string.IsNullOrEmpty(article.Body))
                    {
                        string[] chunks = article.Body.Split(new string[] { "\n\n", "\r\n\r\n" }, StringSplitOptions.RemoveEmptyEntries);
                        foreach (string chunk in chunks) article.Paragraphs.Add(chunk.Trim());
                    }
                    if (article.Quotes == null) article.Quotes = new List<NewsQuote>();
                    if (article.Comments == null) article.Comments = new List<NewsComment>();
                    if (article.Season <= 0) article.Season = save.Season;
                    if (article.Date == null) article.Date = "";
                    if (article.Competition == null) article.Competition = "";
                    if (article.HomeId == null) article.HomeId = "";
                    if (article.AwayId == null) article.AwayId = "";
                    if (article.FixtureKey == null) article.FixtureKey = "";
                    if (article.Byline == null) article.Byline = "";
                    if (article.Deck == null) article.Deck = "";
                }
                if (save.AiBudgets == null) save.AiBudgets = new Dictionary<string, int>();
                if (save.AiWageBudgets == null) save.AiWageBudgets = new Dictionary<string, int>();
                if (save.AiYouth == null) save.AiYouth = new Dictionary<string, List<Player>>();
                if (save.AiSponsors == null) save.AiSponsors = new Dictionary<string, SponsorOffer>();
                if (save.TeamLeagueOverrides == null) save.TeamLeagueOverrides = new Dictionary<string, string>();
                if (save.TvRevenue < 0) save.TvRevenue = 0;
                if (save.TransferSpend < 0) save.TransferSpend = 0;
                if (save.TransferIncome < 0) save.TransferIncome = 0;
                if (save.AgentFees < 0) save.AgentFees = 0;
                if (save.SigningBonuses < 0) save.SigningBonuses = 0;
                if (save.SponsorIncome < 0) save.SponsorIncome = 0;
                if (save.Europe != null)
                {
                    if (save.Europe.TeamIds == null) save.Europe.TeamIds = new List<string>();
                    if (save.Europe.Fixtures == null) save.Europe.Fixtures = new List<Fixture>();
                    if (save.Europe.Knockout == null) save.Europe.Knockout = new List<Fixture>();
                }
                if (save.Cup != null)
                {
                    if (save.Cup.TeamIds == null) save.Cup.TeamIds = new List<string>();
                    if (save.Cup.ByeIds == null) save.Cup.ByeIds = new List<string>();
                    if (save.Cup.Fixtures == null) save.Cup.Fixtures = new List<Fixture>();
                    if (save.Cup.Replays == null) save.Cup.Replays = new List<Fixture>();
                }
                if (save.Actors == null) save.Actors = new Dictionary<string, ActorState>();
                if (save.DayEvents == null) save.DayEvents = new List<DayEvent>();
                if (save.BoardPromises == null) save.BoardPromises = new List<BoardPromise>();
                if (save.Factions == null) save.Factions = new List<Faction>();
                if (save.CoachTrust <= 0) save.CoachTrust = 55;
                if (save.LastLineup == null) save.LastLineup = new List<string>();
                if (save.LastAppeared == null) save.LastAppeared = new Dictionary<string, List<string>>();
                if (save.InternationalDuty == null) save.InternationalDuty = new List<InternationalCallup>();
                if (save.InternationalLines == null) save.InternationalLines = new List<string>();
                if (save.Fixtures != null)
                {
                    foreach (Fixture fixture in save.Fixtures)
                    {
                        if (fixture.Note == null) fixture.Note = "";
                        if (fixture.ReplayOf < -1) fixture.ReplayOf = -1;
                    }
                }
                if (save.Cup != null && save.Cup.Replays != null)
                {
                    foreach (Fixture replay in save.Cup.Replays)
                        if (replay.Note == null) replay.Note = "";
                }
                Career.RefreshPhase(save);
                return save;
            }
            catch
            {
                return null;
            }
        }

        public static void Delete()
        {
            try { if (File.Exists(SavePath)) File.Delete(SavePath); }
            catch { }
            try { if (File.Exists(BackupPath)) File.Delete(BackupPath); }
            catch { }
        }
    }
}
