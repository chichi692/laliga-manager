using System;
using System.Collections.Generic;
using System.Drawing;

namespace FiveLeagues
{
    /// <summary>为五大联赛补一层可升降级的二级联赛；球队是稳定的合成俱乐部。</summary>
    public static class SecondDivisions
    {
        private static readonly Dictionary<string, string[]> Names = new Dictionary<string, string[]>
        {
            { "laliga", new string[] { "莱万特", "阿拉维斯", "韦斯卡", "埃瓦尔", "特内里费", "拉斯帕尔马斯", "希洪竞技", "萨拉戈萨", "拉科鲁尼亚", "桑坦德竞技", "奥维耶多", "布尔戈斯", "卡塔赫纳", "阿尔瓦塞特", "米兰德斯", "安道尔", "费罗尔", "埃尔切", "格拉纳达", "马拉加" } },
            { "pl", new string[] { "利兹联", "莱斯特城", "南安普顿", "诺维奇", "沃特福德", "米德尔斯堡", "西布朗", "考文垂", "桑德兰", "谢菲联", "布里斯托城", "赫尔城", "斯旺西", "卡迪夫城", "普雷斯顿", "米尔沃尔", "斯托克城", "伯明翰", "朴茨茅斯", "德比郡" } },
            { "seriea", new string[] { "帕尔马", "蒙扎", "威尼斯", "恩波利", "弗罗西诺内", "萨勒尼塔纳", "斯佩齐亚", "巴里", "布雷西亚", "桑普多利亚", "热那亚", "卡利亚里", "莱切", "维罗纳", "乌迪内斯", "克雷莫纳", "比萨", "巴勒莫", "雷吉纳", "摩德纳" } },
            { "bundesliga", new string[] { "汉堡", "沙尔克04", "柏林赫塔", "科隆", "杜塞尔多夫", "汉诺威96", "纽伦堡", "卡尔斯鲁厄", "帕德博恩", "菲尔特", "罗斯托克", "马格德堡", "基尔", "布伦瑞克", "奥斯纳布吕克", "圣保利", "达姆施塔特", "比勒费尔德", "雷根斯堡", "韦恩" } },
            { "ligue1", new string[] { "圣埃蒂安", "波尔多", "梅斯", "洛里昂", "巴斯蒂亚", "卡昂", "甘冈", "亚眠", "阿雅克肖", "格勒诺布尔", "勒阿弗尔", "第戎", "尼奥尔", "波城", "罗德兹", "瓦朗谢纳", "奎维利", "孔卡诺", "敦刻尔克", "昂纳西" } }
        };

        private static readonly Dictionary<string, string> ShortNames = new Dictionary<string, string>
        {
            { "laliga", "西乙" }, { "pl", "英冠" }, { "seriea", "意乙" },
            { "bundesliga", "德乙" }, { "ligue1", "法乙" }
        };

        public static void Add(World world)
        {
            foreach (KeyValuePair<string, string[]> pair in Names)
            {
                string topId = pair.Key;
                string secondId = topId + "2";
                if (world.LeagueById.ContainsKey(secondId)) continue;
                League league = new League();
                league.Id = secondId;
                league.Name = ShortNames[topId] + "联赛";
                league.Short = ShortNames[topId];
                league.Country = world.LeagueById.ContainsKey(topId) ? world.LeagueById[topId].Country : "";
                league.Tier = 2;
                world.Leagues.Add(league);

                for (int i = 0; i < pair.Value.Length; i++)
                {
                    Rng rng = new Rng(8100 + i * 37 + topId.Length);
                    Team team = new Team();
                    team.Id = "second:" + topId + ":" + i;
                    team.LeagueId = secondId;
                    team.Name = pair.Value[i];
                    team.Short = pair.Value[i];
                    team.City = pair.Value[i];
                    team.Stadium = pair.Value[i] + "球场";
                    team.Strength = 58 + rng.Next(13);
                    team.Color1 = ColorHex(rng.Next(360));
                    team.Color2 = "#FFFFFF";
                    for (int p = 0; p < 22; p++)
                    {
                        Player player = NewPlayer(team, rng, p);
                        team.Players.Add(player);
                    }
                    world.Teams.Add(team);
                }
            }
        }

        private static Player NewPlayer(Team team, Rng rng, int index)
        {
            string[] positions = { "GK", "GK", "CB", "CB", "CB", "LB", "LB", "RB", "RB", "DM", "DM", "CM", "CM", "CM", "AM", "AM", "LW", "LW", "RW", "RW", "ST", "ST" };
            string position = positions[index % positions.Length];
            int overall = 52 + rng.Next(18);
            Player player = new Player();
            player.Id = "second-player:" + team.Id + ":" + index;
            player.Name = NameGenerator.YouthName(team.LeagueId, rng);
            player.Position = position;
            player.Age = 18 + rng.Next(17);
            player.Overall = overall;
            player.TeamId = team.Id;
            player.Attributes = new Attributes
            {
                Pace = Limit(overall + rng.Next(9) - 4),
                Strength = Limit(overall + rng.Next(9) - 4),
                Stamina = Limit(overall + rng.Next(9) - 4),
                Technique = Limit(overall + rng.Next(9) - 4),
                Passing = Limit(overall + rng.Next(9) - 4),
                Finishing = Limit(position == "ST" ? overall + 6 : overall - 4),
                Defending = Limit(position == "CB" || position == "DM" ? overall + 6 : overall - 6),
                Positioning = Limit(overall + rng.Next(7) - 3),
                Vision = Limit(overall + rng.Next(7) - 3),
                Decisions = Limit(overall + rng.Next(7) - 3)
            };
            return player;
        }

        private static int Limit(int value) { return Math.Max(35, Math.Min(82, value)); }

        private static string ColorHex(int hue)
        {
            Color color = ColorFromHue(hue);
            return "#" + color.R.ToString("X2") + color.G.ToString("X2") + color.B.ToString("X2");
        }

        private static Color ColorFromHue(int hue)
        {
            double h = hue / 360.0;
            double r = Math.Abs(h * 6 - 3) - 1;
            double g = 2 - Math.Abs(h * 6 - 2);
            double b = 2 - Math.Abs(h * 6 - 4);
            return Color.FromArgb(Clamp(r), Clamp(g), Clamp(b));
        }

        private static int Clamp(double value)
        {
            return (int)(Math.Max(0, Math.Min(1, value)) * 210) + 30;
        }
    }
}
