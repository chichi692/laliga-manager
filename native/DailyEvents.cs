using System;
using System.Collections.Generic;
using System.Linq;

namespace FiveLeagues
{
    /// <summary>
    /// 每日动态：经纪人、媒体、董事会、球迷会、教练组、其他俱乐部和派系会隔一两天冒出来，
    /// 有些日子一次来好几条。事件按日期存档，可以带 1-2 个处理选项。
    /// 只给玩家俱乐部生成具体事件；AI 俱乐部的更衣室波动由 Relations 周结算和新闻覆盖。
    /// </summary>
    public static class DailyEvents
    {
        private static readonly string[] Flavor =
        {
            "训练课结束后，几名替补留下来加练射门，气氛不错。",
            "俱乐部宣布和当地学校合作，青训开放日来了 200 多个孩子。",
            "队医组提醒：本周训练负荷偏高，老将们需要多一天恢复。",
            "有球迷在训练基地外等了两个小时，只为要一张签名。",
            "教练组复盘了上一场比赛的录像，定位球防守被反复提到。",
            "更衣室里有人开玩笑说，下一场必须赢，不然要请全队吃饭。",
            "体育总监出现在训练场边，和主教练聊了十几分钟。",
            "一名小将第一次跟着一线队合练，训练结束后被队友起了外号。",
            "俱乐部官推发布了一段训练花絮，评论区都在催首发名单。",
            "对手的球探被拍到坐在看台上，记了整整两页笔记。"
        };

        /* ------------------------------------------------------------------ */
        /* 日期推进                                                            */
        /* ------------------------------------------------------------------ */

        public static void Reset(World world, SaveGame save)
        {
            save.DayEvents = new List<DayEvent>();
            save.UnreadEvents = 0;
            Fixture first = Career.UserFixture(save, 1);
            if (first == null) first = Career.NextUserFixture(save);
            save.EventCursor = first != null && !string.IsNullOrEmpty(first.Date) ? first.Date : save.StartDate;
        }

        /// <summary>在下一场比赛之前补齐从 EventCursor 到比赛前一天之间的每日动态。</summary>
        public static int Advance(World world, SaveGame save)
        {
            if (world == null || save == null) return 0;
            Fixture next = Career.NextUserFixture(save);
            if (next == null) return 0;
            DateTime from;
            if (!DateTime.TryParse(save.EventCursor, out from))
                from = Career.FixtureDate(save, next).AddDays(-7);
            DateTime to = Career.FixtureDate(save, next).AddDays(-1);
            if (from >= to) return 0;

            // 每个赛程间隔挑一天当“热闹的一天”，那天会一次冒出好几条。
            int span = (int)(to.Date - from.Date).TotalDays;
            List<string> busyDays = new List<string>();
            if (span >= 2)
            {
                Rng busyRng = new Rng(ClubEngine.Hash("busy:" + save.Season + ":" + from.ToString("yyyy-MM-dd") + ":" + save.TeamId));
                busyDays.Add(from.AddDays(1 + busyRng.Next(span)).ToString("yyyy-MM-dd"));
                if (span >= 10) busyDays.Add(from.AddDays(1 + busyRng.Next(span)).ToString("yyyy-MM-dd"));
            }

            int count = 0;
            for (DateTime day = from.AddDays(1); day <= to; day = day.AddDays(1))
                count += GenerateDay(world, save, day, busyDays.Contains(day.ToString("yyyy-MM-dd")));
            save.EventCursor = to.ToString("yyyy-MM-dd");
            save.UnreadEvents += count;
            // 同一天里重要的（严重度高）排在前面，方便一眼看到。
            save.DayEvents = save.DayEvents
                .OrderByDescending(e => e.Date)
                .ThenByDescending(e => e.Severity)
                .ToList();
            while (save.DayEvents.Count > 300) save.DayEvents.RemoveAt(save.DayEvents.Count - 1);
            return count;
        }

        /* ------------------------------------------------------------------ */
        /* 生成                                                                */
        /* ------------------------------------------------------------------ */

