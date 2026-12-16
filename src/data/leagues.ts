import type { Team } from '../domain/types.ts';

/**
 * 五大联赛 96 队。
 *
 * 分层数据策略：
 * - 各联赛的强队用真实名单（见 squads.ts），保证代入感
 * - 其余球队用生成名单（见 generated-squads.ts），保证规模
 *
 * strength 是俱乐部强度基准（60-90），跨联赛按欧战竞争力大致对齐：
 * 英超头部略强于西甲，德甲/法甲头部与西甲同档。
 */

export interface League {
  id: string;
  name: string;
  short: string;
  country: string;
  /** 生成球员时使用的姓名池 */
  nameLocale: 'en' | 'es' | 'it' | 'de' | 'fr';
}

export const LEAGUES: League[] = [
  { id: 'pl', name: '英格兰超级联赛', short: '英超', country: '英格兰', nameLocale: 'en' },
  { id: 'laliga', name: '西班牙足球甲级联赛', short: '西甲', country: '西班牙', nameLocale: 'es' },
  { id: 'seriea', name: '意大利足球甲级联赛', short: '意甲', country: '意大利', nameLocale: 'it' },
  { id: 'bundesliga', name: '德国足球甲级联赛', short: '德甲', country: '德国', nameLocale: 'de' },
  { id: 'ligue1', name: '法国足球甲级联赛', short: '法甲', country: '法国', nameLocale: 'fr' },
];

export const LEAGUE_BY_ID = new Map(LEAGUES.map((league) => [league.id, league]));

function team(
  leagueId: string,
  id: string,
  name: string,
  short: string,
  city: string,
  stadium: string,
  colors: [string, string],
  strength: number,
): Team {
  return { leagueId, id, name, short, city, stadium, colors, strength };
}

/* ------------------------------------------------------------------ */
/* 英超                                                                */
/* ------------------------------------------------------------------ */

const PREMIER_LEAGUE: Team[] = [
  team('pl', 'man-city', '曼彻斯特城', '曼城', '曼彻斯特', '伊蒂哈德', ['#6CABDD', '#FFFFFF'], 91),
  team('pl', 'arsenal', '阿森纳', '阿森纳', '伦敦', '酋长球场', ['#EF0107', '#FFFFFF'], 90),
  team('pl', 'liverpool', '利物浦', '利物浦', '利物浦', '安菲尔德', ['#C8102E', '#F6EB61'], 90),
  team('pl', 'chelsea', '切尔西', '切尔西', '伦敦', '斯坦福桥', ['#034694', '#FFFFFF'], 84),
  team('pl', 'man-united', '曼彻斯特联', '曼联', '曼彻斯特', '老特拉福德', ['#DA291C', '#FBE122'], 82),
  team('pl', 'tottenham', '托特纳姆热刺', '热刺', '伦敦', '热刺球场', ['#132257', '#FFFFFF'], 81),
  team('pl', 'newcastle', '纽卡斯尔联', '纽卡', '纽卡斯尔', '圣詹姆斯公园', ['#241F20', '#FFFFFF'], 80),
  team('pl', 'aston-villa', '阿斯顿维拉', '维拉', '伯明翰', '维拉公园', ['#670E36', '#95BFE5'], 79),
  team('pl', 'brighton', '布莱顿', '布莱顿', '布莱顿', '美国运通球场', ['#0057B8', '#FFFFFF'], 77),
  team('pl', 'crystal-palace', '水晶宫', '水晶宫', '伦敦', '塞尔赫斯特公园', ['#1B458F', '#C4122E'], 74),
  team('pl', 'nottingham-forest', '诺丁汉森林', '森林', '诺丁汉', '城市球场', ['#DD0000', '#FFFFFF'], 73),
  team('pl', 'brentford', '布伦特福德', '布伦特福德', '伦敦', '社区球场', ['#E30613', '#FFFFFF'], 73),
  team('pl', 'fulham', '富勒姆', '富勒姆', '伦敦', '克拉文农场', ['#FFFFFF', '#000000'], 73),
  team('pl', 'bournemouth', '伯恩茅斯', '伯恩茅斯', '伯恩茅斯', '迪恩球场', ['#DA291C', '#000000'], 72),
  team('pl', 'everton', '埃弗顿', '埃弗顿', '利物浦', '希尔·迪金森', ['#003399', '#FFFFFF'], 71),
  team('pl', 'leeds', '利兹联', '利兹联', '利兹', '埃兰路', ['#FFFFFF', '#1D428A'], 69),
  team('pl', 'sunderland', '桑德兰', '桑德兰', '桑德兰', '光明球场', ['#EB172B', '#FFFFFF'], 67),
  team('pl', 'coventry', '考文垂', '考文垂', '考文垂', '理光竞技场', ['#6CABDD', '#FFFFFF'], 74),
  team('pl', 'ipswich', '伊普斯维奇', '伊普斯维奇', '伊普斯维奇', '波特曼路', ['#0044A9', '#FFFFFF'], 72),
  team('pl', 'hull', '赫尔城', '赫尔城', '赫尔', 'MKM球场', ['#F5A12D', '#000000'], 71),
];

