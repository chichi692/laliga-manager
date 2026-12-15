/**
 * 俱乐部事件：连胜/连败触发的特殊事件。
 *
 * 两类：
 * - 连败 → 球迷抗议、堵大巴，处理方式影响球迷支持度和士气
 * - 连胜 → 赞助商上门，合同带“好条款”和“坏条款”，要权衡
 */

import { seededRandom } from './rng.ts';

export interface EventEffect {
  fans?: number;
  morale?: number;
  budget?: number;
  wage?: number;
  /** 该球员会提出离队 */
  unhappy?: string;
}

export interface SponsorClause {
  /** 赛季末排名低于这个名次就要赔钱 */
  minPosition: number;
  penalty: number;
}

export interface EventOption {
  id: string;
  label: string;
  detail: string;
  effect: EventEffect;
  clause?: SponsorClause;
}

export interface ClubEvent {
  id: string;
  kind: 'protest' | 'sponsor' | 'locker';
  title: string;
  text: string;
  options: EventOption[];
}

/** 更衣室事件：按球员和轮次生成，三种模板轮换 */
export function lockerEvent(
  round: number,
  playerId: string,
  playerName: string,
  seed: number,
): ClubEvent {
  const template = seed % 3;

  if (template === 0) {
    return {
      id: `locker:${round}:${playerId}`,
      kind: 'locker',
      title: '更衣室：要求加薪',
      text: `${playerName} 的经纪人在更衣室里放话：以他现在的表现，薪水配不上地位，要求俱乐部给个说法。`,
      options: [
        {
          id: 'raise',
          label: '同意加薪',
          detail: '工资空间 −4M · 士气 +5',
          effect: { wage: -4, morale: 5 },
        },
        {
          id: 'refuse',
          label: '拒绝，按合同办事',
          detail: '士气 −7 · 该球员想离队',
          effect: { morale: -7, unhappy: playerId },
        },
      ],
    };
  }

  if (template === 1) {
    return {
      id: `locker:${round}:${playerId}`,
      kind: 'locker',
      title: '更衣室：训练冲突',
      text: `${playerName} 在训练中和队友发生推搡，队内气氛紧张。`,
      options: [
        {
          id: 'fine',
          label: '罚款，立规矩',
          detail: '预算 +1M · 士气 −3',
          effect: { budget: 1, morale: -3 },
        },
        {
          id: 'mediate',
          label: '私下调解',
          detail: '预算 −2M · 士气 +5',
          effect: { budget: -2, morale: 5 },
        },
      ],
    };
  }

  return {
    id: `locker:${round}:${playerId}`,
    kind: 'locker',
    title: '更衣室：转会传闻',
    text: `有豪门对 ${playerName} 感兴趣，他的经纪人在媒体上暗示“球员想要新的挑战”。`,
    options: [
      {
        id: 'keep',
        label: '公开挽留',
        detail: '球迷 +3 · 士气 +4',
        effect: { fans: 3, morale: 4 },
      },
      {
        id: 'cold',
        label: '冷处理，不回应',
        detail: '士气 −4 · 该球员想离队',
        effect: { morale: -4, unhappy: playerId },
      },
    ],
  };
}


export function protestEvent(round: number): ClubEvent {
  return {
    id: `protest:${round}`,
    kind: 'protest',
    title: '球迷抗议',
    text: '球队遭遇三连败。球迷组织在训练基地外拉起横幅，部分极端球迷堵住了球队大巴，要求俱乐部给个说法。',
    options: [
      {
        id: 'apologize',
        label: '公开道歉并承诺改变',
        detail: '球迷 +8 · 士气 +2 · 预算 −5M',
        effect: { fans: 8, morale: 2, budget: -5 },
      },
      {
        id: 'closed',
        label: '封闭训练，拒绝回应',
        detail: '球迷 −6 · 士气 +8',
        effect: { fans: -6, morale: 8 },
      },
      {
        id: 'ignore',
        label: '不予理会',
        detail: '球迷 −12 · 士气 −4',
        effect: { fans: -12, morale: -4 },
      },
    ],
  };
}

/** 三连胜 / 三连败时返回对应事件，否则 null */
export function eventForStreak(
  type: 'win' | 'draw' | 'loss' | null,
  count: number,
  seed: number,
  round: number,
  strength: number,
  hasDeal: boolean,
): ClubEvent | null {
  if (type === 'loss' && count === 3) return protestEvent(round);

  if (type === 'win' && count === 3 && !hasDeal) {
    const rand = seededRandom(`sponsor:${seed}:${round}`);
    if (rand() < 0.6) return sponsorEvent(round, strength, Math.floor(rand() * 100));
  }
  return null;
}

export function sponsorEvent(round: number, strength: number, seed: number): ClubEvent {
  const minPosition = strength >= 84 ? 4 : strength >= 76 ? 8 : 14;
  const big = 18 + Math.round((seed % 7));
  const small = 8 + Math.round((seed % 5));

  return {
    id: `sponsor:${round}`,
    kind: 'sponsor',
    title: '赞助商上门',
    text: `三连胜带来的曝光引来了赞助商。对方给了两份合同，条款不一样，需要你拍板。`,
    options: [
      {
        id: 'big',
        label: '签大合同',
        detail: `预算 +${big}M · 工资 +6M · 若赛季末未进前 ${minPosition} 赔 ${big}M`,
        effect: { budget: big, wage: 6 },
        clause: { minPosition, penalty: big },
      },
      {
        id: 'small',
        label: '签稳健合同',
        detail: `预算 +${small}M · 工资 +3M · 无附加条款`,
        effect: { budget: small, wage: 3 },
      },
      {
        id: 'reject',
        label: '拒绝，专注比赛',
        detail: '球迷 +2 · 士气 +2',
        effect: { fans: 2, morale: 2 },
      },
    ],
  };
}
