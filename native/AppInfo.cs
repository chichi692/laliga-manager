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
                Version = "1.1.0",
                Title = "赛事顺序、连胜连败与下课流程",
                Items = new string[]
                {
                    "联赛、国内杯赛和欧冠按日期统一排序：主页、比赛中心、杯赛/欧冠页面和快速模拟都会先进行最早的一场；三项赛事全部结束才算赛季完成",
                    "连胜连败改为统计最近的跨赛事正式比赛，杯赛和欧冠计入；新增四/五/六连胜及四/五/六连败、持续连败事件，三连胜赞助和三连败围堵保留",
                    "联赛 8 轮后，若球队身处降级区、赛季目标明显更高且排名落后目标至少 6 位，球迷会围堵大巴并把下一场联赛延期到赛季末；和三连败共用每季一次额度",
                    "伤病按真实日期恢复；伤愈复出后的体能封顶为 90/86/82/78（缺阵 7/14/21/28 天），不会立刻回到受伤前水平",
                    "董事会信心降到 20 或以下会立即解雇；新增下课界面，只能寻找新工作或退出，不能继续比赛，读档保留已解雇状态",
                    "存档版本升级到 5，旧存档自动补全跨赛事战绩、伤病日期和解雇字段；联赛已结束但杯赛/欧冠未完成的旧档会回到赛季进行中"
                }
            },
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
