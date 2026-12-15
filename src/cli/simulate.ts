import { buildSquad } from '../data/build.ts';
import { TEAMS_BY_LEAGUE, LEAGUE_BY_ID } from '../data/leagues.ts';
import { simulateSeason } from '../engine/season.ts';
import type { Player, Team } from '../domain/types.ts';

/**
 * 命令行：跑一个（或 N 个）赛季，验证引擎输出是否像真的。
 *
 *   node src/cli/simulate.ts                       跑西甲一个赛季
 *   node src/cli/simulate.ts --league pl           跑英超一个赛季
 *   node src/cli/simulate.ts --league seriea --seasons 40   意甲 40 赛季平衡校验
 */

interface Options {
  seasons: number;
  seed: number;
  league: string;
}

function parseArgs(argv: string[]): Options {
  const options: Options = { seasons: 1, seed: 2026, league: 'laliga' };
  for (let i = 0; i < argv.length; i++) {
    const arg = argv[i];
    if (arg === '--seasons') options.seasons = Number(argv[++i] ?? 1);
    else if (arg === '--seed') options.seed = Number(argv[++i] ?? 2026);
    else if (arg === '--league') options.league = String(argv[++i] ?? 'laliga');
  }
  return options;
}

function buildLeagueFor(leagueId: string): { team: Team; players: Player[] }[] {
  const teams = TEAMS_BY_LEAGUE[leagueId];
  if (!teams) {
    console.error(`未知联赛：${leagueId}，可选：${Object.keys(TEAMS_BY_LEAGUE).join(' / ')}`);
    process.exit(1);
  }
  return teams.map((team) => ({ team, players: buildSquad(team) }));
}

function displayWidth(text: string): number {
  let width = 0;
  for (const char of text) {
    const code = char.codePointAt(0) ?? 0;
    width += code > 0x2e80 && code < 0xf900 ? 2 : 1;
  }
  return width;
}

function pad(text: string, width: number, align: 'left' | 'right' = 'left'): string {
  const gap = Math.max(0, width - displayWidth(text));
  return align === 'left' ? text + ' '.repeat(gap) : ' '.repeat(gap) + text;
}

function printSingleSeason(leagueId: string, season: number, seed: number): void {
  const teams = TEAMS_BY_LEAGUE[leagueId] ?? [];
  const teamNames = new Map(teams.map((team) => [team.id, team.short]));
  const league = buildLeagueFor(leagueId);
  const result = simulateSeason(league, season, seed);
  const players = new Map(league.flatMap((entry) => entry.players.map((player) => [player.id, player])));

  console.log(`\n${LEAGUE_BY_ID.get(leagueId)?.short ?? leagueId} — 第 ${season} 赛季（seed ${seed}）\n`);

  const header =
    pad('名次', 4, 'right') +
    '  ' +
    pad('球队', 12) +
    pad('场', 4, 'right') +
    pad('胜', 4, 'right') +
    pad('平', 4, 'right') +
    pad('负', 4, 'right') +
    pad('进', 5, 'right') +
    pad('失', 5, 'right') +
    pad('净', 5, 'right') +
    pad('分', 5, 'right');
  console.log(header);
  console.log('-'.repeat(displayWidth(header)));

  result.table.forEach((row, index) => {
    const gd = row.goalsFor - row.goalsAgainst;
    console.log(
      pad(String(index + 1), 4, 'right') +
        '  ' +
        pad(teamNames.get(row.teamId) ?? row.teamId, 12) +
        pad(String(row.played), 4, 'right') +
        pad(String(row.won), 4, 'right') +
        pad(String(row.drawn), 4, 'right') +
        pad(String(row.lost), 4, 'right') +
        pad(String(row.goalsFor), 5, 'right') +
        pad(String(row.goalsAgainst), 5, 'right') +
        pad(gd > 0 ? `+${gd}` : String(gd), 5, 'right') +
        pad(String(row.points), 5, 'right'),
    );
  });

  console.log('\n射手榜');
  const topScorers = [...result.scorers.entries()]
    .sort((a, b) => b[1] - a[1])
    .slice(0, 10);
  topScorers.forEach(([playerId, goals], index) => {
    const player = players.get(playerId);
    const team = player ? teamNames.get(player.teamId) : undefined;
    console.log(
      `${pad(String(index + 1), 3, 'right')}. ${pad(player?.name ?? playerId, 20)} ${pad(team ?? '', 10)} ${goals} 球`,
    );
  });

  const totalGoals = result.matches.reduce((sum, match) => sum + match.homeGoals + match.awayGoals, 0);
  console.log(`\n场均进球 ${(totalGoals / result.matches.length).toFixed(2)} · 总场次 ${result.matches.length}`);

  const champions = result.table[0].points;
  const bottom = result.table[result.table.length - 1].points;
  console.log(`冠军 ${champions} 分 · 垫底 ${bottom} 分`);
}

