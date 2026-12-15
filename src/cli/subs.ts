import { buildLeague } from '../data/build.ts';
import { seededRandom } from '../domain/rng.ts';
import {
  applySubstitution,
  applyTactics,
  createMatch,
  finishMatch,
  getRatings,
  playMinutes,
  type SimTeam,
} from '../engine/match-sim.ts';
import { DEFAULT_TACTICS } from '../domain/tactics.ts';

/**
 * 半场调整验证：
 *   node src/cli/subs.ts
 *
 * 同样的种子，对照组不做任何调整；实验组在中场「搏命」：
 * 换上一名前锋、撤下一名后腰、同时把防线压上、加强压迫。
 */

const MATCHES = 600;
const league = buildLeague();
const home = league.find((entry) => entry.team.id === 'real-madrid');
const away = league.find((entry) => entry.team.id === 'betis');
if (!home || !away) process.exit(1);

const homeTeam: SimTeam = { teamId: home.team.id, teamName: home.team.name, players: home.players };
const awayTeam: SimTeam = { teamId: away.team.id, teamName: away.team.name, players: away.players };

const outgoing = home.players.find((player) => player.position === 'DM');
const incoming = [...home.players]
  .filter((player) => player.position === 'ST')
  .sort((a, b) => b.overall - a.overall)[1];

if (!outgoing || !incoming) {
  console.log('找不到合适的换人对象');
  process.exit(1);
}

console.log(
  `换人：${incoming.name}（ST ${Math.round(incoming.overall)}）换下 ${outgoing.name}（DM ${Math.round(outgoing.overall)}）`,
);
console.log('战术：防线 90 · 压迫 85 · 节奏 80\n');

interface Row {
  goals: number;
  conceded: number;
  shots: number;
  xg: number;
}

function run(chase: boolean): Row {
  const row: Row = { goals: 0, conceded: 0, shots: 0, xg: 0 };
  for (let i = 0; i < MATCHES; i++) {
    const rand = seededRandom(`subs:${i}`);
    const state = createMatch(homeTeam, awayTeam, rand, false);
    playMinutes(state, 45);
    if (chase) {
      applySubstitution(state, homeTeam.teamId, [outgoing!.id], [incoming!.id]);
      applyTactics(state, homeTeam.teamId, {
        ...DEFAULT_TACTICS,
        lineHeight: 90,
        pressing: 85,
        tempo: 80,
      });
    }
    playMinutes(state, state.lastMinute);
    const result = finishMatch(state);
    row.goals += result.homeGoals;
    row.conceded += result.awayGoals;
    row.shots += result.stats.shots[0];
    row.xg += result.stats.xg[0];
  }
  return row;
}

// 先看评分变化
const probe = createMatch(homeTeam, awayTeam, seededRandom('probe'), false);
playMinutes(probe, 45);
const before = getRatings(probe)[0];
applySubstitution(probe, homeTeam.teamId, [outgoing.id], [incoming.id]);
applyTactics(probe, homeTeam.teamId, { ...DEFAULT_TACTICS, lineHeight: 90, pressing: 85, tempo: 80 });
const after = getRatings(probe)[0];

console.log('评分变化（半场调整前 → 后）');
console.log(`  进攻 ${before.attack.toFixed(1)} → ${after.attack.toFixed(1)}`);
console.log(`  防守 ${before.defense.toFixed(1)} → ${after.defense.toFixed(1)}`);
console.log(`  控制 ${before.control.toFixed(1)} → ${after.control.toFixed(1)}\n`);

const base = run(false);
const chase = run(true);
const fmt = (value: number): string => (value / MATCHES).toFixed(2);

console.log('                场均进球   场均失球   场均射门   场均xG');
console.log(`不调整          ${fmt(base.goals)}      ${fmt(base.conceded)}      ${fmt(base.shots)}      ${fmt(base.xg)}`);
console.log(`中场搏命        ${fmt(chase.goals)}      ${fmt(chase.conceded)}      ${fmt(chase.shots)}      ${fmt(chase.xg)}`);
console.log('\n同种子对照：搏命应该换来更多射门和进球，同时丢球也更多。');
