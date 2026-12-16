import type { Team } from './types.ts';
import type { Tactics } from './tactics.ts';
import { seededRandom } from './rng.ts';

/** 董事会赛季定位（给玩家一个“为什么踢”的理由） */
export function objectiveFor(team: Team): string {
  if (team.strength >= 86) return '董事会目标：夺冠';
  if (team.strength >= 80) return '董事会目标：前四（欧冠资格）';
  if (team.strength >= 74) return '董事会目标：争夺欧战席位';
  if (team.strength >= 69) return '董事会目标：稳居中游';
  return '董事会目标：保级';
}

/** 伤病类型：轻伤到重伤，恢复周数不同 */
export const INJURY_TYPES = [
  { id: 'knock', label: '碰撞硬伤', min: 1, max: 1 },
  { id: 'muscle', label: '肌肉拉伤', min: 2, max: 3 },
  { id: 'ligament', label: '韧带损伤', min: 4, max: 6 },
  { id: 'fracture', label: '骨折', min: 8, max: 12 },
] as const;

export function injuryLabel(type: string | undefined): string {
  return INJURY_TYPES.find((item) => item.id === type)?.label ?? '伤病';
}

/** AI 球队的固定战术风格：按队名 + 赛季确定性生成，便于赛前分析和克制 */
export function aiTactics(teamId: string, season: number): Tactics {
  const rand = seededRandom(`ai-tactics:${teamId}:${season}`);
  const formations = ['4-3-3', '4-4-2', '4-2-3-1', '3-5-2'];
  const formation = formations[Math.floor(rand() * formations.length)];
  return {
    formation,
    pressing: 35 + Math.floor(rand() * 50),
    lineHeight: 35 + Math.floor(rand() * 50),
    tempo: 40 + Math.floor(rand() * 45),
    width: 40 + Math.floor(rand() * 45),
    passing: (['short', 'mixed', 'long'] as const)[Math.floor(rand() * 3)],
    setPiece: (['near', 'far', 'short'] as const)[Math.floor(rand() * 3)],
  };
}

/** 把战术滑块归类成一句“主要打法” */
export function styleOf(tactics: Tactics): string {
  if (tactics.pressing >= 66) return '高位逼抢';
  if (tactics.pressing <= 40 && tactics.lineHeight <= 45) return '稳守反击';
  if (tactics.width >= 72) return '两翼齐飞';
  if (tactics.passing === 'long' || tactics.tempo >= 70) return '长传冲吊';
  if (tactics.passing === 'short' && tactics.tempo <= 48) return '控球渗透';
  return '均衡推进';
}
