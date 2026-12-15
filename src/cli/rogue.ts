import { buildLeague } from '../data/build.ts';
import { TEAMS_BY_LEAGUE } from '../data/leagues.ts';
import { seededRandom } from '../domain/rng.ts';
import { aggregateBoosts, draftCards, opponentFor } from '../domain/rogue.ts';
import { simulateDetailedMatch } from '../engine/match-sim.ts';

/**
 * Roguelike 验证：
 *   node src/cli/rogue.ts
 *
 * 模拟 200 局，每局 10 场，赢球后随机抽一张卡。
 * 看平均胜场和胜场分布，确认卡片叠加不会让模式失控。
 */

const league = buildLeague();
const teamEntry = league.find((entry) => entry.team.id === 'real-madrid');
if (!teamEntry) process.exit(1);
const team = teamEntry.team;
const leagueTeams = TEAMS_BY_LEAGUE[team.leagueId] ?? [];

const RUNS = 200;
const winsByRun: number[] = [];

for (let run = 0; run < RUNS; run++) {
  const seed = 1000 + run;
  let cards: string[] = [];
  let wins = 0;

  for (let stage = 0; stage < 10; stage++) {
    const opponent = opponentFor(stage, seed, leagueTeams, team.id);
    const opponentTeam = leagueTeams.find((item) => item.id === opponent.teamId);
    if (!opponentTeam) continue;

    const userIsHome = opponent.home;
    const homeId = userIsHome ? team.id : opponentTeam.id;
    const awayId = userIsHome ? opponentTeam.id : team.id;
    const boosts = aggregateBoosts(cards);
    const rand = seededRandom(`rogue-test:${seed}:${stage}`);

    const match = simulateDetailedMatch(
      {
        teamId: homeId,
        teamName: homeId,
        players: league.find((entry) => entry.team.id === homeId)?.players ?? [],
        boosts: userIsHome ? boosts : undefined,
      },
      {
        teamId: awayId,
        teamName: awayId,
        players: league.find((entry) => entry.team.id === awayId)?.players ?? [],
        boosts: userIsHome ? undefined : boosts,
      },
      rand,
      false,
    );

    const scored = userIsHome ? match.homeGoals : match.awayGoals;
    const conceded = userIsHome ? match.awayGoals : match.homeGoals;
    if (scored > conceded) {
      wins += 1;
      const options = draftCards(seededRandom(`rogue-draft-test:${seed}:${stage}`), cards);
      if (options.length > 0) cards.push(options[Math.floor(seededRandom(`pick:${seed}:${stage}`)() * options.length)].id);
    }
  }

  winsByRun.push(wins);
}

const avg = winsByRun.reduce((sum, value) => sum + value, 0) / winsByRun.length;
const distribution = new Map<number, number>();
for (const wins of winsByRun) distribution.set(wins, (distribution.get(wins) ?? 0) + 1);

console.log(`\n${RUNS} 局 × 10 场（皇马，随机抽卡）`);
console.log(`平均胜场：${avg.toFixed(2)}`);
console.log('胜场分布：');
for (const wins of [...distribution.keys()].sort((a, b) => a - b)) {
  const count = distribution.get(wins) ?? 0;
  console.log(`  ${wins} 胜：${count} 局（${((count / RUNS) * 100).toFixed(0)}%）`);
}
