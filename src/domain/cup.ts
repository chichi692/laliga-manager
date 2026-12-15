import type { Team } from './types.ts';
import { seededRandom } from './rng.ts';

/**
 * 国内杯赛：16 队单场淘汰，四轮（1/8、1/4、半决赛、决赛）。
 *
 * 杯赛插在联赛的周中档期：第 9、17、25、33 轮之后各打一轮。
 * 玩家被淘汰后，剩余轮次自动模拟，不阻塞联赛。
 */

export interface CupMatch {
  homeId: string;
  awayId: string;
  homeGoals?: number;
  awayGoals?: number;
}

export interface CupState {
  /** 0=1/8, 1=1/4, 2=半决赛, 3=决赛, 4=已结束 */
  stage: number;
  rounds: CupMatch[][];
  userAlive: boolean;
  champion?: string;
}

export const CUP_CHECKPOINTS = [9, 17, 25, 33];

export function cupRoundName(stage: number): string {
  return ['1/8 决赛', '1/4 决赛', '半决赛', '决赛'][stage] ?? '已结束';
}

export function createCup(seed: number, leagueTeams: Team[], userId: string): CupState {
  const rand = seededRandom(`cup-draw:${seed}`);
  const others = leagueTeams.filter((team) => team.id !== userId).map((team) => team.id);

  for (let i = others.length - 1; i > 0; i--) {
    const j = Math.floor(rand() * (i + 1));
    [others[i], others[j]] = [others[j], others[i]];
  }

  const teams = [userId, ...others.slice(0, 15)];
  for (let i = teams.length - 1; i > 0; i--) {
    const j = Math.floor(rand() * (i + 1));
    [teams[i], teams[j]] = [teams[j], teams[i]];
  }

  const pairs: CupMatch[] = [];
  for (let i = 0; i < teams.length; i += 2) {
    pairs.push({ homeId: teams[i], awayId: teams[i + 1] });
  }

  return { stage: 0, rounds: [pairs], userAlive: true };
}

export function userCupMatch(cup: CupState, userId: string): CupMatch | undefined {
  return cup.rounds[cup.stage]?.find(
    (match) => match.homeId === userId || match.awayId === userId,
  );
}

export function cupOpponent(cup: CupState, userId: string): string | undefined {
  const match = userCupMatch(cup, userId);
  if (!match) return undefined;
  return match.homeId === userId ? match.awayId : match.homeId;
}

/**
 * 结算当前轮：补齐没打的比分，决出晋级者，生成下一轮。
 * 平局用点球随机决出胜者。
 */
export function simulateCupStage(
  cup: CupState,
  simulate: (match: CupMatch) => { homeGoals: number; awayGoals: number },
  rand: () => number,
  userId: string,
): void {
  const matches = cup.rounds[cup.stage] ?? [];

  for (const match of matches) {
    if (match.homeGoals === undefined) {
      const result = simulate(match);
      match.homeGoals = result.homeGoals;
      match.awayGoals = result.awayGoals;
    }
  }

  const winners = matches.map((match) => {
    const home = match.homeGoals ?? 0;
    const away = match.awayGoals ?? 0;
    if (home > away) return match.homeId;
    if (away > home) return match.awayId;
    return rand() < 0.5 ? match.homeId : match.awayId;
  });

  cup.userAlive = winners.includes(userId);

  if (cup.stage === 3) {
    cup.stage = 4;
    cup.champion = winners[0];
    return;
  }

  const next: CupMatch[] = [];
  for (let i = 0; i < winners.length; i += 2) {
    next.push({ homeId: winners[i], awayId: winners[i + 1] });
  }
  cup.rounds.push(next);
  cup.stage += 1;
}
