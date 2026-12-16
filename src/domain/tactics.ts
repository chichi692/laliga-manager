import type { Position } from './types.ts';

/**
 * 战术：阵型 + 四个滑块 + 传球风格。
 *
 * 设计原则：每个选项都必须有代价。
 * 高压迫能多抢出机会，但防线会被打穿；防线压上进攻更强，但怕反击；
 * 快节奏射门多，但射门质量下降。没有代价的选项等于没有选择。
 */

export type FormationId = '4-3-3' | '4-4-2' | '4-2-3-1' | '3-5-2';

export type PassingStyle = 'short' | 'mixed' | 'long';

/** 定位球打法：前点争顶 / 后点包抄 / 短传战术 */
export type SetPieceStyle = 'near' | 'far' | 'short';

export interface Tactics {
  formation: FormationId;
  /** 0-100，越高逼抢越凶、体能掉得越快 */
  pressing: number;
  /** 0-100，越高防线越靠前、进攻越强、越怕反击 */
  lineHeight: number;
  /** 0-100，越高节奏越快、机会多但质量低 */
  tempo: number;
  /** 0-100，越高越走边路 */
  width: number;
  passing: PassingStyle;
  /** 定位球打法 */
  setPiece: SetPieceStyle;
}

export const DEFAULT_TACTICS: Tactics = {
  formation: '4-3-3',
  pressing: 50,
  lineHeight: 50,
  tempo: 50,
  width: 50,
  passing: 'mixed',
  setPiece: 'near',
};

export interface Formation {
  id: FormationId;
  label: string;
  description: string;
  slots: Position[];
}

export const FORMATIONS: Record<FormationId, Formation> = {
  '4-3-3': {
    id: '4-3-3',
    label: '4-3-3',
    description: '攻守平衡，边锋负责拉开宽度',
    slots: ['GK', 'RB', 'CB', 'CB', 'LB', 'DM', 'CM', 'CM', 'RW', 'ST', 'LW'],
  },
  '4-4-2': {
    id: '4-4-2',
    label: '4-4-2',
    description: '传统双前锋，走边路传中，中场人数吃紧',
    slots: ['GK', 'RB', 'CB', 'CB', 'LB', 'RW', 'CM', 'CM', 'LW', 'ST', 'ST'],
  },
  '4-2-3-1': {
    id: '4-2-3-1',
    label: '4-2-3-1',
    description: '双后腰保护，前腰串联，控球稳但反击少',
    slots: ['GK', 'RB', 'CB', 'CB', 'LB', 'DM', 'DM', 'LW', 'AM', 'RW', 'ST'],
  },
  '3-5-2': {
    id: '3-5-2',
    label: '3-5-2',
    description: '三中卫加边翼卫，中场人数优势，边路空当大',
    slots: ['GK', 'CB', 'CB', 'CB', 'RB', 'LB', 'DM', 'CM', 'AM', 'ST', 'ST'],
  },
};

export const FORMATION_IDS: FormationId[] = ['4-3-3', '4-4-2', '4-2-3-1', '3-5-2'];

/** 阵型自带的倾向，叠加在滑块之上。 */
const FORMATION_MODS: Record<FormationId, Partial<TacticalModifiers>> = {
  '4-3-3': {},
  '4-4-2': { cross: 1.12, control: 0.97, defense: 0.98 },
  '4-2-3-1': { control: 1.06, counter: 0.94, attack: 0.94 },
  '3-5-2': { control: 1.04, defense: 0.96, cross: 1.06 },
};

export interface TacticalModifiers {
  /** 进攻评分倍率 */
  attack: number;
  /** 防守评分倍率 */
  defense: number;
  /** 控制力倍率 */
  control: number;
  /** 形成机会的概率倍率 */
  chance: number;
  /** 射门质量倍率 */
  xg: number;
  /** 传中类进攻的权重倍率 */
  cross: number;
  /** 反击类进攻的权重倍率 */
  counter: number;
}

function center(value: number): number {
  return Math.max(-1, Math.min(1, (value - 50) / 50));
}

export function tacticalModifiers(tactics: Tactics): TacticalModifiers {
  const press = center(tactics.pressing);
  const line = center(tactics.lineHeight);
  const tempo = center(tactics.tempo);
  const width = center(tactics.width);

  const passingShort = tactics.passing === 'short';
  const passingLong = tactics.passing === 'long';

  const mods: TacticalModifiers = {
    attack: 1 + 0.06 * line + 0.02 * tempo + (passingLong ? 0.02 : 0),
    defense: 1 - 0.07 * line - 0.05 * press + (passingShort ? 0.02 : 0),
    control: 1 + (passingShort ? 0.05 : passingLong ? -0.05 : 0) - 0.02 * press,
    chance: 1 + 0.09 * press + 0.05 * tempo + (passingLong ? 0.04 : passingShort ? -0.04 : 0),
    xg: 1 - 0.07 * tempo + (passingShort ? 0.02 : passingLong ? -0.02 : 0),
    cross: 1 + 0.35 * width,
    counter: 1 + 0.35 * line,
  };

  for (const [key, value] of Object.entries(FORMATION_MODS[tactics.formation])) {
    const typed = key as keyof TacticalModifiers;
    mods[typed] *= value as number;
  }

  return mods;
}

/** 给界面用的中文标签。 */
export const TACTIC_LABELS: Record<string, { label: string; low: string; high: string }> = {
  pressing: { label: '压迫强度', low: '收缩', high: '狂奔逼抢' },
  lineHeight: { label: '防线高度', low: '深度防守', high: '压上进攻' },
  tempo: { label: '比赛节奏', low: '控制', high: '快打' },
  width: { label: '进攻宽度', low: '中路渗透', high: '拉开边路' },
};
