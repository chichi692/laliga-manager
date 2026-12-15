import { buildLeague } from '../data/build.ts';
import { seededRandom } from '../domain/rng.ts';
import { askingPrice, formatMoney, playerValue, startingBudget } from '../data/value.ts';
import { TRAINING_OPTIONS, trainPlayer } from '../engine/training.ts';
import type { TrainingFocus } from '../engine/training.ts';
import { ATTRIBUTE_LABELS } from '../domain/types.ts';

/**
 * 训练与身价验证：
 *   node src/cli/training.ts
 *
 * 1. 身价曲线是否合理
 * 2. 一个赛季 38 周训练后，球员属性能涨多少
 */

const league = buildLeague();
const realMadrid = league.find((entry) => entry.team.id === 'real-madrid');
if (!realMadrid) process.exit(1);

console.log('\n身价样例');
for (const player of [...realMadrid.players].sort((a, b) => b.overall - a.overall).slice(0, 6)) {
  console.log(
    `  ${player.name.padEnd(12, ' ')} ${player.position.padEnd(3)} ${Math.round(player.overall)} 分 ${player.age} 岁  身价 ${formatMoney(playerValue(player))}  要价 ${formatMoney(askingPrice(player))}`,
  );
}
console.log(`  初始预算（皇马）${formatMoney(startingBudget(89))}，保级队 ${formatMoney(startingBudget(65))}`);

const seasonWeeks = 38;

for (const focus of ['attack', 'fitness', 'recovery'] as TrainingFocus[]) {
  const rand = seededRandom(`training-demo:${focus}`);
  let players = realMadrid.players.map((player) => ({ ...player }));
  let totalGains = 0;
  let totalLosses = 0;
  const before = new Map(players.map((player) => [player.id, { ...player.attributes }]));

  for (let week = 0; week < seasonWeeks; week++) {
    players = players.map((player) => {
      const outcome = trainPlayer(player, focus, rand);
      totalGains += outcome.gains.length;
      totalLosses += outcome.declines.length;
      return { ...player, attributes: outcome.attributes };
    });
  }

  const changed = players
    .map((player) => {
      const start = before.get(player.id)!;
      const keys = (Object.keys(player.attributes) as (keyof typeof player.attributes)[]).filter(
        (key) => player.attributes[key] !== start[key],
      );
      return { name: player.name, age: player.age, keys, attributes: player.attributes, start };
    })
    .filter((entry) => entry.keys.length > 0)
    .slice(0, 4);

  const option = TRAINING_OPTIONS.find((item) => item.id === focus)!;
  console.log(`\n38 周「${option.label}」：共 +${totalGains} / -${totalLosses} 点属性`);
  for (const entry of changed) {
    const detail = entry.keys
      .map((key) => `${ATTRIBUTE_LABELS[key]} ${entry.start[key]}→${entry.attributes[key]}`)
      .join('，');
    console.log(`  ${entry.name}（${entry.age} 岁）${detail}`);
  }
}