        private static int GenerateDay(World world, SaveGame save, DateTime date, bool busy)
        {
            Team team = world.Team(save.TeamId);
            if (team == null) return 0;
            foreach (Player player in team.Players)
                Relations.Ensure(save, player, team);

            Rng rng = new Rng(ClubEngine.Hash("daily:" + save.Season + ":" + date.ToString("yyyy-MM-dd") + ":" + save.TeamId));
            int count;
            if (busy) count = 2 + rng.Next(4);              // 热闹的一天：2-5 条
            else count = rng.NextDouble() < 0.42 ? 1 : 0;   // 平时一两天一条

            List<DayEvent> candidates = new List<DayEvent>();
            DayEvent playerEvent = MakePlayerComplaint(world, save, date, rng);
            if (playerEvent != null) candidates.Add(playerEvent);
            DayEvent agentEvent = MakeAgentCall(world, save, date, rng);
            if (agentEvent != null) candidates.Add(agentEvent);
            DayEvent mediaEvent = MakeMedia(world, save, date, rng);
            if (mediaEvent != null) candidates.Add(mediaEvent);
            DayEvent boardEvent = MakeBoard(world, save, date, rng);
            if (boardEvent != null) candidates.Add(boardEvent);
            DayEvent fanEvent = MakeFans(world, save, date, rng);
            if (fanEvent != null) candidates.Add(fanEvent);
            DayEvent staffEvent = MakeStaff(world, save, date, rng);
            if (staffEvent != null) candidates.Add(staffEvent);
            DayEvent interestEvent = MakeInterest(world, save, date, rng);
            if (interestEvent != null) candidates.Add(interestEvent);
            DayEvent factionEvent = MakeFaction(world, save, date, rng);
            if (factionEvent != null) candidates.Add(factionEvent);
            // 日常小事给三条，保证候选池不会太空。
            candidates.Add(MakeNeutral(world, save, date, rng));
            candidates.Add(MakeNeutral(world, save, date, rng));
            candidates.Add(MakeNeutral(world, save, date, rng));
            // 同一类事、同一个人不要连着几天重复出现；日常小事也避免同一句连续刷屏。
            candidates.RemoveAll(e => e != null && Recently(save, date, e));

            int added = 0;
            while (added < count && candidates.Count > 0)
            {
                int pick = rng.Next(candidates.Count);
                DayEvent ev = candidates[pick];
                candidates.RemoveAt(pick);
                if (ev == null) continue;
                save.DayEvents.Insert(0, ev);
                added++;
            }
            return added;
        }

        private static bool Recently(SaveGame save, DateTime date, DayEvent candidate)
        {
            DateTime cutoff = date.AddDays(candidate.Type == "neutral" ? -3 : -5);
            foreach (DayEvent old in save.DayEvents)
            {
                DateTime oldDate;
                if (!DateTime.TryParse(old.Date, out oldDate) || oldDate < cutoff) continue;
                if (candidate.Type == "neutral")
                {
                    if (old.Type == "neutral" && old.Body == candidate.Body) return true;
                }
                else if (old.Type == candidate.Type && old.ActorId == candidate.ActorId) return true;
            }
            return false;
        }

        private static DayEvent NewEvent(SaveGame save, DateTime date, string type, int severity, string title, string body)
        {
            DayEvent ev = new DayEvent();
            ev.Id = "evt:" + save.Season + ":" + date.ToString("yyyyMMdd") + ":" + save.DayEvents.Count + ":" + ClubEngine.Hash(type + title).ToString("X");
            ev.Date = date.ToString("yyyy-MM-dd");
            ev.Round = save.CurrentRound;
            ev.Type = type;
            ev.Severity = severity;
            ev.Title = title;
            ev.Body = body;
            return ev;
        }

