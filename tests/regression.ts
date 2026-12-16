import assert from 'node:assert/strict';
import { buildLeague, buildWorld } from '../src/data/build.ts';
import { TEAMS_BY_LEAGUE } from '../src/data/leagues.ts';
import { FORMATIONS, DEFAULT_TACTICS } from '../src/domain/tactics.ts';
import { pickBestXI, rateXI } from '../src/engine/match.ts';
import {
  applySubstitution,
  applyTalk,
  createMatch,
  finishMatch,
  playMinutes,
} from '../src/engine/match-sim.ts';
import { createNegotiation, evaluateOffer } from '../src/domain/negotiation.ts';
import { matchdayDates } from '../src/domain/calendar.ts';
import { simulateSeason } from '../src/engine/season.ts';
import { seededRandom } from '../src/domain/rng.ts';
import { aiTactics, styleOf } from '../src/domain/club.ts';
import { ROGUE_CARDS, aggregateBoosts, draftCards, opponentFor, runScore } from '../src/domain/rogue.ts';
import { EUROPE_CHECKPOINTS, createEurope, simulateEuropeStage, userEuropeMatch } from '../src/domain/europe.ts';
import { installmentPlan } from '../src/domain/finance.ts';

let passed = 0;

function check(name: string, fn: () => void): void {
  fn();
  passed += 1;
  console.log(`✓ ${name}`);
}

check('96 支球队都至少 20 人', () => {
  const world = buildWorld();
  assert.equal(world.length, 96);
  for (const entry of world) {
    assert.ok(entry.players.length >= 20, `${entry.team.id} 只有 ${entry.players.length} 人`);
  }
});

check('AI 战术确定且能归类打法', () => {
  const first = aiTactics('man-city', 1);
  const second = aiTactics('man-city', 1);
  assert.deepEqual(first, second);
  assert.ok(['高位逼抢', '稳守反击', '两翼齐飞', '长传冲吊', '控球渗透', '均衡推进'].includes(styleOf(first)));
});

check('Roguelike：卡牌有代价、Boss 是最强队', () => {
  assert.ok(ROGUE_CARDS.length >= 10);
  const allin = aggregateBoosts(['allin']);
  assert.ok((allin.xg ?? 1) > 1, '进攻没有加成');
  assert.ok((allin.defenseXg ?? 1) > 1, '赌博卡没有代价');

  const draft = draftCards(seededRandom('rogue-test'), [], 3, false);
  assert.equal(draft.length, 3);
  assert.ok(!draft.some((card) => card.tag === 'curse'), '普通抽卡不该出诅咒卡');

  const teams = TEAMS_BY_LEAGUE.laliga;
  const boss = opponentFor(10, 1, teams, 'real-madrid', true);
  const strongest = [...teams]
    .filter((team) => team.id !== 'real-madrid')
    .sort((a, b) => b.strength - a.strength)[0];
  assert.equal(boss.teamId, strongest.id);
  assert.ok(runScore(3, 1, 10, 50) > runScore(1, 0, 3, 10));
});

check('欧战：32 队打完 5 轮产生冠军', () => {
  const ids = [
    ...TEAMS_BY_LEAGUE.laliga.map((team) => team.id),
    ...TEAMS_BY_LEAGUE.pl.slice(0, 12).map((team) => team.id),
  ];
  const europe = createEurope(42, ids, 'real-madrid');
  assert.equal(europe.rounds[0].length, 16);
  assert.equal(EUROPE_CHECKPOINTS.length, 5);

  const rand = seededRandom('europe-test');
  for (let stage = 0; stage < 5; stage++) {
    simulateEuropeStage(
      europe,
      () => ({ homeGoals: rand() < 0.5 ? 1 : 0, awayGoals: rand() < 0.5 ? 1 : 0 }),
      rand,
      'real-madrid',
    );
  }
  assert.equal(europe.stage, 5);
  assert.ok(europe.champion, '没有产生冠军');
  assert.equal(userEuropeMatch(europe, 'real-madrid'), undefined);

  const uel = createEurope(43, ids, 'real-madrid', 'uel');
  assert.equal(uel.comp, 'uel');
  assert.equal(createEurope(44, ids, 'real-madrid').comp, 'ucl');
  assert.equal(createEurope(45, ids, 'real-madrid', 'uecl').comp, 'uecl');
});

check('半场训话会叠加攻防系数', () => {
  const league = buildLeague();
  const rm = league.find((entry) => entry.team.id === 'real-madrid');
  const bar = league.find((entry) => entry.team.id === 'barcelona');
  assert.ok(rm && bar);
  const state = createMatch(
    { teamId: rm.team.id, teamName: rm.team.name, players: rm.players },
    { teamId: bar.team.id, teamName: bar.team.name, players: bar.players },
    seededRandom('talk-test'),
    true,
  );
  const side = state.sides[0];
  const before = side.boosts.chance ?? 1;
  assert.ok(applyTalk(state, rm.team.id, { chance: 1.05, defenseXg: 0.97 }));
  assert.ok((side.boosts.chance ?? 1) > before);
  assert.ok((side.boosts.defenseXg ?? 1) < 1);
});

