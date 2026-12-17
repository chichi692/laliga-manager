using System;
using System.Collections.Generic;
using System.Linq;

namespace FiveLeagues
{
    /// <summary>
    /// 赛季日历：统一管理联赛、杯赛、欧战的比赛日。
    /// 负责三件事：
    ///  1. 给每项赛事一个固定的日期锚点（联赛周末、杯赛/欧战周中）；
    ///  2. 杯赛/欧战周里把参赛球队的联赛提前到周五，避免三天两赛；
    ///  3. 按两场比赛之间的真实天数计算休息日，供体能恢复使用。
    /// </summary>
    public static class SeasonCalendar
    {
        public static readonly string[] WeekdayNames = { "周日", "周一", "周二", "周三", "周四", "周五", "周六" };

        /// <summary>国内杯赛五轮分别挂在第 7/14/24/32/36 轮之后的周中。</summary>
        private static readonly int[] CupAnchors = { 7, 14, 24, 32, 36 };

        /// <summary>欧冠联赛阶段 8 轮。</summary>
        private static readonly int[] EuropeAnchors = { 3, 7, 11, 15, 19, 23, 27, 31 };

        /// <summary>欧冠附加赛、1/8 决赛、1/4 决赛、半决赛、决赛。</summary>
        private static readonly int[] KnockoutAnchors = { 33, 35, 36, 37, 38 };

        /// <summary>赛季中段安排的周中联赛轮次（真实联赛一年会有若干个周中轮次）。</summary>
        private static readonly int[] MidweekLeagueRounds = { 10, 17, 21, 29, 34 };

        public static bool IsMidweekLeagueRound(int round)
        {
            return Array.IndexOf(MidweekLeagueRounds, round) >= 0;
        }

        public static DateTime CupTieDate(SaveGame save, int stage)
        {
            int index = Math.Max(0, Math.Min(CupAnchors.Length - 1, stage - 1));
            return Career.RoundDate(save, CupAnchors[index]).AddDays(3);
        }

        public static DateTime EuropeMatchdayDate(SaveGame save, int matchday)
        {
            int index = Math.Max(0, Math.Min(EuropeAnchors.Length - 1, matchday - 1));
            DateTime date = Career.RoundDate(save, EuropeAnchors[index]).AddDays(3);
            // 圣诞新年期间没有欧战：提前一周，避免和节礼日联赛撞车。
            if (IsHoliday(date)) date = date.AddDays(-7);
            return date;
        }

        public static DateTime EuropeKnockoutDate(SaveGame save, int stage)
        {
            int index = Math.Max(0, Math.Min(KnockoutAnchors.Length - 1, stage - 1));
            DateTime date = Career.RoundDate(save, KnockoutAnchors[index]).AddDays(3);
            if (IsHoliday(date)) date = date.AddDays(-7);
            return date;
        }

        private static bool IsHoliday(DateTime date)
        {
            return (date.Month == 12 && date.Day >= 20) || (date.Month == 1 && date.Day <= 3);
        }

        /// <summary>某队在这一天是否已经有欧冠比赛（用于给杯赛让路）。</summary>
        public static bool HasEuropeGame(SaveGame save, string teamId, DateTime date)
        {
            if (save == null || save.Europe == null || string.IsNullOrEmpty(teamId)) return false;
            foreach (Fixture tie in save.Europe.Fixtures)
                if (tie != null && tie.Involves(teamId) && SameDay(tie.Date, date)) return true;
            if (save.Europe.Knockout != null)
                foreach (Fixture tie in save.Europe.Knockout)
                    if (tie != null && tie.Involves(teamId) && SameDay(tie.Date, date)) return true;
            return false;
        }

        private static bool SameDay(string text, DateTime date)
        {
            DateTime parsed;
            return !string.IsNullOrEmpty(text) && DateTime.TryParse(text, out parsed) && parsed.Date == date.Date;
        }

        /// <summary>
        /// 从候选日开始寻找一个双方都没有比赛、且与任何已有比赛至少间隔 minRestDays 天的日期。
        /// 同时检查联赛、杯赛、重赛、欧冠和已经生成的新一轮对阵。
        /// </summary>
        public static DateTime EarliestAvailableDate(SaveGame save, IEnumerable<string> teamIds, DateTime earliest, int minRestDays)
        {
            if (minRestDays < 1) minRestDays = 1;
            HashSet<string> teams = new HashSet<string>(StringComparer.Ordinal);
            if (teamIds != null)
                foreach (string id in teamIds)
                    if (!string.IsNullOrEmpty(id)) teams.Add(id);
            if (teams.Count == 0) return earliest.Date;

            for (int offset = 0; offset < 60; offset++)
            {
                DateTime candidate = earliest.Date.AddDays(offset);
                bool available = true;
                foreach (Fixture fixture in AllFixtures(save))
                {
                    if (fixture == null || (!teams.Contains(fixture.HomeId) && !teams.Contains(fixture.AwayId))) continue;
                    DateTime date;
                    if (string.IsNullOrEmpty(fixture.Date) || !DateTime.TryParse(fixture.Date, out date)) continue;
                    if (Math.Abs((candidate.Date - date.Date).TotalDays) < minRestDays)
                    {
                        available = false;
                        break;
                    }
                }
                if (available) return candidate;
            }
            return earliest.Date;
        }