function printAggregate(leagueId: string, seasons: number, seed: number): void {
  const teams = TEAMS_BY_LEAGUE[leagueId] ?? [];
  const teamNames = new Map(teams.map((team) => [team.id, team.short]));
  const league = buildLeagueFor(leagueId);

  let matches = 0;
  let goals = 0;
  let homeWins = 0;
  let draws = 0;
  let awayWins = 0;
  const championPoints: number[] = [];
  const bottomPoints: number[] = [];
  const pointsByTeam = new Map<string, number[]>();

  for (let season = 1; season <= seasons; season++) {
    const result = simulateSeason(league, season, seed);
    for (const match of result.matches) {
      matches += 1;
      const total = match.homeGoals + match.awayGoals;
      goals += total;
      if (match.homeGoals > match.awayGoals) homeWins += 1;
      else if (match.homeGoals < match.awayGoals) awayWins += 1;
      else draws += 1;
    }
    championPoints.push(result.table[0].points);
    bottomPoints.push(result.table[result.table.length - 1].points);
    result.table.forEach((row, index) => {
      const list = pointsByTeam.get(row.teamId) ?? [];
      list.push(index + 1);
      pointsByTeam.set(row.teamId, list);
    });
  }

  const avg = (values: number[]): number => values.reduce((sum, value) => sum + value, 0) / values.length;
  const pct = (value: number): string => `${((value / matches) * 100).toFixed(1)}%`;
  const range = (values: number[]): string => `${Math.min(...values)}-${Math.max(...values)}`;
  const is18 = teams.length === 18;

  console.log(`\n${LEAGUE_BY_ID.get(leagueId)?.short ?? leagueId}：模拟 ${seasons} 个赛季 / ${matches} 场\n`);
  console.log(`场均进球      ${(goals / matches).toFixed(2)}       目标 2.4-3.0`);
  console.log(`主胜 / 平 / 客胜  ${pct(homeWins)} / ${pct(draws)} / ${pct(awayWins)}   目标 44-48 / 23-27 / 28-32`);
  console.log(
    `冠军积分      平均 ${avg(championPoints).toFixed(1)}，区间 ${range(championPoints)}   ${is18 ? '目标 74-82（34 轮）' : '目标 85-92（38 轮）'}`,
  );
  console.log(
    `垫底积分      平均 ${avg(bottomPoints).toFixed(1)}，区间 ${range(bottomPoints)}   ${is18 ? '目标 22-28（34 轮）' : '目标 25-30（38 轮）'}`,
  );

  console.log('\n平均排名（越低越强）');
  const ranking = [...pointsByTeam.entries()]
    .map(([teamId, positions]) => ({ teamId, average: avg(positions) }))
    .sort((a, b) => a.average - b.average);
  for (const entry of ranking) {
    console.log(`  ${pad(teamNames.get(entry.teamId) ?? entry.teamId, 10)} ${entry.average.toFixed(1)}`);
  }
}

const options = parseArgs(process.argv.slice(2));
if (options.seasons <= 1) printSingleSeason(options.league, 1, options.seed);
else printAggregate(options.league, options.seasons, options.seed);
