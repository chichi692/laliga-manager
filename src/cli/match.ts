import { buildLeague } from '../data/build.ts';
import { seededRandom } from '../domain/rng.ts';
import { simulateDetailedMatch } from '../engine/match-sim.ts';

/**
 * 单场比赛预览：
 *   node src/cli/match.ts real-madrid barcelona
 *   node src/cli/match.ts --list
 */

const args = process.argv.slice(2);

if (args.includes('--list')) {
  const league = buildLeague();
  for (const entry of league) {
    console.log(`${entry.team.id.padEnd(14, ' ')} ${entry.team.name}`);
  }
  process.exit(0);
}

const homeId = args[0] ?? 'real-madrid';
const awayId = args[1] ?? 'barcelona';
const seedText = args[2] ?? 'demo';

const league = buildLeague();
const home = league.find((entry) => entry.team.id === homeId);
const away = league.find((entry) => entry.team.id === awayId);

if (!home || !away) {
  console.log(`找不到球队：${homeId} / ${awayId}，用 --list 查看可用 id`);
  process.exit(1);
}

const rand = seededRandom(`match:${seedText}`);
const match = simulateDetailedMatch(
  { teamId: home.team.id, teamName: home.team.name, players: home.players },
  { teamId: away.team.id, teamName: away.team.name, players: away.players },
  rand,
  true,
);

console.log(`\n${home.team.name} ${match.homeGoals} - ${match.awayGoals} ${away.team.name}\n`);
for (const event of match.events) {
  const tag = event.scene ? ' [镜头]' : '';
  console.log(`${String(event.minute).padStart(2, ' ')}'  ${event.text ?? event.type}${tag}`);
}

const s = match.stats;
console.log('\n技术统计');
console.log(`控球    ${s.possession[0]}% - ${s.possession[1]}%`);
console.log(`射门    ${s.shots[0]} - ${s.shots[1]}`);
console.log(`射正    ${s.onTarget[0]} - ${s.onTarget[1]}`);
console.log(`xG      ${s.xg[0].toFixed(2)} - ${s.xg[1].toFixed(2)}`);
console.log(`角球    ${s.corners[0]} - ${s.corners[1]}`);
console.log(`扑救    ${s.saves[0]} - ${s.saves[1]}`);
console.log(`黄牌    ${s.cards[0]} - ${s.cards[1]}`);
console.log(`镜头数  ${match.events.filter((event) => event.scene).length}`);
