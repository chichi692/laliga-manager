import type { AttributeKey, Attributes, Player } from '../domain/types.ts';
import { clamp } from '../domain/rng.ts';

/**
 * 每周训练。
 *
 * 设计：
 * - 每个训练重点都会消耗或恢复体能
 * - 年轻球员更容易涨能力，31 岁以后开始掉速度/体能
 * - 涨的是具体属性，不是“总评”，所以训练方向会改变球员类型
 */

export type TrainingFocus = 'recovery' | 'fitness' | 'attack' | 'defense' | 'technique';

export interface TrainingOption {
  id: TrainingFocus;
  label: string;
  description: string;
  /** 每周体能变化 */
  condition: number;
  /** 会成长的属性 */
  attributes: AttributeKey[];
}

export const TRAINING_OPTIONS: TrainingOption[] = [
  {
    id: 'recovery',
    label: '恢复调整',
    description: '两个训练日全部用来恢复，体能回升最多，但基本不涨能力',
    condition: 0,
    attributes: [],
  },
  {
    id: 'fitness',
    label: '体能训练',
    description: '练体能和力量，训练日消耗较小',
    condition: 3,
    attributes: ['stamina', 'strength'],
  },
  {
    id: 'attack',
    label: '进攻训练',
    description: '练射门、跑位和技术，训练日消耗大',
    condition: 8,
    attributes: ['finishing', 'positioning', 'technique'],
  },
  {
    id: 'defense',
    label: '防守训练',
    description: '练防守、对抗和站位，训练日消耗大',
    condition: 8,
    attributes: ['defending', 'positioning', 'strength'],
  },
  {
    id: 'technique',
    label: '技术训练',
    description: '练传球、视野和技术，训练日消耗大',
    condition: 8,
    attributes: ['passing', 'vision', 'technique'],
  },
];

/** 单日恢复：按缺口比例回血，年轻和耐力好的球员恢复更快 */
export function recoverCondition(player: Player, condition: number, rate: number): number {
  const ageFactor = player.age <= 23 ? 1.15 : player.age >= 31 ? 0.85 : 1;
  const staminaFactor = 1 + ((player.attributes.stamina - 60) / 100) * 0.25;
  const factor = Math.max(0.02, Math.min(0.45, rate * ageFactor * staminaFactor));
  return condition + (100 - condition) * factor;
}

export interface TrainingOutcome {
  attributes: Attributes;
  conditionDelta: number;
  /** 提升的属性 */
  gains: AttributeKey[];
  /** 下降的属性 */
  declines: AttributeKey[];
}

function growthChance(age: number): number {
  if (age <= 20) return 0.12;
  if (age <= 23) return 0.07;
  if (age <= 27) return 0.035;
  if (age <= 30) return 0.01;
  return 0.003;
}

export function trainPlayer(player: Player, focus: TrainingFocus, rand: () => number): TrainingOutcome {
  const option = TRAINING_OPTIONS.find((item) => item.id === focus) ?? TRAINING_OPTIONS[0];
  const attributes: Attributes = { ...player.attributes };
  const gains: AttributeKey[] = [];
  const declines: AttributeKey[] = [];

  if (option.attributes.length > 0 && rand() < growthChance(player.age)) {
    const key = option.attributes[Math.floor(rand() * option.attributes.length)];
    if (attributes[key] < 99) {
      attributes[key] += 1;
      gains.push(key);
    }
  }

  // 31 岁以后每年都会悄悄掉一点速度/体能
  if (player.age >= 31 && rand() < 0.08) {
    const key: AttributeKey = rand() < 0.5 ? 'pace' : 'stamina';
    if (attributes[key] > 30) {
      attributes[key] -= 1;
      declines.push(key);
    }
  }

  return {
    attributes,
    conditionDelta: option.condition,
    gains,
    declines,
  };
}

export function clampCondition(value: number): number {
  return clamp(Math.round(value), 0, 100);
}