/* ------------------------------------------------------------------ */
/* 西甲                                                                */
/* ------------------------------------------------------------------ */

const LA_LIGA: Team[] = [
  team('laliga', 'real-madrid', '皇家马德里', '皇马', '马德里', '伯纳乌', ['#FFFFFF', '#FEBE10'], 89),
  team('laliga', 'barcelona', '巴塞罗那', '巴萨', '巴塞罗那', '奥林匹克球场', ['#A50044', '#004D98'], 88),
  team('laliga', 'atletico', '马德里竞技', '马竞', '马德里', '大都会', ['#CB3524', '#FFFFFF'], 84),
  team('laliga', 'athletic', '毕尔巴鄂竞技', '毕尔巴鄂', '毕尔巴鄂', '圣马梅斯', ['#EE2523', '#FFFFFF'], 80),
  team('laliga', 'villarreal', '比利亚雷亚尔', '黄潜', '比利亚雷亚尔', '陶瓷球场', ['#FFE667', '#005187'], 79),
  team('laliga', 'betis', '皇家贝蒂斯', '贝蒂斯', '塞维利亚', '贝尼托·比利亚马林', ['#00954C', '#FFFFFF'], 78),
  team('laliga', 'real-sociedad', '皇家社会', '皇社', '圣塞巴斯蒂安', '阿诺埃塔', ['#0067B1', '#FFFFFF'], 77),
  team('laliga', 'sevilla', '塞维利亚', '塞维利亚', '塞维利亚', '皮斯胡安', ['#D81920', '#FFFFFF'], 75),
  team('laliga', 'deportivo', '拉科鲁尼亚', '拉科', '拉科鲁尼亚', '里亚索', ['#0055A4', '#FFFFFF'], 73),
  team('laliga', 'celta', '塞尔塔', '塞尔塔', '维哥', '巴拉伊多斯', ['#8AC3EE', '#FFFFFF'], 72),
  team('laliga', 'rayo', '巴列卡诺', '巴列卡诺', '马德里', '巴列卡斯', ['#FFFFFF', '#E53027'], 72),
  team('laliga', 'racing', '桑坦德竞技', '桑坦德', '桑坦德', '萨丁内罗', ['#00A650', '#FFFFFF'], 72),
  team('laliga', 'osasuna', '奥萨苏纳', '奥萨苏纳', '潘普洛纳', '萨达尔', ['#D91A21', '#0A346F'], 71),
  team('laliga', 'valencia', '瓦伦西亚', '瓦伦', '瓦伦西亚', '梅斯塔利亚', ['#FFFFFF', '#F18E00'], 70),
  team('laliga', 'getafe', '赫塔费', '赫塔费', '赫塔费', '阿方索·佩雷斯', ['#005999', '#FFFFFF'], 70),
  team('laliga', 'malaga', '马拉加', '马拉加', '马拉加', '罗萨莱达', ['#0055A4', '#FFFFFF'], 70),
  team('laliga', 'alaves', '阿拉维斯', '阿拉维斯', '维多利亚', '门迪索罗萨', ['#0761AF', '#FFFFFF'], 69),
  team('laliga', 'espanyol', '西班牙人', '西班牙人', '巴塞罗那', 'RCDE球场', ['#FFFFFF', '#007FC8'], 68),
  team('laliga', 'elche', '埃尔切', '埃尔切', '埃尔切', '马丁内斯·巴莱罗', ['#FFFFFF', '#05642C'], 67),
  team('laliga', 'levante', '莱万特', '莱万特', '瓦伦西亚', '瓦伦西亚城', ['#B4053F', '#004FA3'], 66),
];

/* ------------------------------------------------------------------ */
/* 意甲                                                                */
/* ------------------------------------------------------------------ */

