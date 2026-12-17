using System;
using System.Reflection;

namespace FiveLeagues
{
    public class ReleaseNote
    {
        public string Version;
        public string Title;
        public string[] Items;
    }

    /// <summary>
    /// 版本号直接取自 AssemblyInfo，避免界面、更新说明和 exe 版本各自漂移。
    /// </summary>
    public static class AppInfo
    {
        public static string Version
        {
            get
            {
                Version version = Assembly.GetExecutingAssembly().GetName().Version;
                if (version == null) return "0.0.0";
                return version.Major + "." + version.Minor + "." + version.Build;
            }
        }

        public static readonly ReleaseNote[] Releases = new ReleaseNote[]
        {
            new ReleaseNote
            {
                Version = "1.0.0",
                Title = "首个公开版本",
                Items = new string[]
                {
                    "Windows 原生版：五大联赛 96 支顶级球队 + 100 支二级联赛球队，约 4300 名球员，完整赛季与升降级",
                    "事件化比赛引擎：临场指挥、5 人换人、半场战术与训话、首发确认、伤病、红牌、VAR、加时与点球",
                    "俱乐部经营：转会、租借、续约、解约金、工资帽、财政、赞助、训练、青训、球探、董事会与每日动态",
                    "全联赛关系与新闻：更衣室、派系、承诺与信任；本地 AI 新闻室覆盖联赛、杯赛和欧冠",
                    "赛事与规则：18/20 队杯赛动态轮空、欧冠 36 强资格、34 轮淘汰赛日期、跨赛事休息与晋级新闻",
                    "数据与存档：原子写入、损坏回退、多存档、独立账号、便携目录与一键迁移",
                    "界面与体验：90%–120% 缩放、2D 关键镜头、帮助教程、模态暂停与直播控制",
                    "质量验证：63 张界面截图、多赛季模拟、连续 38 轮 UI 生涯与 --selftest 全部通过"
                }
            }
        };
    }
}
