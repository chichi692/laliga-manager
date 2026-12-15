import type { AttributeKey } from '../domain/types.ts';

/**
 * 真实球员数据层。
 *
 * 只覆盖“我关心的球队”，其余球队继续走生成器。
 * 每条记录可以只写 overall（按位置自动推导 10 项属性），
 * 也可以点名覆盖某项属性（比如姆巴佩的速度）。
 *
 * overall 使用与生成器相同的 0-99 标尺：
 *   俱乐部强度 ≈ 全队首发平均，球星可以高出 3-5 分。
 */
export interface PlayerOverride {
  overall?: number;
  attributes?: Partial<Record<AttributeKey, number>>;
}

export const REAL_PLAYERS: Record<string, Record<string, PlayerOverride>> = {
  'real-madrid': {
    '库尔图瓦': { overall: 90, attributes: { positioning: 92, decisions: 89 } },
    '卢宁': { overall: 81 },
    '阿诺德': { overall: 87, attributes: { passing: 90, technique: 88 } },
    '邓弗里斯': { overall: 84 },
    '米利唐': { overall: 86 },
    '吕迪格': { overall: 87, attributes: { strength: 90 } },
    '胡伊森': { overall: 84 },
    '阿森西奥': { overall: 78 },
    '卡雷拉斯': { overall: 82 },
    '门迪': { overall: 82 },
    '库库雷利亚': { overall: 84 },
    '科纳特': { overall: 85 },
    '琼阿梅尼': { overall: 86 },
    '巴尔韦德': { overall: 88, attributes: { stamina: 90 } },
    '卡马文加': { overall: 86 },
    '贝林厄姆': { overall: 90, attributes: { technique: 90, stamina: 90 } },
    '居勒尔': { overall: 84 },
    '贝尔纳多·席尔瓦': { overall: 86, attributes: { passing: 90, technique: 90 } },
    '维尼修斯': { overall: 91, attributes: { pace: 94, technique: 92 } },
    '姆巴佩': { overall: 92, attributes: { pace: 95, finishing: 93 } },
    '罗德里戈': { overall: 86 },
    '布拉欣': { overall: 82 },
    '恩德里克': { overall: 78 },
    '迪奥曼德': { overall: 76 },
    '埃斯皮': { overall: 74 },
  },

  barcelona: {
    '什琴斯尼': { overall: 83 },
    '霍安·加西亚': { overall: 84 },
    '利瓦科维奇': { overall: 82 },
    '孔德': { overall: 87 },
    '库巴西': { overall: 86 },
    '埃里克·加西亚': { overall: 80 },
    '巴尔德': { overall: 84 },
    '赫拉德·马丁': { overall: 76 },
    '坎塞洛': { overall: 84, attributes: { passing: 86, technique: 87 } },
    '佩德里': { overall: 89, attributes: { passing: 92, vision: 92, technique: 90 } },
    '加维': { overall: 84 },
    '德容': { overall: 87 },
    '卡萨多': { overall: 80 },
    '奥尔莫': { overall: 86 },
    '费尔明': { overall: 82 },
    '贝尔纳尔': { overall: 74 },
    '罗德里': { overall: 89, attributes: { positioning: 91, passing: 90 } },
    '拉明·亚马尔': { overall: 90, attributes: { technique: 91, pace: 89, passing: 89 } },
    '拉菲尼亚': { overall: 88, attributes: { pace: 87, finishing: 88 } },
    '安东尼·戈登': { overall: 84 },
    '阿德耶米': { overall: 82 },
    '加布里埃尔·热苏斯': { overall: 84 },
    '巴尔德吉': { overall: 74 },
  },

  atletico: {
    '奥布拉克': { overall: 89, attributes: { positioning: 92, decisions: 90 } },
    '穆索': { overall: 78 },
    '普维尔': { overall: 76 },
    '勒诺尔芒': { overall: 84 },
    '汉茨科': { overall: 83 },
    '罗梅罗': { overall: 86, attributes: { defending: 88, strength: 86 } },
    '穆里尼奥': { overall: 75 },
    '加兰': { overall: 79 },
    '格里马尔多': { overall: 84, attributes: { passing: 86, technique: 87 } },
    '略伦特': { overall: 85 },
    '巴里奥斯': { overall: 82 },
    '赫尤尔曼德': { overall: 83 },
    '科克': { overall: 83 },
    '德保罗': { overall: 84 },
    '加拉格尔': { overall: 81 },
    '卡多索': { overall: 80 },
    '巴埃纳': { overall: 82 },
    '李刚仁': { overall: 83, attributes: { technique: 88, passing: 85 } },
    '朱利亚诺·西蒙尼': { overall: 81 },
    '索尔洛特': { overall: 84 },
    '胡利安·阿尔瓦雷斯': { overall: 87, attributes: { finishing: 88, pace: 86 } },
    '拉斯帕多里': { overall: 80 },
    '乔纳森·大卫': { overall: 82 },
  },

  betis: {
    '鲁伊·席尔瓦': { overall: 80 },
    '阿德里安': { overall: 73 },
    '贝莱林': { overall: 77 },
    '萨巴利': { overall: 77 },
    '巴尔特拉': { overall: 76 },
    '纳坦': { overall: 78 },
    '迭戈·略伦特': { overall: 77 },
    '里卡多·罗德里格斯': { overall: 75 },
    '艾托尔·鲁伊巴尔': { overall: 76 },
    '佩罗': { overall: 75 },
    '马克·罗卡': { overall: 78 },
    '福尔纳尔斯': { overall: 80 },
    '伊斯科': { overall: 84, attributes: { technique: 89, passing: 88 } },
    '塞瓦略斯': { overall: 80, attributes: { passing: 84 } },
    '德奥萨': { overall: 75 },
    '贝尔纳尔': { overall: 76 },
    '安东尼': { overall: 83, attributes: { technique: 87, pace: 84 } },
    '阿布德': { overall: 80 },
    '帕罗特': { overall: 80, attributes: { finishing: 82 } },
    '弗兰·加西亚': { overall: 79 },
    '迭戈·孔德': { overall: 77 },
    '阿里瓦斯': { overall: 77 },
    '洛萨达': { overall: 75 },
    '库乔·埃尔南德斯': { overall: 79 },
  },
};