check('比赛内会出现伤病或红牌事件', () => {
  const league = buildLeague();
  const rm = league.find((entry) => entry.team.id === 'real-madrid');
  const bar = league.find((entry) => entry.team.id === 'barcelona');
  assert.ok(rm && bar);

  let found = 0;
  for (let i = 0; i < 30; i++) {
    const state = createMatch(
      { teamId: rm.team.id, teamName: rm.team.name, players: rm.players },
      { teamId: bar.team.id, teamName: bar.team.name, players: bar.players },
      seededRandom(`incident-${i}`),
      false,
    );
    playMinutes(state, 90);
    const detail = finishMatch(state);
    found += detail.events.filter(
      (event) => event.type === 'injury' || event.type === 'red',
    ).length;
  }
  assert.ok(found > 0, '30 场里一次伤病/红牌都没有');
});

check('天气与裁判条件会写入比赛', () => {
  const league = buildLeague();
  const rm = league.find((entry) => entry.team.id === 'real-madrid');
  const bar = league.find((entry) => entry.team.id === 'barcelona');
  assert.ok(rm && bar);
  const state = createMatch(
    { teamId: rm.team.id, teamName: rm.team.name, players: rm.players },
    { teamId: bar.team.id, teamName: bar.team.name, players: bar.players },
    seededRandom('conditions-test'),
    false,
    undefined,
    0.35,
    undefined,
    { weather: 'rain', referee: 'strict' },
  );
  assert.equal(state.conditions.weather, 'rain');
  assert.equal(state.conditions.referee, 'strict');
});

check('定位球战术可选且默认存在', () => {
  assert.ok(['near', 'far', 'short'].includes(DEFAULT_TACTICS.setPiece));
});

check('转会分期：首付三分之一，余款两年付清', () => {
  const plan = installmentPlan(30);
  assert.equal(plan.down, 10);
  assert.equal(plan.perSeason, 10);
  assert.equal(plan.seasonsLeft, 2);
  assert.equal(Math.round((plan.down + plan.perSeason * 2) * 10) / 10, 30);
});

check('比赛会出现 VAR 改判', () => {
  const league = buildLeague();
  const rm = league.find((entry) => entry.team.id === 'real-madrid');
  const bar = league.find((entry) => entry.team.id === 'barcelona');
  assert.ok(rm && bar);

  let found = 0;
  for (let i = 0; i < 80; i++) {
    const state = createMatch(
      { teamId: rm.team.id, teamName: rm.team.name, players: rm.players },
      { teamId: bar.team.id, teamName: bar.team.name, players: bar.players },
      seededRandom(`var-${i}`),
      false,
    );
    playMinutes(state, 90);
    const detail = finishMatch(state);
    found += detail.events.filter((event) => event.type === 'var').length;
  }
  assert.ok(found > 0, '80 场里没有一次 VAR');
});

check('每支球队都至少有一名门将', () => {
  const world = buildWorld();
  for (const entry of world) {
    assert.ok(
      entry.players.some((player) => player.position === 'GK'),
      `${entry.team.id} 没有门将`,
    );
  }
});

check('2026-27 联赛结构与升降级', () => {
  assert.equal(TEAMS_BY_LEAGUE.pl.length, 20);
  assert.equal(TEAMS_BY_LEAGUE.laliga.length, 20);
  assert.equal(TEAMS_BY_LEAGUE.seriea.length, 20);
  assert.equal(TEAMS_BY_LEAGUE.bundesliga.length, 18);
  assert.equal(TEAMS_BY_LEAGUE.ligue1.length, 18);

  const has = (leagueId: string, teamId: string): boolean =>
    (TEAMS_BY_LEAGUE[leagueId] ?? []).some((team) => team.id === teamId);
  assert.ok(has('laliga', 'racing') && has('laliga', 'deportivo') && has('laliga', 'malaga'));
  assert.ok(!has('laliga', 'mallorca') && !has('laliga', 'girona') && !has('laliga', 'oviedo'));
  assert.ok(has('pl', 'coventry') && has('pl', 'ipswich') && has('pl', 'hull'));
  assert.ok(!has('pl', 'wolves') && !has('pl', 'burnley') && !has('pl', 'west-ham'));
  assert.ok(has('seriea', 'venezia') && has('seriea', 'frosinone') && has('seriea', 'monza'));
  assert.ok(!has('seriea', 'verona') && !has('seriea', 'cremonese') && !has('seriea', 'pisa'));
  assert.ok(has('bundesliga', 'schalke') && has('bundesliga', 'elversberg') && has('bundesliga', 'paderborn'));
  assert.ok(!has('bundesliga', 'heidenheim') && !has('bundesliga', 'st-pauli') && !has('bundesliga', 'wolfsburg'));
  assert.ok(has('ligue1', 'troyes') && has('ligue1', 'le-mans'));
  assert.ok(!has('ligue1', 'nantes') && !has('ligue1', 'metz'));
});

