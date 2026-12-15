import type { MatchResult, SeasonResult, TableRow, TeamWithSquad } from '../domain/types.ts';
import { seededRandom } from '../domain/rng.ts';
import { simulateDetailedMatch } from './match-sim.ts';

/**
 * 赛季：赛程 + 积分榜 + 射手榜。
 * M0 只做“跑完 38 轮、结果合理”，转会、伤病、战术都还没有。
 */

/** 单循环赛程：轮转法（circle method），保证每轮每队只踢一场。 */
export function buildSingleRoundRobin(teamIds: string[]): [string, string][][] {
  const ids = [...teamIds];
  if (ids.length % 2 !== 0) throw new Error('球队数量必须为偶数');

  const fixed = ids[0];
  const rotating = ids.slice(1);
  const half = ids.length / 2;
  const rounds: [string, string][][] = [];

  for (let r = 0; r < ids.length - 1; r++) {
    const round: [string, string][] = [];
    const first: [string, string] = [fixed, rotating[0]];
    round.push(r % 2 === 0 ? first : [first[1], first[0]]);

    for (let i = 1; i < half; i++) {
      const a = rotating[i];
      const b = rotating[rotating.length - i];
      round.push((r + i) % 2 === 0 ? [a, b] : [b, a]);
    }

    rounds.push(round);
    rotating.unshift(rotating.pop() as string);
  }
  return rounds;
}

/** 双循环：前半程 + 主客对调的后半程，共 38 轮。 */
export function buildSchedule(teamIds: string[]): [string, string][][] {
  const first = buildSingleRoundRobin(teamIds);
  const second = first.map((round) => round.map(([home, away]) => [away, home] as [string, string]));
  return [...first, ...second];
}

function emptyRow(teamId: string): TableRow {
  return { teamId, played: 0, won: 0, drawn: 0, lost: 0, goalsFor: 0, goalsAgainst: 0, points: 0 };
}

export function sortTable(rows: TableRow[]): TableRow[] {
  return [...rows].sort((a, b) => {
    if (b.points !== a.points) return b.points - a.points;
    const gdA = a.goalsFor - a.goalsAgainst;
    const gdB = b.goalsFor - b.goalsAgainst;
    if (gdB !== gdA) return gdB - gdA;
    if (b.goalsFor !== a.goalsFor) return b.goalsFor - a.goalsFor;
    return a.teamId.localeCompare(b.teamId);
  });
}

export function simulateSeason(league: TeamWithSquad[], season: number, seed: number): SeasonResult {
  const rand = seededRandom(`season:${season}:${seed}`);
  const byId = new Map(league.map((entry) => [entry.team.id, entry]));
  const schedule = buildSchedule(league.map((entry) => entry.team.id));

  const table = new Map<string, TableRow>();
  for (const entry of league) table.set(entry.team.id, emptyRow(entry.team.id));

  const scorers = new Map<string, number>();
  const matches: MatchResult[] = [];

  schedule.forEach((round, index) => {
    for (const [homeId, awayId] of round) {
      const home = byId.get(homeId);
      const away = byId.get(awayId);
      if (!home || !away) throw new Error(`赛程里出现未知球队：${homeId} / ${awayId}`);

      const detail = simulateDetailedMatch(
        { teamId: homeId, teamName: home.team.name, players: home.players },
        { teamId: awayId, teamName: away.team.name, players: away.players },
        rand,
        false,
      );

      const result: MatchResult = {
        round: index + 1,
        homeId,
        awayId,
        homeGoals: detail.homeGoals,
        awayGoals: detail.awayGoals,
        homeXg: detail.stats.xg[0],
        awayXg: detail.stats.xg[1],
        scorers: detail.events
          .filter((event) => event.type === 'goal' && event.playerId && event.teamId)
          .map((event) => ({
            playerId: event.playerId as string,
            teamId: event.teamId as string,
            minute: event.minute,
          })),
      };
      matches.push(result);

      const homeRow = table.get(homeId) as TableRow;
      const awayRow = table.get(awayId) as TableRow;

      homeRow.played += 1;
      awayRow.played += 1;
      homeRow.goalsFor += result.homeGoals;
      homeRow.goalsAgainst += result.awayGoals;
      awayRow.goalsFor += result.awayGoals;
      awayRow.goalsAgainst += result.homeGoals;

      if (result.homeGoals > result.awayGoals) {
        homeRow.won += 1;
        homeRow.points += 3;
        awayRow.lost += 1;
      } else if (result.homeGoals < result.awayGoals) {
        awayRow.won += 1;
        awayRow.points += 3;
        homeRow.lost += 1;
      } else {
        homeRow.drawn += 1;
        awayRow.drawn += 1;
        homeRow.points += 1;
        awayRow.points += 1;
      }

      for (const scorer of result.scorers) {
        scorers.set(scorer.playerId, (scorers.get(scorer.playerId) ?? 0) + 1);
      }
    }
  });

  return {
    season,
    matches,
    table: sortTable([...table.values()]),
    scorers,
  };
}