        private static DayEvent MakePlayerComplaint(World world, SaveGame save, DateTime date, Rng rng)
        {
            Team team = world.Team(save.TeamId);
            if (team == null) return null;
            List<ActorState> unhappy = save.Actors.Values
                .Where(a => a.Level >= 1 && a.Kind != "agent" && team.Players.Any(p => p.Id == a.Id))
                .OrderByDescending(a => a.Level).ToList();
            if (unhappy.Count == 0) return null;
            ActorState actor = unhappy[rng.Next(unhappy.Count)];
            Player player = team.Players.FirstOrDefault(p => p.Id == actor.Id);
            if (player == null) return null;

            DayEvent ev = NewEvent(save, date, "player", Math.Min(3, actor.Level), "", "");
            ev.ActorId = player.Id;
            if (actor.Level <= 1)
            {
                ev.Title = "球员想谈谈出场时间";
                ev.Body = player.Name + " 训练后敲了敲你办公室的门。他觉得自己的状态不错，想知道为什么最近总是进不了首发。";
            }
            else if (actor.Level == 2)
            {
                ev.Title = "更衣室里有人替你传话";
                ev.Body = "队长转告你：" + player.Name + " 的情绪已经影响到几个人了。他觉得再这样下去，自己只能考虑离开。";
            }
            else
            {
                ev.Title = player.Name + " 公开表达不满";
                ev.Body = "赛后的混合区，有记者问起出场时间，" + player.Name + " 没有回避：" +
                    "“我尊重教练，但我不明白自己为什么连机会都没有。”";
            }
            ev.Options.Add(new EventOption("comfort", "安抚他（信任 +6，压力 -16）"));
            if (actor.Level >= 4)
                ev.Options.Add(new EventOption("warn", "队内处罚（压住情绪，但会记仇）"));
            else
                ev.Options.Add(new EventOption("ignore", "先观察，暂时不回应"));
            return ev;
        }

        private static DayEvent MakeAgentCall(World world, SaveGame save, DateTime date, Rng rng)
        {
            Team team = world.Team(save.TeamId);
            if (team == null) return null;
            List<Player> candidates = team.Players
                .Where(p => p.Age <= 31 && p.Overall >= 74 &&
                    (ClubEngine.ContractEnd(save, p) - save.Season <= 2 ||
                     (Relations.ActorOf(save, p.Id) != null && Relations.ActorOf(save, p.Id).Level >= 2)))
                .OrderByDescending(p => p.Overall).Take(5).ToList();
            if (candidates.Count == 0) return null;
            Player player = candidates[rng.Next(candidates.Count)];
            int years = ClubEngine.ContractEnd(save, player) - save.Season;

            DayEvent ev = NewEvent(save, date, "agent", years <= 1 ? 2 : 1, "经纪人来电", "");
            ev.ActorId = player.Id;
            ev.Body = "“我是 " + player.Name + " 的经纪人。我们想和你聊聊球员的未来——合同还有 " + Math.Max(0, years) +
                " 年，外界对他很感兴趣。你们是打算续约，还是让他一直等下去？”";
            ev.Options.Add(new EventOption("renew", "安排续约谈话（信任 +3）"));
            ev.Options.Add(new EventOption("decline", "暂不考虑（信任 -2）"));
            return ev;
        }

        private static DayEvent MakeMedia(World world, SaveGame save, DateTime date, Rng rng)
        {
            Team team = world.Team(save.TeamId);
            if (team == null) return null;
            int defeats = 0;
            foreach (ResultRecord record in (save.FormResults ?? new List<ResultRecord>()).Take(3))
                if (ClubEngine.OutcomeOf(record) == "L") defeats++;
            bool hot = defeats >= 2 || save.FanSupport < 48 ||
                save.Actors.Values.Any(a => a.Level >= 3 && team.Players.Any(p => p.Id == a.Id));
            if (!hot && rng.Next(100) >= 12) return null;

            Player player = team.Players.OrderByDescending(p => p.Overall).FirstOrDefault();
            if (player == null) return null;
            DayEvent ev = NewEvent(save, date, "media", hot ? 2 : 1, "媒体提问", "");
            ev.ActorId = player.Id;
            ev.Body = ClubEngine.MediaOutlet(save) + " 的记者在新闻发布会上追问：" +
                "“球队近期的状态和更衣室气氛，让外界有些担心。你怎么评价 " + player.Name + " 的角色，以及球队的方向？”";
            ev.Options.Add(new EventOption("support", "公开支持球员和球队（信任 +4）"));
            ev.Options.Add(new EventOption("no", "拒绝回应（球迷支持 -1）"));
            return ev;
        }