        public static string WeekdayLabel(DateTime date)
        {
            return WeekdayNames[(int)date.DayOfWeek];
        }

        /* ------------------------------------------------------------------ */
        /* 联赛改期                                                            */
        /* ------------------------------------------------------------------ */

        /// <summary>
        /// 全季排期：赛季开始时先按轮次基准日排一遍，之后每轮开始前再细化。
        /// </summary>
        public static void ApplySeason(SaveGame save)
        {
            if (save.Fixtures == null || save.RoundDates == null) return;
            int total = save.Fixtures.Count == 0 ? 0 : save.Fixtures.Max(f => f.Round);
            for (int round = 1; round <= total; round++)
                RefreshRound(save, round);
        }

        /// <summary>
        /// 细化某一轮：参考杯赛/欧战的实际赛程，把有周中比赛的球队的联赛改到别的日子。
        /// </summary>
        public static void RefreshRound(SaveGame save, int round)
        {
            if (save == null || save.Fixtures == null) return;
            List<Fixture> fixtures = save.Fixtures.Where(f => f.Round == round && !f.Played).ToList();
            if (fixtures.Count == 0) return;
            if (round < 1 || round > save.RoundDates.Count) return;

            DateTime baseDate = Career.RoundDate(save, round);
            Dictionary<string, List<KeyValuePair<DateTime, string>>> midweek = MidweekIndex(save);
            bool midweekRound = IsMidweekLeagueRound(round);
            int[] offsets = midweekRound ? new int[] { 0, 1, 2 } : new int[] { 0, 1, -1, 2 };
            // 圣诞新年档期不折腾：节礼日 / 跨年赛程本来就密集，保持固定日期。
            bool holiday = (baseDate.Month == 12 && baseDate.Day >= 20) || (baseDate.Month == 1 && baseDate.Day <= 3);

            foreach (Fixture fixture in fixtures)
            {
                if (fixture.Postponed) continue;
                DateTime chosen = baseDate;
                string source = "";
                int baseGap = MinGap(midweek, fixture, baseDate, out source);
                bool clash = baseGap <= 1;
                if (!midweekRound && (clash || (!holiday && baseGap < 4)))
                {
                    int bestGap = baseGap;
                    DateTime bestDate = baseDate;
                    string bestSource = source;
                    foreach (int offset in offsets)
                    {
                        if (offset == 0) continue;
                        DateTime candidate = baseDate.AddDays(offset);
                        if (!PlayableDate(save, round, candidate)) continue;
                        string candidateSource;
                        int gap = MinGap(midweek, fixture, candidate, out candidateSource);
                        if (gap > bestGap)
                        {
                            bestGap = gap;
                            bestDate = candidate;
                            bestSource = candidateSource;
                        }
                    }
                    chosen = bestDate;
                    source = bestSource;
                }

                if (chosen.Date == baseDate.Date)
                {
                    fixture.Note = midweekRound ? "周中轮次" : "";
                }
                else
                {
                    string reason = string.IsNullOrEmpty(source) ? "赛程调整" : source;
                    fixture.Note = "改期 · " + WeekdayLabel(chosen) + "（" + reason + "）";
                }
                fixture.Date = chosen.ToString("yyyy-MM-dd");
            }
        }

        /// <summary>改期候选日：和相邻轮次至少隔三天，也不能排在圣诞节和元旦。</summary>
        private static bool PlayableDate(SaveGame save, int round, DateTime candidate)
        {
            if (candidate.Month == 12 && (candidate.Day == 24 || candidate.Day == 25)) return false;
            if (candidate.Month == 1 && candidate.Day == 1) return false;
            if (round > 1 && (candidate.Date - Career.RoundDate(save, round - 1)).TotalDays < 3) return false;
            int total = save.Fixtures.Count == 0 ? 0 : save.Fixtures.Max(f => f.Round);
            if (round < total && (Career.RoundDate(save, round + 1) - candidate.Date).TotalDays < 3) return false;
            return true;
        }

        /// <summary>每支球队的周中比赛日期（杯赛、欧冠、淘汰赛），用于判断哪天不该踢联赛。</summary>
        private static Dictionary<string, List<KeyValuePair<DateTime, string>>> MidweekIndex(SaveGame save)
        {
            Dictionary<string, List<KeyValuePair<DateTime, string>>> index =
                new Dictionary<string, List<KeyValuePair<DateTime, string>>>();
            if (save.Cup != null)
            {
                foreach (Fixture tie in save.Cup.Fixtures) AddDate(index, tie, "杯赛");
                if (save.Cup.Replays != null)
                    foreach (Fixture replay in save.Cup.Replays) AddDate(index, replay, "杯赛");
            }
            if (save.Europe != null)
            {
                foreach (Fixture tie in save.Europe.Fixtures) AddDate(index, tie, "欧战");
                if (save.Europe.Knockout != null)
                    foreach (Fixture tie in save.Europe.Knockout) AddDate(index, tie, "欧战");
            }
            return index;
        }