const SERIE_A: Team[] = [
  team('seriea', 'inter', '国际米兰', '国米', '米兰', '圣西罗', ['#0068A8', '#000000'], 91),
  team('seriea', 'napoli', '那不勒斯', '那不勒斯', '那不勒斯', '马拉多纳', ['#12A0D7', '#FFFFFF'], 89),
  team('seriea', 'juventus', '尤文图斯', '尤文', '都灵', '安联球场', ['#000000', '#FFFFFF'], 87),
  team('seriea', 'milan', 'AC米兰', '米兰', '米兰', '圣西罗', ['#FB090B', '#000000'], 87),
  team('seriea', 'atalanta', '亚特兰大', '亚特兰大', '贝加莫', '蓝色竞技场', ['#1E71B8', '#000000'], 85),
  team('seriea', 'roma', '罗马', '罗马', '罗马', '奥林匹克球场', ['#8E1F2F', '#F0BC42'], 84),
  team('seriea', 'lazio', '拉齐奥', '拉齐奥', '罗马', '奥林匹克球场', ['#87D8F7', '#FFFFFF'], 79),
  team('seriea', 'fiorentina', '佛罗伦萨', '紫百合', '佛罗伦萨', '弗兰基', ['#57278E', '#FFFFFF'], 78),
  team('seriea', 'bologna', '博洛尼亚', '博洛尼亚', '博洛尼亚', '达拉拉', ['#1A2F48', '#A21C26'], 77),
  team('seriea', 'torino', '都灵', '都灵', '都灵', '奥林匹克大球场', ['#8A1E03', '#FFFFFF'], 74),
  team('seriea', 'udinese', '乌迪内斯', '乌迪内斯', '乌迪内', '弗留利', ['#000000', '#FFFFFF'], 72),
  team('seriea', 'genoa', '热那亚', '热那亚', '热那亚', '马拉西', ['#A21C26', '#003DA5'], 71),
  team('seriea', 'como', '科莫', '科莫', '科莫', '西尼加利亚', ['#0057B8', '#FFFFFF'], 71),
  team('seriea', 'cagliari', '卡利亚里', '卡利亚里', '卡利亚里', '联合球场', ['#A21C26', '#003DA5'], 70),
  team('seriea', 'lecce', '莱切', '莱切', '莱切', '维亚德尔马雷', ['#FFD700', '#A21C26'], 70),
  team('seriea', 'venezia', '威尼斯', '威尼斯', '威尼斯', '彭佐', ['#FF6600', '#000000'], 72),
  team('seriea', 'parma', '帕尔马', '帕尔马', '帕尔马', '塔尔迪尼', ['#FFD700', '#003DA5'], 70),
  team('seriea', 'sassuolo', '萨索洛', '萨索洛', '萨索洛', '马佩伊', ['#00A752', '#000000'], 68),
  team('seriea', 'frosinone', '弗罗西诺内', '弗罗西诺内', '弗罗西诺内', '斯蒂尔佩', ['#FFD700', '#003DA5'], 69),
  team('seriea', 'monza', '蒙扎', '蒙扎', '蒙扎', '布里安特奥', ['#E30613', '#FFFFFF'], 71),
];

/* ------------------------------------------------------------------ */
/* 德甲                                                                */
/* ------------------------------------------------------------------ */

const BUNDESLIGA: Team[] = [
  team('bundesliga', 'bayern', '拜仁慕尼黑', '拜仁', '慕尼黑', '安联球场', ['#DC052D', '#0066B2'], 89),
  team('bundesliga', 'leverkusen', '勒沃库森', '药厂', '勒沃库森', '拜耳竞技场', ['#E32221', '#000000'], 84),
  team('bundesliga', 'dortmund', '多特蒙德', '多特', '多特蒙德', '伊杜纳信号公园', ['#FDE100', '#000000'], 83),
  team('bundesliga', 'leipzig', 'RB莱比锡', '莱比锡', '莱比锡', '红牛竞技场', ['#DD0741', '#001F47'], 81),
  team('bundesliga', 'frankfurt', '法兰克福', '法兰克福', '法兰克福', '德意志银行公园', ['#E1000F', '#000000'], 79),
  team('bundesliga', 'stuttgart', '斯图加特', '斯图加特', '斯图加特', '奔驰竞技场', ['#E32219', '#FFFFFF'], 78),
  team('bundesliga', 'freiburg', '弗赖堡', '弗赖堡', '弗赖堡', '欧洲公园球场', ['#000000', '#E2001A'], 75),
  team('bundesliga', 'mainz', '美因茨', '美因茨', '美因茨', '梅瓦竞技场', ['#C3141E', '#FFFFFF'], 73),
  team('bundesliga', 'bremen', '云达不莱梅', '不莱梅', '不莱梅', '威悉球场', ['#1D9053', '#FFFFFF'], 72),
  team('bundesliga', 'gladbach', '门兴格拉德巴赫', '门兴', '门兴', '普鲁士公园', ['#000000', '#FFFFFF'], 72),
  team('bundesliga', 'hoffenheim', '霍芬海姆', '霍芬海姆', '辛斯海姆', '莱茵-内卡竞技场', ['#1961B5', '#FFFFFF'], 71),
  team('bundesliga', 'augsburg', '奥格斯堡', '奥格斯堡', '奥格斯堡', 'WWK竞技场', ['#BA3733', '#FFFFFF'], 70),
  team('bundesliga', 'union-berlin', '柏林联合', '柏林联合', '柏林', '老林务所', ['#EB1923', '#FFFFFF'], 70),
  team('bundesliga', 'hamburg', '汉堡', '汉堡', '汉堡', '人民公园球场', ['#005CA9', '#FFFFFF'], 69),
  team('bundesliga', 'cologne', '科隆', '科隆', '科隆', '莱茵能源球场', ['#ED1C24', '#FFFFFF'], 68),
  team('bundesliga', 'paderborn', '帕德博恩', '帕德博恩', '帕德博恩', '本特勒竞技场', ['#0057B8', '#FFFFFF'], 70),
  team('bundesliga', 'schalke', '沙尔克04', '沙尔克', '盖尔森基兴', '费尔廷斯竞技场', ['#004D9D', '#FFFFFF'], 72),
  team('bundesliga', 'elversberg', '埃尔弗斯贝格', '埃尔弗斯贝格', '埃尔弗斯贝格', '乌尔萨法姆', ['#000000', '#FFFFFF'], 68),
];