        private static DayEvent MakeBoard(World world, SaveGame save, DateTime date, Rng rng)
        {
            Team team = world.Team(save.TeamId);
            if (team == null) return null;
            bool hot = save.Confidence < 58 || save.FormResults != null &&
                save.FormResults.Take(2).All(r => ClubEngine.OutcomeOf(r) == "L");
            if (!hot && rng.Next(100) >= 8) return null;
            DayEvent ev = NewEvent(save, date, "board", 2, "董事会希望你表态", "");
            ev.Body = "主席约你在走廊里聊了五分钟。他说：" +
                "“董事会愿意支持你，但我们需要看到方向。下一轮联赛，你愿意给一个明确的承诺吗？”";
            ev.Options.Add(new EventOption("commit", "接受承诺：下一轮取胜（兑现 +信心，失约 -信心）"));
            ev.Options.Add(new EventOption("decline", "不承诺（信心 -2）"));
            return ev;
        }

        private static DayEvent MakeFans(World world, SaveGame save, DateTime date, Rng rng)
        {
            Team team = world.Team(save.TeamId);
            if (team == null) return null;
            bool hot = save.FanSupport < 55 || save.Actors.Values.Any(a => a.Level >= 3 && team.Players.Any(p => p.Id == a.Id));
            if (!hot && rng.Next(100) >= 8) return null;
            DayEvent ev = NewEvent(save, date, "fans", 2, "球迷会的声音", "");
            ev.Body = "球迷会代表在基地门口递来一封信：他们希望球队能公开回应最近的传闻，" +
                "并问俱乐部能不能安排一次和球迷面对面的机会。";
            ev.Options.Add(new EventOption("openday", "举办球迷开放日（-€2M，支持度 +5）"));
            ev.Options.Add(new EventOption("no", "暂不回应（支持度 -2）"));
            return ev;
        }

        private static DayEvent MakeStaff(World world, SaveGame save, DateTime date, Rng rng)
        {
            Team team = world.Team(save.TeamId);
            if (team == null) return null;
            if (rng.Next(100) >= 22) return null;
            Fixture next = Career.NextUserFixture(save);
            Team opponent = next != null ? world.Team(next.HomeId == save.TeamId ? next.AwayId : next.HomeId) : null;
            DayEvent ev = NewEvent(save, date, "staff", 1, "助教建议", "");
            ev.Body = opponent != null
                ? "助教把 " + opponent.Name + " 的录像剪成了 10 分钟：对手的高位压迫很凶，他建议球队多打身后，别在中场纠缠。"
                : "助教建议把下周的训练分成两天恢复、两天战术、一天定位球，再让替补踢一场内部对抗。";
            ev.Options.Add(new EventOption("adopt", "采纳建议（教练组信任 +5）"));
            ev.Options.Add(new EventOption("ignore", "搁置（教练组信任 -3）"));
            return ev;
        }

        private static DayEvent MakeInterest(World world, SaveGame save, DateTime date, Rng rng)
        {
            Team team = world.Team(save.TeamId);
            if (team == null) return null;
            List<Player> targets = team.Players
                .Where(p => p.Overall >= 78 || (Relations.ActorOf(save, p.Id) != null && Relations.ActorOf(save, p.Id).Level >= 2))
                .OrderByDescending(p => p.Overall).Take(6).ToList();
            if (targets.Count == 0) return null;
            if (rng.Next(100) >= 10) return null;
            Player player = targets[rng.Next(targets.Count)];
            List<Team> admirers = world.Teams
                .Where(t => t.Id != team.Id && t.Strength >= player.Overall - 5)
                .OrderByDescending(t => t.Strength).ToList();
            if (admirers.Count == 0) return null;
            Team admirer = admirers[rng.Next(Math.Min(5, admirers.Count))];
            DayEvent ev = NewEvent(save, date, "interest", 2, admirer.Name + " 询问 " + player.Name, "");
            ev.ActorId = player.Id;
            ev.Body = admirer.Name + " 的体育总监打来电话，询问 " + player.Name +
                " 是否愿意在下一个窗口讨论转会。他们没有正式报价，但语气很认真。";
            ev.Options.Add(new EventOption("reject", "回绝对方（球员会知道自己被拒绝了）"));
            ev.Options.Add(new EventOption("listen", "愿意听报价（球员知道有下家）"));
            return ev;
        }