        private static void AddDate(Dictionary<string, List<KeyValuePair<DateTime, string>>> index, Fixture fixture, string source)
        {
            DateTime date;
            if (fixture == null || string.IsNullOrEmpty(fixture.Date)) return;
            if (!DateTime.TryParse(fixture.Date, out date)) return;
            AddTo(index, fixture.HomeId, date, source);
            AddTo(index, fixture.AwayId, date, source);
        }

        private static void AddTo(Dictionary<string, List<KeyValuePair<DateTime, string>>> index, string teamId, DateTime date, string source)
        {
            if (string.IsNullOrEmpty(teamId)) return;
            List<KeyValuePair<DateTime, string>> dates;
            if (!index.TryGetValue(teamId, out dates))
            {
                dates = new List<KeyValuePair<DateTime, string>>();
                index[teamId] = dates;
            }
            foreach (KeyValuePair<DateTime, string> entry in dates)
                if (entry.Key.Date == date.Date) return;
            dates.Add(new KeyValuePair<DateTime, string>(date.Date, source));
        }

        /// <summary>两队在候选日期与最近一场周中比赛相隔的最少天数。</summary>
        private static int MinGap(Dictionary<string, List<KeyValuePair<DateTime, string>>> index, Fixture fixture,
            DateTime candidate, out string source)
        {
            string homeSource;
            string awaySource;
            int home = GapFor(index, fixture.HomeId, candidate, out homeSource);
            int away = GapFor(index, fixture.AwayId, candidate, out awaySource);
            if (home <= away) { source = homeSource; return home; }
            source = awaySource;
            return away;
        }

        private static int GapFor(Dictionary<string, List<KeyValuePair<DateTime, string>>> index, string teamId,
            DateTime candidate, out string source)
        {
            source = "";
            List<KeyValuePair<DateTime, string>> dates;
            if (string.IsNullOrEmpty(teamId) || !index.TryGetValue(teamId, out dates)) return 99;
            int best = 99;
            foreach (KeyValuePair<DateTime, string> entry in dates)
            {
                int gap = Math.Abs((candidate.Date - entry.Key.Date).Days);
                if (gap >= best) continue;
                best = gap;
                source = entry.Value;
            }
            return best;
        }

        /* ------------------------------------------------------------------ */
        /* 休息天数                                                            */
        /* ------------------------------------------------------------------ */

        /// <summary>
        /// 某队在指定比赛日之前休息了几天；用于体能恢复。
        /// 直接比较 ISO 日期字符串，避免每场比赛反复解析日期。
        /// </summary>
        public static int RestDays(SaveGame save, string teamId, string dateText)
        {
            if (save == null || string.IsNullOrEmpty(teamId) || string.IsNullOrEmpty(dateText)) return 7;
            string previous = null;
            foreach (Fixture fixture in AllFixtures(save))
            {
                if (fixture == null || !fixture.Involves(teamId)) continue;
                string date = fixture.Date;
                if (string.IsNullOrEmpty(date)) continue;
                if (string.CompareOrdinal(date, dateText) >= 0) continue;
                if (previous == null || string.CompareOrdinal(date, previous) > 0) previous = date;
            }
            if (previous == null) return 7;
            DateTime from;
            DateTime to;
            if (!DateTime.TryParse(previous, out from) || !DateTime.TryParse(dateText, out to)) return 7;
            int days = (int)Math.Round((to.Date - from.Date).TotalDays);
            if (days < 0) days = 0;
            if (days > 21) days = 21;
            return days;
        }

        public static IEnumerable<Fixture> AllFixtures(SaveGame save)
        {
            if (save.Fixtures != null)
                foreach (Fixture fixture in save.Fixtures) yield return fixture;
            if (save.Cup != null)
            {
                if (save.Cup.Fixtures != null)
                    foreach (Fixture fixture in save.Cup.Fixtures) yield return fixture;
                if (save.Cup.Replays != null)
                    foreach (Fixture fixture in save.Cup.Replays) yield return fixture;
            }
            if (save.Europe != null)
            {
                if (save.Europe.Fixtures != null)
                    foreach (Fixture fixture in save.Europe.Fixtures) yield return fixture;
                if (save.Europe.Knockout != null)
                    foreach (Fixture fixture in save.Europe.Knockout) yield return fixture;
            }
        }

        /// <summary>体能恢复系数：休息越久恢复越多，三天两赛只能恢复到一半左右。</summary>
        public static double RecoveryFactor(int restDays)
        {
            if (restDays >= 6) return 1.0;
            if (restDays >= 5) return 0.9;
            if (restDays >= 4) return 0.78;
            if (restDays == 3) return 0.62;
            if (restDays == 2) return 0.45;
            return 0.32;
        }

        public static string RestLabel(SaveGame save, string teamId, Fixture fixture)
        {
            if (fixture == null) return "";
            int rest = RestDays(save, teamId, fixture.Date);
            return rest >= 21 ? "长时间休整" : "休息 " + rest + " 天";
        }
    }
}