check('位置适配：客串会明显降低攻防评分', () => {
  const league = buildLeague();
  const rm = league.find((entry) => entry.team.id === 'real-madrid');
  assert.ok(rm);
  const slots = FORMATIONS['4-3-3'].slots;
  const best = pickBestXI(rm.players, slots);
  const natural = rateXI(best);
  const swapped = [...best];
  const st = slots.indexOf('ST');
  const cb = slots.indexOf('CB');
  [swapped[st], swapped[cb]] = [swapped[cb], swapped[st]];
  const outOfPosition = rateXI(swapped);
  assert.ok(outOfPosition.attack < natural.attack - 3, '客串后进攻没有明显下降');
  assert.ok(outOfPosition.defense < natural.defense - 3, '客串后防守没有明显下降');
});

check('谈判：按要价直接成交', () => {
  const state = createNegotiation(100, 'test-accept', false);
  const result = evaluateOffer(state, 100, 100);
  assert.equal(result.kind, 'accept');
});

check('谈判：低球直接谈崩', () => {
  const state = createNegotiation(100, 'test-lowball', false);
  const result = evaluateOffer(state, 100, 30);
  assert.equal(result.kind, 'reject');
});

check('谈判：还价只降不升', () => {
  let state = createNegotiation(100, 'test-counter', false);
  const first = evaluateOffer(state, 100, state.floor + 1);
  assert.equal(first.kind, 'counter');
  const counter1 = first.price ?? 0;
  state = first.state;
  const second = evaluateOffer(state, 100, Math.max(state.floor + 2, counter1 - 1));
  if (second.kind === 'counter') {
    assert.ok((second.price ?? 0) <= counter1, '还价上涨了');
  }
});

check('换人：换下不能回场，且最多 5 人', () => {
  const league = buildLeague();
  const rm = league.find((entry) => entry.team.id === 'real-madrid');
  const bar = league.find((entry) => entry.team.id === 'barcelona');
  assert.ok(rm && bar);
  const state = createMatch(
    { teamId: rm.team.id, teamName: rm.team.name, players: rm.players },
    { teamId: bar.team.id, teamName: bar.team.name, players: bar.players },
    seededRandom('sub-test'),
    true,
  );
  const side = state.sides[0];
  const bench = rm.players.filter((player) => !side.xi.some((starter) => starter.id === player.id));

  const out = side.xi[3].id;
  assert.ok(applySubstitution(state, rm.team.id, [out], [bench[0].id]));
  assert.equal(applySubstitution(state, rm.team.id, [side.xi[3].id], [out]), false, '换下的球员回场了');

  let used = 1;
  for (const player of bench.slice(1)) {
    if (used >= 5) break;
    const current = side.xi.find((starter) => !bench.some((item) => item.id === starter.id));
    const benchPlayer = bench.find((item) => item.id === player.id);
    if (!current || !benchPlayer) continue;
    if (applySubstitution(state, rm.team.id, [current.id], [benchPlayer.id])) used += 1;
  }
  assert.equal(used, 5, '换人名额没有正确封顶');
  const extra = bench.find((player) => !side.xi.some((starter) => starter.id === player.id));
  if (extra) {
    assert.equal(applySubstitution(state, rm.team.id, [side.xi[0].id], [extra.id]), false, '超过 5 人仍能换');
  }
});

check('赛程：西甲 38 轮、按时间排序、间隔至少 3 天', () => {
  const dates = matchdayDates('laliga', 38);
  assert.equal(dates.length, 38);
  for (let i = 1; i < dates.length; i++) {
    const gap = (dates[i].getTime() - dates[i - 1].getTime()) / 86_400_000;
    assert.ok(gap >= 3, `第 ${i} 轮间隔只有 ${gap} 天`);
  }
});

check('赛季平衡：西甲场均进球在 2.2–3.2 之间', () => {
  const result = simulateSeason(buildLeague(), 1, 7);
  const goals = result.table.reduce((sum, row) => sum + row.goalsFor, 0);
  const matches = result.table.reduce((sum, row) => sum + row.played, 0) / 2;
  const average = goals / matches;
  assert.ok(average > 2.2 && average < 3.2, `场均进球 ${average.toFixed(2)} 超出范围`);
});

console.log(`\n${passed} 项回归测试全部通过`);