        private static DayEvent MakeFaction(World world, SaveGame save, DateTime date, Rng rng)
        {
            Team team = world.Team(save.TeamId);
            if (team == null) return null;
            Faction faction = save.Factions
                .Where(f => f.Cohesion < 45 || f.MemberIds.Any(id => (Relations.ActorOf(save, id) ?? new ActorState()).Level >= 2))
                .OrderBy(f => f.Cohesion).FirstOrDefault();
            if (faction == null || rng.Next(100) >= 15) return null;
            Player leader = team.Players.FirstOrDefault(p => p.Id == faction.LeaderId);
            if (leader == null) return null;
            DayEvent ev = NewEvent(save, date, "faction", 2, faction.Name + "在更衣室里抱团", "");
            ev.ActorId = leader.Id;
            ev.Body = faction.MemberIds.Count + " 名球员（" + faction.Name + "）最近走得很近，训练和吃饭都在一桌。" +
                leader.Name + " 是这拨人的主心骨，他对现状的态度会直接影响其他人。";
            ev.Options.Add(new EventOption("talk", "找 " + leader.Name + " 谈谈（信任 +4）"));
            ev.Options.Add(new EventOption("ignore", "不插手（派系凝聚力下降）"));
            return ev;
        }

        private static DayEvent MakeNeutral(World world, SaveGame save, DateTime date, Rng rng)
        {
            DayEvent ev = NewEvent(save, date, "neutral", 1, "日常", Flavor[rng.Next(Flavor.Length)]);
            return ev;
        }

        /* ------------------------------------------------------------------ */
        /* 处理选项                                                            */
        /* ------------------------------------------------------------------ */

