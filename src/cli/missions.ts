import { buildLeague } from '../data/build.ts';
import { simulateSeason } from '../engine/season.ts';
import { TEAMS_BY_LEAGUE } from '../data/leagues.ts';
import {
  generateMissions,
  missionLabel,
  missionProgress,
} from '../domain/missions.ts';
import type { SeasonSummary } from '../domain/missions.ts';

/**
 * 董事会任务验证：
 *   node src/cli/missions.ts [球队id] [seed]
 *
 * 跑一个赛季，看看三项目标的实际完成情况。
 */

const teamId = process.argv[2] ?? 'real-madrid';
const seed = Number(process.argv[3] ?? 2026);

const league = buildLeague();
const entry = league.find((item) => item.team.id === teamId);
if (!entry) {
  console.log('找不到球队');
  process.exit(1);
}

const teams = TEAMS_BY_LEAGUE[entry.team.leagueId] ?? [];
const missions = generateMissions(seed, 1, entry.team, teams, 38);

console.log(`\n${entry.team.name} 的董事会任务（seed ${seed}）：`);
for (const mission of missions) {
  const rivalName = mission.rivalId ? (teams.find((t) => t.id === mission.rivalId)?.short ?? '') : '';
  const meta = missionLabel(mission, rivalName);
  console.log(`  - ${meta.title}（奖励 预算 +${mission.rewardBudget}M / 工资 +${mission.rewardWage}M）`);
}

const result = simulateSeason(league, 1, seed);
const myRow = result.table.find((row) => row.teamId === teamId);
const rivalId = missions.find((mission) => mission.id === 'rival')?.rivalId;

const summary: SeasonSummary = {
  scored: myRow?.goalsFor ?? 0,
  conceded: myRow?.goalsAgainst ?? 0,
  wins: myRow?.won ?? 0,
  cleanSheets: 0,
  rivalPoints: 0,
};

for (const match of result.matches) {
  const isHome = match.homeId === teamId;
  const isAway = match.awayId === teamId;
  // 只统计自己的比赛
  if (!isHome && !isAway) continue;
  const conceded = isHome ? match.awayGoals : match.homeGoals;
  const scored = isHome ? match.homeGoals : match.awayGoals;
  if (conceded === 0) summary.cleanSheets += 1;
  if (rivalId && (match.homeId === rivalId || match.awayId === rivalId)) {
    summary.rivalPoints += scored > conceded ? 3 : scored === conceded ? 1 : 0;
  }
}

console.log('\n赛季结果：');
for (const mission of missions) {
  const progress = missionProgress(mission, summary);
  const mark = progress.done ? '✓' : '✗';
  console.log(`  ${mark} ${mission.id}：${progress.current} / ${progress.target}`);
}
console.log(
  `\n联赛：第 ${result.table.findIndex((row) => row.teamId === teamId) + 1} 名，${myRow?.points ?? 0} 分`,
);
