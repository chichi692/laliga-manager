import { buildLeague } from '../data/build.ts';
import { pickBestXI } from '../engine/match.ts';
import { FORMATIONS } from '../domain/tactics.ts';
import { seededRandom } from '../domain/rng.ts';
import { simulateDetailedMatch } from '../engine/match-sim.ts';
import {
  INSTRUCTION_OPTIONS,
  WEAKNESS_LABELS,
  boostsFromPicks,
  scoutReport,
  weaknessesFromXI,
} from '../domain/prep.ts';

/**
 * 针对性备战验证：
 *   node src/cli/prep.ts
 *
 * 1. 球探报告确实有 30% 左右是假情报
 * 2. 命中真实弱点的指令能提升对应进攻方式的数据
 * 3. 选错指令（没命中）没有加成
 */

const league = buildLeague();
const rm = league.find((entry) => entry.team.id === 'real-madrid');
const barca = league.find((entry) => entry.team.id === 'barcelona');
if (!rm || !barca) process.exit(1);

const barcaXI = pickBestXI(barca.players, FORMATIONS['4-3-3'].slots);
const real = weaknessesFromXI(barcaXI);
const label = (id: string): string => WEAKNESS_LABELS[id] ?? id;

console.log('\n巴塞罗那的真实弱点：');
for (const id of real) console.log(`  - ${label(id)}`);

// 报告准确率
let falseCount = 0;
const totalEntries = 400;
for (let i = 0; i < totalEntries / 2; i++) {
  const report = scoutReport(seededRandom(`scout-demo:${i}`), real);
  falseCount += report.filter((entry) => !entry.real).length;
}
console.log(`\n报告准确率：${(
  (1 - falseCount / totalEntries) * 100
).toFixed(0)}%（目标 70%，200 份报告 / 400 条情报）`);

// 加成效果
const MATCHES = 500;
interface Summary {
  shots: number;
  xg: number;
  goals: number;
}
function run(boosts: ReturnType<typeof boostsFromPicks>): Summary {
  const summary: Summary = { shots: 0, xg: 0, goals: 0 };
  for (let i = 0; i < MATCHES; i++) {
    const rand = seededRandom(`prep-match:${i}`);
    const match = simulateDetailedMatch(
      {
        teamId: rm!.team.id,
        teamName: rm!.team.name,
        players: rm!.players,
        boosts,
      },
      { teamId: barca!.team.id, teamName: barca!.team.name, players: barca!.players },
      rand,
      false,
    );
    summary.shots += match.stats.shots[0];
    summary.xg += match.stats.xg[0];
    summary.goals += match.homeGoals;
  }
  return summary;
}

const none = run({});
const correct = run(boostsFromPicks(real, real));
const wrong = run(boostsFromPicks(['press'].filter((id) => !real.includes(id)), real));

const fmt = (value: number): string => (value / MATCHES).toFixed(2);
console.log('\n                 场均射门   场均 xG   场均进球');
console.log(`不设针对          ${fmt(none.shots)}      ${fmt(none.xg)}      ${fmt(none.goals)}`);
console.log(`命中弱点          ${fmt(correct.shots)}      ${fmt(correct.xg)}      ${fmt(correct.goals)}`);
console.log(`选错指令          ${fmt(wrong.shots)}      ${fmt(wrong.xg)}      ${fmt(wrong.goals)}`);
console.log('\n命中弱点应该小幅提升 xG；选错指令应与不设针对完全一致。');
