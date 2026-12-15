import type { Team } from './types.ts';
import { seededRandom } from './rng.ts';

/**
 * 董事会任务链。
 *
 * 每个赛季给 3 条任务：一条“死敌任务” + 两条从目标池里抽。
 * 任务完成会在赛季末结算，给转会预算和工资空间。
 * 目标数值按俱乐部强度和联赛轮次缩放，弱队和 18 队联赛都不会吃亏。
 */

export type MissionId = 'goals' | 'conceded' | 'wins' | 'cleanSheets' | 'rival';

export interface Mission {
  id: MissionId;
  target: number;
  rewardBudget: number;
  rewardWage: number;
  rivalId?: string;
}

export interface SeasonSummary {
  scored: number;
  conceded: number;
  wins: number;
  cleanSheets: number;
  rivalPoints: number;
}

export interface MissionProgress {
  current: number;
  target: number;
  done: boolean;
}

/** 固定死敌，其余按强度找最接近的同联赛球队 */
const FIXED_RIVALS: Record<string, string> = {
  'real-madrid': 'barcelona',
  barcelona: 'real-madrid',
  atletico: 'real-madrid',
  'man-city': 'man-united',
  'man-united': 'man-city',
  liverpool: 'everton',
  everton: 'liverpool',
  arsenal: 'tottenham',
  tottenham: 'arsenal',
  inter: 'milan',
  milan: 'inter',
  juventus: 'torino',
  napoli: 'roma',
  roma: 'napoli',
  bayern: 'dortmund',
  dortmund: 'bayern',
  psg: 'marseille',
  marseille: 'psg',
};

export function pickRival(team: Team, leagueTeams: Team[]): string {
  const fixed = FIXED_RIVALS[team.id];
  if (fixed && leagueTeams.some((item) => item.id === fixed)) return fixed;

  const others = leagueTeams
    .filter((item) => item.id !== team.id)
    .sort(
      (a, b) => Math.abs(a.strength - team.strength) - Math.abs(b.strength - team.strength),
    );
  return others[0]?.id ?? team.id;
}

export function generateMissions(
  seed: number,
  season: number,
  team: Team,
  leagueTeams: Team[],
  rounds: number,
): Mission[] {
  const scale = rounds / 38;
  const strength = team.strength;
  const rivalId = pickRival(team, leagueTeams);

  const pool: Mission[] = [
    {
      id: 'goals',
      target: Math.round((36 + (strength - 65) * 1.1) * scale),
      rewardBudget: 12,
      rewardWage: 4,
    },
    {
      id: 'conceded',
      target: Math.round((72 - (strength - 65) * 0.9) * scale),
      rewardBudget: 12,
      rewardWage: 4,
    },
    {
      id: 'wins',
      target: Math.round((9 + (strength - 65) * 0.4) * scale),
      rewardBudget: 15,
      rewardWage: 5,
    },
    {
      id: 'cleanSheets',
      target: Math.max(3, Math.round((4 + (strength - 65) * 0.25) * scale)),
      rewardBudget: 10,
      rewardWage: 3,
    },
  ];

  const rand = seededRandom(`missions:${seed}:${season}`);
  // 洗牌后取两条
  for (let i = pool.length - 1; i > 0; i--) {
    const j = Math.floor(rand() * (i + 1));
    [pool[i], pool[j]] = [pool[j], pool[i]];
  }

  return [
    { id: 'rival', target: Math.max(3, Math.round(4 * scale)), rewardBudget: 14, rewardWage: 4, rivalId },
    ...pool.slice(0, 2),
  ];
}

export function missionProgress(mission: Mission, summary: SeasonSummary): MissionProgress {
  switch (mission.id) {
    case 'goals':
      return { current: summary.scored, target: mission.target, done: summary.scored >= mission.target };
    case 'conceded':
      return { current: summary.conceded, target: mission.target, done: summary.conceded <= mission.target };
    case 'wins':
      return { current: summary.wins, target: mission.target, done: summary.wins >= mission.target };
    case 'cleanSheets':
      return {
        current: summary.cleanSheets,
        target: mission.target,
        done: summary.cleanSheets >= mission.target,
      };
    case 'rival':
      return {
        current: summary.rivalPoints,
        target: mission.target,
        done: summary.rivalPoints >= mission.target,
      };
    default:
      return { current: 0, target: mission.target, done: false };
  }
}

export function missionLabel(mission: Mission, rivalName: string): { title: string; detail: string } {
  switch (mission.id) {
    case 'goals':
      return { title: `赛季进球 ≥ ${mission.target}`, detail: '董事会想看到有观赏性的进攻' };
    case 'conceded':
      return { title: `赛季失球 ≤ ${mission.target}`, detail: '防守是董事会最看重的底线' };
    case 'wins':
      return { title: `至少赢下 ${mission.target} 场`, detail: '稳定拿分比偶尔爆冷更重要' };
    case 'cleanSheets':
      return { title: `至少 ${mission.target} 场零封`, detail: '零封奖金另算' };
    case 'rival':
      return {
        title: `对 ${rivalName} 两回合拿到 ${mission.target} 分`,
        detail: '死敌比赛是球迷最在意的',
      };
    default:
      return { title: '未知任务', detail: '' };
  }
}
