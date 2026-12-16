import type { Team } from './types.ts';
import { seededRandom } from './rng.ts';
import type { CupMatch } from './cup.ts';

/**
 * 欧战：32 队单场淘汰（1/16 → 1/8 → 1/4 → 半决赛 → 决赛）。
 * 参赛队 = 五大联赛各前 6 + 2 支外卡；平局点球决胜。
 * 赛事插在联赛第 6、14、22、30、36 轮之后。
 */

export type EuropeComp = 'ucl' | 'uel' | 'uecl';

export interface EuropeState {
  comp: EuropeComp;
  stage: number;
  rounds: CupMatch[][];
  userAlive: boolean;
  champion?: string;
}

export const EUROPE_CHECKPOINTS = [6, 14, 22, 30, 36];

export function europeRoundName(stage: number): string {
  return ['1/16 决赛', '1/8 决赛', '1/4 决赛', '半决赛', '决赛'][stage] ?? '已结束';
}

/** 用给定的 32 支球队创建赛事（顺序随机） */
export function createEurope(
  seed: number,
  participantIds: string[],
  userId: string,
  comp: EuropeComp = 'ucl',
): EuropeState {
  const rand = seededRandom(`europe-draw:${comp}:${seed}`);
  const teams = [...new Set(participantIds)].slice(0, 32);

  for (let i = teams.length - 1; i > 0; i--) {
    const j = Math.floor(rand() * (i + 1));
    [teams[i], teams[j]] = [teams[j], teams[i]];
  }

  const pairs: CupMatch[] = [];
  for (let i = 0; i + 1 < teams.length; i += 2) {
    pairs.push({ homeId: teams[i], awayId: teams[i + 1] });
  }

  return {
    comp,
    stage: 0,
    rounds: [pairs],
    userAlive: pairs.some((m) => m.homeId === userId || m.awayId === userId),
  };
}

export function userEuropeMatch(state: EuropeState, userId: string): CupMatch | undefined {
  return state.rounds[state.stage]?.find(
    (match) => match.homeId === userId || match.awayId === userId,
  );
}

export function europeOpponent(state: EuropeState, userId: string): string | undefined {
  const match = userEuropeMatch(state, userId);
  if (!match) return undefined;
  return match.homeId === userId ? match.awayId : match.homeId;
}

/** 结算当前轮并推进；平局用点球随机决出 */
export function simulateEuropeStage(
  state: EuropeState,
  simulate: (match: CupMatch) => { homeGoals: number; awayGoals: number },
  rand: () => number,
  userId: string,
): void {
  const matches = state.rounds[state.stage] ?? [];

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

  state.userAlive = winners.includes(userId);

  if (state.stage === 4) {
    state.stage = 5;
    state.champion = winners[0];
    return;
  }

  const next: CupMatch[] = [];
  for (let i = 0; i + 1 < winners.length; i += 2) {
    next.push({ homeId: winners[i], awayId: winners[i + 1] });
  }
  state.rounds.push(next);
  state.stage += 1;
}

/**
 * 欧战资格：五大联赛各取前 6，剩余名额按实力补足 32 队。
 * tables: 联赛 id → 按积分排序的队 id
 */
export function europeParticipants(
  leagueOrder: { leagueId: string; teamIds: string[] }[],
  allTeams: Team[],
  exclude: string[] = [],
): string[] {
  const picked: string[] = [];
  for (const league of leagueOrder) {
    for (const id of league.teamIds.slice(0, 6)) {
      if (!picked.includes(id) && !exclude.includes(id)) picked.push(id);
    }
  }

  if (picked.length < 32) {
    const rest = allTeams
      .filter((team) => !picked.includes(team.id) && !exclude.includes(team.id))
      .sort((a, b) => b.strength - a.strength);
    for (const team of rest) {
      if (picked.length >= 32) break;
      picked.push(team.id);
    }
  }

  return picked.slice(0, 32);
}
