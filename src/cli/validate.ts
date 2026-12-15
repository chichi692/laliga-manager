import { ALL_TEAMS } from '../data/leagues.ts';
import { SQUADS } from '../data/squads.ts';
import { generateSquad } from '../data/generated-squads.ts';
import { REAL_PLAYERS } from '../data/real-ratings.ts';

/**
 * 全量数据体检：96 队都要能排出首发。
 *   node src/cli/validate.ts
 */
let problems = 0;
let totalPlayers = 0;
let realSquads = 0;

for (const team of ALL_TEAMS) {
  const seeds = SQUADS[team.id] ?? generateSquad(team);
  const isReal = Boolean(SQUADS[team.id]);
  if (isReal) realSquads += 1;
  totalPlayers += seeds.length;

  if (seeds.length < 11) {
    console.log(`✗ ${team.name}：只有 ${seeds.length} 人，凑不齐首发`);
    problems += 1;
  }

  const goalkeepers = seeds.filter((seed) => seed[1] === 'GK').length;
  if (goalkeepers === 0) {
    console.log(`✗ ${team.name}：没有门将`);
    problems += 1;
  }

  const names = new Set(seeds.map((seed) => seed[0]));
  if (names.size !== seeds.length) {
    console.log(`✗ ${team.name}：名单里有重名`);
    problems += 1;
  }

  const overrides = REAL_PLAYERS[team.id] ?? {};
  for (const name of Object.keys(overrides)) {
    if (!names.has(name)) {
      console.log(`✗ ${team.name}：真实数据里的「${name}」不在名单中`);
      problems += 1;
    }
  }
}

console.log(`共 ${ALL_TEAMS.length} 队 / ${totalPlayers} 名球员，其中真实名单 ${realSquads} 队`);
console.log(problems === 0 ? '数据检查通过' : `发现 ${problems} 个问题`);
process.exitCode = problems === 0 ? 0 : 1;
