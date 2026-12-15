import { buildLeague } from '../data/build.ts';
import { TEAMS } from '../data/teams.ts';
import { pickBestXI, rateTeam } from '../engine/match.ts';

/**
 * 校准工具：打印每队的首发评分，确认“俱乐部强度”确实传导到了比赛模型。
 *   node src/cli/ratings.ts
 */
const league = buildLeague();

const rows = league.map((entry) => {
  const rating = rateTeam(entry.players);
  const xi = pickBestXI(entry.players);
  return {
    team: entry.team,
    rating,
    xi,
    xiAverage: xi.reduce((sum, player) => sum + player.overall, 0) / xi.length,
    best: Math.max(...entry.players.map((player) => player.overall)),
    worst: Math.min(...entry.players.map((player) => player.overall)),
  };
});

rows.sort((a, b) => b.rating.attack + b.rating.defense - (a.rating.attack + a.rating.defense));

console.log('球队        强度  首发均  最高  最低   进攻   防守   门将');
for (const row of rows) {
  const name = row.team.short.padEnd(10, ' ');
  console.log(
    `${name}  ${String(row.team.strength).padStart(3)}  ${row.xiAverage.toFixed(1).padStart(5)}  ${String(row.best).padStart(4)}  ${String(row.worst).padStart(4)}  ${row.rating.attack.toFixed(1).padStart(5)}  ${row.rating.defense.toFixed(1).padStart(5)}  ${row.rating.goalkeeper.toFixed(1).padStart(5)}`,
  );
}

console.log('\n皇马首发：');
for (const player of rows.find((row) => row.team.id === 'real-madrid')?.xi ?? []) {
  console.log(`  ${player.position.padEnd(3)} ${player.name.padEnd(16, ' ')} ${player.overall}`);
}