        public static string Resolve(World world, SaveGame save, DayEvent ev, string key)
        {
            if (ev == null || ev.Resolved) return "";
            Team team = world.Team(save.TeamId);
            if (team == null) return "";
            Player player = string.IsNullOrEmpty(ev.ActorId) ? null : team.Players.FirstOrDefault(p => p.Id == ev.ActorId);
            ActorState actor = player != null ? Relations.ActorOf(save, player.Id) : null;
            if (actor == null && player != null) actor = Relations.Ensure(save, player, team);
            string result = "";

            if (ev.Type == "player")
            {
                if (key == "warn") result = Relations.Talk(world, save, player, "warn");
                else if (key == "ignore")
                {
                    if (actor != null) actor.Comfort = Math.Max(0, actor.Comfort - 4);
                    result = "你没有回应，" + (player != null ? player.Name : "球员") + " 的情绪还悬在那里。";
                }
                else result = Relations.Talk(world, save, player, "comfort");
            }
            else if (ev.Type == "agent")
            {
                if (key == "renew")
                {
                    if (actor != null)
                    {
                        actor.Trust = Math.Min(100, actor.Trust + 3);
                        actor.Comfort = Math.Min(30, actor.Comfort + 8);
                        Relations.Remember(actor, save, "agent_renew", +3, "你同意和经纪人谈续约");
                    }
                    result = "你让经纪人下周来谈，球员的情绪稳定了下来。";
                }
                else
                {
                    if (actor != null)
                    {
                        actor.Trust = Math.Max(0, actor.Trust - 2);
                        actor.Comfort = Math.Max(0, actor.Comfort - 4);
                    }
                    result = "你告诉经纪人暂不考虑续约，对方离开时脸色不太好看。";
                }
            }
            else if (ev.Type == "media")
            {
                if (key == "support")
                {
                    if (actor != null)
                    {
                        actor.Trust = Math.Min(100, actor.Trust + 4);
                        actor.Comfort = Math.Min(30, actor.Comfort + 4);
                        Relations.Remember(actor, save, "media_support", +4, "你在媒体前支持了他");
                    }
                    save.FanSupport = Math.Min(100, save.FanSupport + 1);
                    result = "你在发布会上公开支持了球员和球队，媒体标题温和了一些。";
                }
                else
                {
                    if (actor != null) actor.Comfort = Math.Max(0, actor.Comfort - 2);
                    save.FanSupport = Math.Max(0, save.FanSupport - 1);
                    result = "你婉拒了追问，记者们写成了“主帅回避问题”。";
                }
            }
            else if (ev.Type == "board")
            {
                if (key == "commit")
                {
                    if (save.BoardPromises.Any(p => p.Type == "next_win" && p.Status == "open"))
                    {
                        result = "你已经承诺过下一轮取胜了。董事会没有重复记账。";
                    }
                    else
                    {
                        LeagueLife.AddNextWinPromise(save);
                        save.Confidence = Math.Min(100, save.Confidence + 1);
                        result = "你向董事会承诺下一轮取胜。现在压力在你这边。";
                    }
                }
                else
                {
                    save.Confidence = Math.Max(0, save.Confidence - 2);
                    result = "你没有给承诺，董事会对此有些不满。";
                }
            }
            else if (ev.Type == "fans")
            {
                if (key == "openday")
                {
                    if (save.Budget < 2) return "举办球迷开放日需要 €2M，预算不足。";
                    save.Budget -= 2;
                    save.FanSupport = Math.Min(100, save.FanSupport + 5);
                    result = "球迷开放日办得很热闹，看台上的情绪缓和了不少。";
                }
                else
                {
                    save.FanSupport = Math.Max(0, save.FanSupport - 2);
                    result = "球迷会没有等到回应，看台上的声音变得更难听了。";
                }
            }
            else if (ev.Type == "staff")
            {
                if (key == "adopt")
                {
                    LeagueLife.AdjustCoachTrust(save, 5);
                    result = "你采纳了教练组的建议，助教明显有了干劲。";
                }
                else
                {
                    LeagueLife.AdjustCoachTrust(save, -3);
                    result = "你把建议放在一边，教练组有点泄气。";
                }
            }
            else if (ev.Type == "interest")
            {
                if (key == "reject")
                {
                    if (actor != null)
                    {
                        actor.Trust = Math.Max(0, actor.Trust - 2);
                        actor.Comfort = Math.Max(0, actor.Comfort - 3);
                    }
                    result = "你回绝了对方。" + (player != null ? player.Name : "球员") + " 后来还是知道了这件事。";
                }
                else
                {
                    if (actor != null)
                    {
                        actor.Trust = Math.Min(100, actor.Trust + 2);
                        actor.Comfort = Math.Min(30, actor.Comfort + 3);
                    }
                    save.News.Insert(0, "转会传闻：" + (player != null ? player.Name : "球员") + " 吸引了外界的注意。");
                    result = "你告诉对方可以谈。消息很快传到了球员耳朵里。";
                }
            }
            else if (ev.Type == "faction")
            {
                if (key == "talk")
                {
                    if (actor != null)
                    {
                        actor.Trust = Math.Min(100, actor.Trust + 4);
                        actor.Comfort = Math.Min(30, actor.Comfort + 10);
                    }
                    Faction faction = save.Factions.FirstOrDefault(f => f.LeaderId == ev.ActorId);
                    if (faction != null)
                    {
                        foreach (string id in faction.MemberIds)
                        {
                            ActorState member = Relations.ActorOf(save, id);
                            if (member != null) member.Comfort = Math.Min(30, member.Comfort + 4);
                        }
                    }
                    result = "你和派系领袖聊得很坦诚，他答应帮你稳住更衣室。";
                }
                else
                {
                    Faction faction = save.Factions.FirstOrDefault(f => f.LeaderId == ev.ActorId);
                    if (faction != null)
                    {
                        foreach (string id in faction.MemberIds)
                        {
                            ActorState member = Relations.ActorOf(save, id);
                            if (member != null) member.Comfort = Math.Max(0, member.Comfort - 3);
                        }
                    }
                    result = "你没有插手，派系之间的隔阂还在。";
                }
            }
            else
            {
                result = "知道了。";
            }

            ev.Resolved = true;
            EventOption chosen = ev.Options.FirstOrDefault(o => o.Key == key);
            ev.Chosen = chosen != null ? chosen.Label : key;
            save.UnreadEvents = Math.Max(0, save.UnreadEvents - 1);
            return result;
        }
    }

}