/* ------------------------------------------------------------------ */
/* 法甲                                                                */
/* ------------------------------------------------------------------ */

const LIGUE_1: Team[] = [
  team('ligue1', 'psg', '巴黎圣日耳曼', '巴黎', '巴黎', '王子公园', ['#004170', '#DA291C'], 89),
  team('ligue1', 'marseille', '马赛', '马赛', '马赛', '韦洛德罗姆', ['#2FAEE0', '#FFFFFF'], 83),
  team('ligue1', 'monaco', '摩纳哥', '摩纳哥', '摩纳哥', '路易二世', ['#E51B22', '#FFFFFF'], 82),
  team('ligue1', 'lyon', '里昂', '里昂', '里昂', '安盟球场', ['#FFFFFF', '#E51B22'], 79),
  team('ligue1', 'lille', '里尔', '里尔', '里尔', '皮埃尔·莫鲁瓦', ['#E51B22', '#FFFFFF'], 78),
  team('ligue1', 'nice', '尼斯', '尼斯', '尼斯', '安联里维埃拉', ['#E51B22', '#000000'], 77),
  team('ligue1', 'lens', '朗斯', '朗斯', '朗斯', '博拉尔特-德勒利', ['#FFD700', '#E51B22'], 75),
  team('ligue1', 'rennes', '雷恩', '雷恩', '雷恩', '罗阿宗公园', ['#E51B22', '#000000'], 73),
  team('ligue1', 'strasbourg', '斯特拉斯堡', '斯特拉斯堡', '斯特拉斯堡', '拉梅瑙', ['#009FE3', '#FFFFFF'], 72),
  team('ligue1', 'toulouse', '图卢兹', '图卢兹', '图卢兹', '市政球场', ['#6A1B9A', '#FFFFFF'], 70),
  team('ligue1', 'brest', '布雷斯特', '布雷斯特', '布雷斯特', '弗朗西斯·勒布莱', ['#E51B22', '#FFFFFF'], 69),
  team('ligue1', 'auxerre', '欧塞尔', '欧塞尔', '欧塞尔', '阿贝-德尚', ['#0055A4', '#FFFFFF'], 68),
  team('ligue1', 'angers', '昂热', '昂热', '昂热', '雷蒙·科帕', ['#000000', '#FFFFFF'], 67),
  team('ligue1', 'le-havre', '勒阿弗尔', '勒阿弗尔', '勒阿弗尔', '大洋球场', ['#00A0E3', '#000000'], 67),
  team('ligue1', 'troyes', '特鲁瓦', '特鲁瓦', '特鲁瓦', '奥布球场', ['#0055A4', '#FFFFFF'], 67),
  team('ligue1', 'le-mans', '勒芒', '勒芒', '勒芒', '玛丽·马文', ['#E30613', '#FFD700'], 66),
  team('ligue1', 'lorient', '洛里昂', '洛里昂', '洛里昂', '穆斯图瓦', ['#F58220', '#000000'], 66),
  team('ligue1', 'paris-fc', '巴黎FC', '巴黎FC', '巴黎', '让·布安', ['#0055A4', '#FFFFFF'], 65),
];

export const ALL_TEAMS: Team[] = [
  ...PREMIER_LEAGUE,
  ...LA_LIGA,
  ...SERIE_A,
  ...BUNDESLIGA,
  ...LIGUE_1,
];

export const TEAMS_BY_LEAGUE: Record<string, Team[]> = {
  pl: PREMIER_LEAGUE,
  laliga: LA_LIGA,
  seriea: SERIE_A,
  bundesliga: BUNDESLIGA,
  ligue1: LIGUE_1,
};

export const ALL_TEAM_BY_ID = new Map(ALL_TEAMS.map((item) => [item.id, item]));
