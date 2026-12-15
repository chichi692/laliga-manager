import { buildLeague } from '../data/build.ts';
import { seededRandom } from '../domain/rng.ts';
import { simulateDetailedMatch } from '../engine/match-sim.ts';
import { DEFAULT_TACTICS } from '../domain/tactics.ts';
import type { Tactics } from '../domain/tactics.ts';

/**
 * 战术验证：同一场比赛打 N 次，比较不同战术的实际效果。
 *   node src/cli/tactics.ts [对手id]
 *
 * 好的战术选项应该同时体现收益和代价，例如：
 *   高压迫 → 射门多，但被反击失球也多
 *   深防线 → 失球少，但进攻乏力
 */

const opponentId = process.argv[2] ?? 'betis';
const MATCHES = 400;

const league = buildLeague();
const home = league.find((entry) => entry.team.id === 'real-madrid');
const away = league.find((entry) => entry.team.id === opponentId);
if (!home || !away) {
  console.log('找不到球队，检查 id');
  process.exit(1);
}

interface Preset {
  name: string;
  tactics: Tactics;
}

const presets: Preset[] = [
  { name: '默认 4-3-3', tactics: DEFAULT_TACTICS },
  { name: '高位压迫', tactics: { ...DEFAULT_TACTICS, pressing: 90, lineHeight: 65 } },
  { name: '深度防守', tactics: { ...DEFAULT_TACTICS, pressing: 25, lineHeight: 15 } },
  { name: '快节奏', tactics: { ...DEFAULT_TACTICS, tempo: 90, width: 65 } },
  { name: '控球慢打', tactics: { ...DEFAULT_TACTICS, tempo: 20, passing: 'short' } },
  { name: '长传冲吊', tactics: { ...DEFAULT_TACTICS, passing: 'long', width: 90, tempo: 70 } },
  { name: '4-4-2 传中', tactics: { ...DEFAULT_TACTICS, formation: '4-4-2', width: 85 } },
  { name: '4-2-3-1 控球', tactics: { ...DEFAULT_TACTICS, formation: '4-2-3-1', passing: 'short' } },
];

interface Summary {
  goalsFor: number;
  goalsAgainst: number;
  shotsFor: number;
  shotsAgainst: number;
  xgFor: number;
  xgAgainst: number;
  wins: number;
  draws: number;
  losses: number;
}

function run(tactics: Tactics): Summary {
  const summary: Summary = {
    goalsFor: 0,
    goalsAgainst: 0,
    shotsFor: 0,
    shotsAgainst: 0,
    xgFor: 0,
    xgAgainst: 0,
    wins: 0,
    draws: 0,
    losses: 0,
  };

  for (let i = 0; i < MATCHES; i++) {
    const rand = seededRandom(`tactics:${i}:${opponentId}`);
    const match = simulateDetailedMatch(
      { teamId: home!.team.id, teamName: home!.team.name, players: home!.players, tactics },
      { teamId: away!.team.id, teamName: away!.team.name, players: away!.players },
      rand,
      false,
    );
    summary.goalsFor += match.homeGoals;
    summary.goalsAgainst += match.awayGoals;
    summary.shotsFor += match.stats.shots[0];
    summary.shotsAgainst += match.stats.shots[1];
    summary.xgFor += match.stats.xg[0];
    summary.xgAgainst += match.stats.xg[1];
    if (match.homeGoals > match.awayGoals) summary.wins += 1;
    else if (match.homeGoals === match.awayGoals) summary.draws += 1;
    else summary.losses += 1;
  }

  return summary;
}

function pad(text: string, width: number, align: 'left' | 'right' = 'left'): string {
  let display = 0;
  for (const char of text) display += (char.codePointAt(0) ?? 0) > 0x2e80 ? 2 : 1;
  const gap = Math.max(0, width - display);
  if (align === 'right') return ' '.repeat(gap) + text;
  return text + ' '.repeat(gap);
}

console.log(`\n皇家马德里 vs ${away.team.name} · 每种战术 ${MATCHES} 场（主场）\n`);
console.log(
  pad('战术', 16) +
    pad('胜/平/负', 14) +
    pad('场均进球', 10, 'right') +
    pad('场均失球', 10, 'right') +
    pad('射门', 8, 'right') +
    pad('被射', 8, 'right') +
    pad('xG', 8, 'right') +
    pad('被xG', 8, 'right'),
);
console.log('-'.repeat(86));

for (const preset of presets) {
  const s = run(preset.tactics);
  const n = MATCHES;
  console.log(
    pad(preset.name, 16) +
      pad(`${((s.wins / n) * 100).toFixed(0)}/${((s.draws / n) * 100).toFixed(0)}/${((s.losses / n) * 100).toFixed(0)}%`, 14) +
      pad((s.goalsFor / n).toFixed(2), 10, 'right') +
      pad((s.goalsAgainst / n).toFixed(2), 10, 'right') +
      pad((s.shotsFor / n).toFixed(1), 8, 'right') +
      pad((s.shotsAgainst / n).toFixed(1), 8, 'right') +
      pad((s.xgFor / n).toFixed(2), 8, 'right') +
      pad((s.xgAgainst / n).toFixed(2), 8, 'right'),
  );
}

console.log('\n判读：好的选项应该「收益和代价同时变大」，而不是全面变强。');
