import { LEAGUES, LEAGUE_BY_ID, ALL_TEAMS, TEAMS_BY_LEAGUE } from '../src/data/leagues.ts';
import { buildWorld, weightedOverall } from '../src/data/build.ts';
import { generateSquad } from '../src/data/generated-squads.ts';
import { buildSchedule, simulateSeason, sortTable } from '../src/engine/season.ts';
import { simulateDetailedMatch } from '../src/engine/match-sim.ts';
import { seededRandom } from '../src/domain/rng.ts';
import { drawPitch, playScene, setupCanvas } from './pitch.ts';
import { ATTRIBUTE_KEYS, ATTRIBUTE_LABELS, POSITION_LABELS } from '../src/domain/types.ts';
import {
  DEFAULT_TACTICS,
  FORMATIONS,
  FORMATION_IDS,
  TACTIC_LABELS,
  tacticalModifiers,
} from '../src/domain/tactics.ts';
import type { Tactics } from '../src/domain/tactics.ts';
import { pickBestXI } from '../src/engine/match.ts';
import { effectiveOverall, positionFit, ATTRIBUTE_PROFILE } from '../src/data/positions.ts';
import {
  applySubstitution,
  applyTactics,
  applyTalk,
  createMatch,
  decisionOptions,
  finishMatch,
  getStats,
  playMinutes,
  resolvePending,
} from '../src/engine/match-sim.ts';
import type { MatchBoosts, MatchConditions, MatchState } from '../src/engine/match-sim.ts';
import {
  askingPrice,
  demandedWage,
  formatMoney,
  playerValue,
  playerWage,
  sellingPrice,
  startingBudget,
  transferInterest,
  wageAllowance,
} from '../src/data/value.ts';
import { TRAINING_OPTIONS, trainPlayer, clampCondition, recoverCondition } from '../src/engine/training.ts';
import type { TrainingFocus } from '../src/engine/training.ts';
import {
  DAY_LABELS,
  daysBetweenRounds,
  formatDate,
  matchdayDates,
  weekPlanForGap,
} from '../src/domain/calendar.ts';
import { evaluateBoard } from '../src/domain/board.ts';
import { createNegotiation, evaluateOffer } from '../src/domain/negotiation.ts';
import { installmentPlan } from '../src/domain/finance.ts';
import type { NegotiationState } from '../src/domain/negotiation.ts';
import {
  INSTRUCTION_OPTIONS,
  WEAKNESS_LABELS,
  boostsFromPicks,
  scoutReport as buildScoutReport,
  weaknessesFromXI,
} from '../src/domain/prep.ts';
import { generateMissions, missionLabel, missionProgress } from '../src/domain/missions.ts';
import type { Mission, SeasonSummary } from '../src/domain/missions.ts';
import {
  CUP_CHECKPOINTS,
  createCup,
  cupOpponent,
  cupRoundName,
  simulateCupStage,
  userCupMatch,
} from '../src/domain/cup.ts';
import type { CupMatch, CupState } from '../src/domain/cup.ts';
import {
  EUROPE_CHECKPOINTS,
  createEurope,
  europeParticipants,
  europeRoundName,
  simulateEuropeStage,
  userEuropeMatch,
} from '../src/domain/europe.ts';
import type { EuropeComp, EuropeState } from '../src/domain/europe.ts';
import { configureRogue, playRogueMatch, renderRogueSetup, startRogue } from './rogue.ts';
import { configureScenarios, playScenario, renderScenarioList } from './scenarios.ts';
import { configureContracts, renderContractSections } from './contracts.ts';
import {
  configureLeagueViews,
  renderFixturesTab,
  renderScheduleTab,
  renderScorersTab,
  renderTableTab,
} from './league-views.ts';
import { renderMatchResult } from './match-result.ts';
import { badge, h, toast } from './dom.ts';
import { ANALYSTS } from './model.ts';
import type { MatchPlan, SaveState, ScoutMission } from './model.ts';
import { INJURY_TYPES, aiTactics, injuryLabel, objectiveFor, styleOf } from '../src/domain/club.ts';
import { protestEvent, sponsorEvent, eventForStreak, lockerEvent } from '../src/domain/events.ts';
import type { ClubEvent, EventOption, SponsorClause } from '../src/domain/events.ts';
import type {
  DetailedMatch,
  MatchEvent,
  MatchResult,
  Player,
  TableRow,
  Team,
} from '../src/domain/types.ts';

/**
 * 界面主逻辑：没有框架，一个屏幕一个 render 函数。
 * 数据全部来自 src/ 下的引擎，保证「界面看到的就是模拟算出来的」。
 */

const SAVE_KEY = 'laliga-manager-v1';
const SAVE_BACKUP_KEY = 'laliga-manager-v1-backup';
const SLOT_COUNT = 3;
const ACTIVE_SLOT_KEY = 'laliga-manager-active-slot';
const SETTINGS_KEY = 'laliga-manager-settings-v1';
const ONBOARD_KEY = 'laliga-manager-onboarded-v1';
const app = document.getElementById('app');
if (!app) throw new Error('缺少 #app');

const slotKey = (slot: number): string => `laliga-manager-v1-slot${slot}`;
const slotBackupKey = (slot: number): string => `${slotKey(slot)}-backup`;
let activeSlot = Math.min(
  SLOT_COUNT,
  Math.max(1, Number(localStorage.getItem(ACTIVE_SLOT_KEY) ?? '1') || 1),
);

// 老版本单存档迁移到 1 号槽
if (localStorage.getItem(SAVE_KEY) && !localStorage.getItem(slotKey(1))) {
  localStorage.setItem(slotKey(1), localStorage.getItem(SAVE_KEY) as string);
}

type Difficulty = 'easy' | 'normal' | 'hard';

interface Settings {
  difficulty: Difficulty;
  speed: number;
}

const DEFAULT_SETTINGS: Settings = { difficulty: 'normal', speed: 2 };

function loadSettings(): Settings {
  try {
    const raw = localStorage.getItem(SETTINGS_KEY);
    if (!raw) return { ...DEFAULT_SETTINGS };
    return { ...DEFAULT_SETTINGS, ...(JSON.parse(raw) as Partial<Settings>) };
  } catch {
    return { ...DEFAULT_SETTINGS };
  }
}

let settings: Settings = loadSettings();

function saveSettings(): void {
  localStorage.setItem(SETTINGS_KEY, JSON.stringify(settings));
}

/** 优先读指定槽位；主存档损坏时回退到该槽备份，1 号槽兼容老存档 */
function readSaveCandidate(slot = activeSlot): string | null {
  let primary = localStorage.getItem(slotKey(slot));
  if (!primary && slot === 1) primary = localStorage.getItem(SAVE_KEY);
  const backup = localStorage.getItem(slotBackupKey(slot));
  if (!primary) return backup;
  try {
    JSON.parse(primary);
    return primary;
  } catch {
    return backup;
  }
}

function slotInfo(slot: number): { team: Team; season: number; round: number } | null {
  const raw = readSaveCandidate(slot);
  if (!raw) return null;
  try {
    const parsed = JSON.parse(raw) as SaveState;
    const team = teamById.get(parsed.teamId);
    if (!team) return null;
    return { team, season: parsed.season, round: parsed.round };
  } catch {
    return null;
  }
}

/** 清空主容器 */
function clear(): void {
  app!.replaceChildren();
}

window.addEventListener('error', (event) => {
  const box = document.createElement('pre');
  box.style.cssText = 'color:#f87171;padding:20px;white-space:pre-wrap;font-size:13px';
  box.textContent = `出错了：${event.message}\n${event.error?.stack ?? ''}`;
  document.body.append(box);
});

const teamById = new Map(ALL_TEAMS.map((team) => [team.id, team] as [string, Team]));

/** 每个联赛各自一份赛程（20 队 38 轮 / 18 队 34 轮） */
const scheduleByLeague = new Map<string, [string, string][][]>(
  LEAGUES.map((league) => [
    league.id,
    buildSchedule((TEAMS_BY_LEAGUE[league.id] ?? []).map((team) => team.id)),
  ]),
);

function scheduleOf(leagueId: string): [string, string][][] {
  return scheduleByLeague.get(leagueId) ?? [];
}

let squadById = new Map<string, Player[]>();
let playerById = new Map<string, Player>();

configureRogue({
  teamById,
  squad: (teamId) => squadById.get(teamId) ?? [],
  renderSetup: () => renderSetup(),
});

configureScenarios({
  teamById,
  squad: (teamId) => squadById.get(teamId) ?? [],
  ensureWorld: () => {
    if (squadById.size === 0) rebuildWorld();
  },
  renderSetup: () => renderSetup(),
});

configureContracts({
  getState: () => state,
  teamById,
  mySquad: () => mySquad(),
  wageBill: () => wageBill(),
  wageBudget: () => wageBudget(),
  contractEnd: (player) => contractEnd(player),
  persist: () => persist(),
  rebuildWorld: () => rebuildWorld(),
  renderHub: (tab) => renderHub(tab),
});

configureLeagueViews({
  teamById,
  playerById: (id) => playerById.get(id),
  teamName: (id) => teamById.get(id)?.short ?? id,
  schedule: (leagueId) => scheduleOf(leagueId),
  results: () => state?.results ?? [],
  round: () => state?.round ?? 0,
  leagueId: () => state?.leagueId ?? 'laliga',
  leagueShort: () => LEAGUE_BY_ID.get(state?.leagueId ?? '')?.short ?? '',
  myTeamId: () => state?.teamId ?? '',
  trainingFocus: () => TRAINING_OPTIONS.find((option) => option.id === state?.training),
});

let state: SaveState | null = null;

/* ------------------------------------------------------------------ */
/* 世界重建：名单 + 转会 + 训练成长                                     */
/* ------------------------------------------------------------------ */

function applyEdits(player: Player): Player {
  const edit = state?.playerEdits?.[player.id];
  if (!edit) return player;
  const attributes = { ...player.attributes, ...edit };
  return { ...player, attributes, overall: Math.round(weightedOverall(player.position, attributes)) };
}

/** 合同到期赛季：新球员按 id 确定性分配 1–4 年 */
function contractEnd(player: Player): number {
  if (!state) return 1;
  const existing = state.contracts[player.id];
  if (existing !== undefined) return existing;
  const hash = [...player.id].reduce((value, char) => (value * 31 + char.charCodeAt(0)) % 997, 7);
  const end = state.season + 1 + (hash % 4);
  state.contracts[player.id] = end;
  return end;
}

/** 球员潜力：24 岁以下按年龄和当前能力估算，之后不再成长 */
function potentialFor(player: Player): number {
  if (!state) return player.overall;
  const existing = state.potential[player.id];
  if (existing) return existing;
  if (player.age > 23) return player.overall;
  const hash = [...player.id].reduce((value, char) => (value * 31 + char.charCodeAt(0)) % 97, 5);
  const potential = Math.min(
    95,
    Math.round(player.overall + Math.max(3, (24 - player.age) * 2 + (hash % 7))),
  );
  state.potential[player.id] = potential;
  return potential;
}

function rebuildWorld(): void {
  const base = buildWorld();
  const out = new Set(state?.transfersOut ?? []);
  squadById = new Map();
  playerById = new Map();

  for (const entry of base) {
    const removed = new Set(state?.worldRemovals[entry.team.id] ?? []);
    let players = entry.players
      .filter((player) => !out.has(player.id) && !removed.has(player.id))
      .map(applyEdits);
    // 卖方收到的球员直接加入，不再被 out 过滤（out 只表示“离开原俱乐部”）
    const received = (state?.worldAdditions[entry.team.id] ?? [])
      .filter((player) => !removed.has(player.id))
      .map((player) => applyEdits({ ...player, teamId: entry.team.id }));
    players = [...players, ...received];
    if (state && entry.team.id === state.teamId) {
      const extras = state.transfersIn.map((player) => applyEdits({ ...player, teamId: entry.team.id }));
      players = [...players, ...extras];
    }
    squadById.set(entry.team.id, players);
    for (const player of players) {
      playerById.set(player.id, player);
      contractEnd(player);
    }
  }
}

function teamName(id: string): string {
  return teamById.get(id)?.short ?? id;
}

function unavailable(playerId: string): boolean {
  if (!state) return false;
  return (state.injuries[playerId] ?? 0) > 0 || (state.suspensions[playerId] ?? 0) > 0;
}

/**
 * 上场版本的球员：伤停球员直接排除，其余按体能和士气打折。
 */
function matchPlayers(teamId: string): Player[] {
  const players = (squadById.get(teamId) ?? []).filter((player) => !unavailable(player.id));
  if (!state || state.teamId !== teamId) return players;

  const moraleFactor = 0.98 + 0.04 * (state.morale / 100);
  return players.map((player) => {
    const condition = state!.condition[player.id] ?? 100;
    const unhappyFactor = state!.unhappy.includes(player.id) ? 0.96 : 1;
    const factor = (0.85 + 0.15 * (condition / 100)) * moraleFactor * unhappyFactor;
    if (Math.abs(factor - 1) < 0.004) return player;
    const attributes = { ...player.attributes };
    for (const key of ATTRIBUTE_KEYS) {
      attributes[key] = Math.max(30, Math.round(attributes[key] * factor));
    }
    return { ...player, attributes, overall: Math.round(weightedOverall(player.position, attributes)) };
  });
}

/** 记录伤病历史：最近 50 条 */
function recordInjury(playerId: string, type: string, weeks: number): void {
  if (!state) return;
  state.injuryHistory.unshift({
    playerId,
    name: playerById.get(playerId)?.name ?? playerId,
    type,
    weeks,
    season: state.season,
    round: state.round,
  });
  state.injuryHistory = state.injuryHistory.slice(0, 50);
}

/** 一轮结束后的伤停、士气与红黄牌结算。 */
function processRoundAftermath(detail: DetailedMatch): void {
  if (!state) return;
  const myId = state.teamId;
  const isHome = detail.homeId === myId;

  // 先给旧的伤病、停赛倒计时
  for (const id of Object.keys(state.injuries)) {
    state.injuries[id] -= 1;
    if (state.injuries[id] <= 0) {
      delete state.injuries[id];
      delete state.injuryTypes[id];
    }
  }
  for (const id of Object.keys(state.suspensions)) {
    state.suspensions[id] -= 1;
    if (state.suspensions[id] <= 0) delete state.suspensions[id];
  }

  const scored = isHome ? detail.homeGoals : detail.awayGoals;
  const conceded = isHome ? detail.awayGoals : detail.homeGoals;
  const delta = scored > conceded ? 6 : scored === conceded ? 1 : -6;
  // 士气向 50 回归，避免连败后一路跌进死亡螺旋
  const reverted = state.morale + (50 - state.morale) * 0.05;
  state.morale = Math.round(Math.max(0, Math.min(100, reverted + delta)));

  // 黄牌累计，满 5 张停 1 场
  for (const event of detail.events) {
    if (event.type !== 'card' || event.teamId !== myId || !event.playerId) continue;
    const count = (state.yellows[event.playerId] ?? 0) + 1;
    state.yellows[event.playerId] = count;
    if (count % 5 === 0) {
      state.suspensions[event.playerId] = (state.suspensions[event.playerId] ?? 0) + 1;
    }
  }

  // 比赛内伤病 / 红牌
  for (const event of detail.events) {
    if (!event.playerId || event.teamId !== myId) continue;
    if (event.type === 'injury') {
      const rand = seededRandom(`evt-injury:${state.seed}:${state.season}:${state.round}:${event.playerId}`);
      const weeks = 1 + Math.floor(rand() * 3);
      state.injuries[event.playerId] = Math.max(state.injuries[event.playerId] ?? 0, weeks);
      state.injuryTypes[event.playerId] = rand() < 0.5 ? 'muscle' : 'knock';
      recordInjury(event.playerId, state.injuryTypes[event.playerId], weeks);
    } else if (event.type === 'red') {
      state.suspensions[event.playerId] = Math.max(state.suspensions[event.playerId] ?? 0, 1);
    }
  }

  // 连续作战负荷：首发 +1，替补/未出场 -1
  const starters = isHome ? detail.lineups.home : detail.lineups.away;
  const squad = squadById.get(myId) ?? [];
  const starterSet = new Set(starters);
  for (const player of squad) {
    const load = state.matchLoad[player.id] ?? 0;
    state.matchLoad[player.id] = starterSet.has(player.id) ? load + 1 : Math.max(0, load - 1);
  }

  // 两场间隔越短，恢复越不足，受伤概率越高
  const leagueRounds = scheduleOf(state.leagueId).length;
  const gap =
    state.round < leagueRounds ? daysBetweenRounds(state.leagueId, state.round, leagueRounds) : 7;

  // 伤病：体能、连续首发、赛程密度、年龄共同决定风险
  const rand = seededRandom(`injury:${state.seed}:${state.season}:${state.round}`);
  const injuredNow: string[] = [];

  for (const id of starters) {
    const player = playerById.get(id);
    if (!player) continue;
    if ((state.injuries[id] ?? 0) > 0) continue;

    const condition = state.condition[id] ?? 100;
    const load = state.matchLoad[id] ?? 1;
    const fatigue = ((100 - condition) / 100) * 0.05;
    const loadRisk = load >= 4 ? 0.02 : load >= 3 ? 0.012 : load >= 2 ? 0.006 : 0;
    const shortWeek = gap <= 4 ? 0.008 : 0;
    const ageRisk = player.age >= 33 ? 0.016 : player.age >= 31 ? 0.008 : player.age <= 20 ? -0.004 : 0;
    const risk = Math.max(
      0.003,
      Math.min(0.16, 0.006 + fatigue + loadRisk + shortWeek + ageRisk) -
        (state.facilities.medical - 1) * 0.0015,
    );

    if (rand() >= risk) continue;

    // 负荷越高，重伤概率越大（但设上限，避免连续作战必重伤）
    const roll = rand() - Math.min(0.06, load * 0.015);
    const type =
      roll < 0.52
        ? INJURY_TYPES[0]
        : roll < 0.84
          ? INJURY_TYPES[1]
          : roll < 0.96
            ? INJURY_TYPES[2]
            : INJURY_TYPES[3];
    const weeks = type.min + Math.floor(rand() * (type.max - type.min + 1));
    state.injuries[id] = Math.max(state.injuries[id] ?? 0, weeks);
    state.injuryTypes[id] = type.id;
    recordInjury(id, type.id, weeks);
    injuredNow.push(`${player.name}（${type.label}，${weeks} 周）`);
  }

  if (injuredNow.length > 0) {
    toast(`伤病：${injuredNow.join('、')}`);
  }
}

/** 一周的体能循环：比赛日 → 恢复 → 训练 → 恢复，按天结算 */
/** 国际比赛日：每个窗口抽调队内最强的 3 人，归队后体能下降、有小伤风险 */
const INTERNATIONAL_WINDOWS = [4, 12, 26];

function internationalBreakIfDue(): void {
  if (!state) return;
  const nextRound = state.round + 1;
  if (!INTERNATIONAL_WINDOWS.includes(nextRound)) return;

  const squad = squadById.get(state.teamId) ?? [];
  const called = [...squad].sort((a, b) => b.overall - a.overall).slice(0, 3);
  if (called.length === 0) return;

  const rand = seededRandom(`intl:${state.seed}:${state.season}:${nextRound}`);
  for (const player of called) {
    state.condition[player.id] = Math.max(20, (state.condition[player.id] ?? 100) - 15);
    if (rand() < 0.18) {
      state.injuries[player.id] = Math.max(state.injuries[player.id] ?? 0, 1);
      state.injuryTypes[player.id] = 'knock';
      recordInjury(player.id, 'knock', 1);
    }
  }
  state.morale = Math.min(100, state.morale + 1);
  toast(`国际比赛日：${called.map((player) => player.name).join('、')} 归队，体能下降`);
}

function applyWeeklyCycle(starterIds: string[]): void {
  if (!state) return;
  const squad = squadById.get(state.teamId) ?? [];
  const starters = new Set(starterIds);
  const focus =
    TRAINING_OPTIONS.find((option) => option.id === state.training) ?? TRAINING_OPTIONS[0];

  // 两场比赛间隔越短，恢复日越少（一周双赛）
  const leagueSchedule = scheduleOf(state.leagueId);
  const gap =
    state.round < leagueSchedule.length
      ? daysBetweenRounds(state.leagueId, state.round - 1, leagueSchedule.length)
      : 7;
  const plan = weekPlanForGap(gap);

  for (const player of squad) {
    let condition = state.condition[player.id] ?? 100;
    for (const day of plan) {
      if (day === 'match') {
        condition -= starters.has(player.id) ? 18 : 6;
      } else if (day === 'training') {
        condition = recoverCondition(player, condition - focus.condition, 0.05);
      } else {
        condition = recoverCondition(
          player,
          condition,
          0.18 + (state.facilities.medical - 1) * 0.03,
        );
      }
    }
    state.condition[player.id] = clampCondition(condition);
  }

  // 训练成长每周结算一次
  const rand = seededRandom(`train:${state.seed}:${state.season}:${state.round}`);
  for (const player of squad) {
    const outcome = trainPlayer(player, state.training, rand);
    let attributes = outcome.attributes;
    let grew = outcome.gains.length + outcome.declines.length > 0;

    // 年轻球员额外成长：上限由潜力决定
    const potential = player.age <= 23 ? potentialFor(player) : 0;
    if (potential && player.overall < potential && rand() < 0.45 + (state.facilities.training - 1) * 0.05) {
      attributes = { ...attributes };
      for (let i = 0; i < 2; i++) {
        const key = ATTRIBUTE_KEYS[Math.floor(rand() * ATTRIBUTE_KEYS.length)];
        attributes[key] = Math.min(99, attributes[key] + 1);
      }
      grew = true;
    }

    if (grew) {
      state.playerEdits[player.id] = attributes;
    }
  }
}

/* ------------------------------------------------------------------ */
/* 存档                                                                */
/* ------------------------------------------------------------------ */

function loadSave(): SaveState | null {
  try {
    const raw = readSaveCandidate();
    if (!raw) return null;
    const parsed = JSON.parse(raw) as SaveState;
    const team = teamById.get(parsed.teamId);
    if (!team) return null;
    if (parsed.version < 1 || parsed.version > 36) return null;

    // 旧存档字段补齐
    if (!parsed.leagueId) parsed.leagueId = team.leagueId;
    if (!parsed.tactics) parsed.tactics = { ...DEFAULT_TACTICS };
    if (!parsed.tactics.setPiece) parsed.tactics.setPiece = 'near';
    if (parsed.lineup === undefined) parsed.lineup = null;
    if (parsed.budget === undefined) parsed.budget = startingBudget(team.strength);
    if (parsed.wageBudget === undefined) parsed.wageBudget = 0;
    if (!parsed.negotiations) parsed.negotiations = {};
    if (parsed.plan === undefined) parsed.plan = null;
    if (!parsed.missions || parsed.missions.length === 0) {
      const rounds = scheduleOf(parsed.leagueId).length;
      parsed.missions = generateMissions(
        parsed.seed,
        parsed.season,
        team,
        TEAMS_BY_LEAGUE[parsed.leagueId] ?? [],
        rounds,
      );
    }
    if (!parsed.training) parsed.training = 'recovery';
    if (!parsed.condition) parsed.condition = {};
    if (!parsed.playerEdits) parsed.playerEdits = {};
    if (!parsed.transfersOut) parsed.transfersOut = [];
    if (!parsed.transfersIn) parsed.transfersIn = [];
    if (!parsed.worldAdditions) parsed.worldAdditions = {};
    if (!parsed.worldRemovals) parsed.worldRemovals = {};
    if (!parsed.transferLog) parsed.transferLog = [];
    if (!parsed.scoutMissions) parsed.scoutMissions = [];
    if (!parsed.analysts) parsed.analysts = ['analyst-1'];
    if (!parsed.planHistory) parsed.planHistory = [];
    if (!parsed.analystRep) parsed.analystRep = {};
    if (!parsed.contracts) parsed.contracts = {};
    if (!parsed.freeAgents) parsed.freeAgents = [];
    if (!parsed.injuries) parsed.injuries = {};
    if (!parsed.injuryTypes) parsed.injuryTypes = {};
    if (!parsed.matchLoad) parsed.matchLoad = {};
    if (!parsed.yellows) parsed.yellows = {};
    if (!parsed.suspensions) parsed.suspensions = {};
    if (parsed.morale === undefined) parsed.morale = 60;
    if (parsed.fans === undefined) parsed.fans = 60;
    if (parsed.pendingEvent === undefined) parsed.pendingEvent = null;
    if (parsed.sponsorDeal === undefined) parsed.sponsorDeal = null;
    if (!parsed.unhappy) parsed.unhappy = [];
    if (!parsed.cup) {
      parsed.cup = createCup(
        parsed.seed,
        TEAMS_BY_LEAGUE[parsed.leagueId] ?? [],
        parsed.teamId,
      );
    }
    if (parsed.pendingCup === undefined) parsed.pendingCup = false;
    if (parsed.europe === undefined) parsed.europe = null;
    if (parsed.europa === undefined) parsed.europa = null;
    if (parsed.conference === undefined) parsed.conference = null;
    if (parsed.pendingEurope === undefined) parsed.pendingEurope = false;
    if (parsed.pendingEuropa === undefined) parsed.pendingEuropa = false;
    if (parsed.pendingConference === undefined) parsed.pendingConference = false;
    if (!parsed.worldTables) parsed.worldTables = {};
    if (!parsed.youth) parsed.youth = [];
    if (!parsed.potential) parsed.potential = {};
    if (parsed.boardConfidence === undefined) parsed.boardConfidence = 60;
    if (!parsed.finances) parsed.finances = { gate: 0, prize: 0, sponsor: 0, installments: 0 };
    if (!parsed.finances.sponsor) parsed.finances.sponsor = 0;
    if (!parsed.finances.installments) parsed.finances.installments = 0;
    if (!parsed.installments) parsed.installments = [];
    if (parsed.sponsor === undefined) parsed.sponsor = null;
    if (parsed.sacked === undefined) parsed.sacked = false;
    if (!parsed.history) parsed.history = [];
    if (!parsed.records) {
      parsed.records = { biggestWin: null, longestStreak: 0, topScorer: null };
    }
    if (!parsed.achievements) parsed.achievements = {};
    if (!parsed.seasonGoals) parsed.seasonGoals = {};
    if (!parsed.injuryHistory) parsed.injuryHistory = [];
    if (!parsed.facilities) parsed.facilities = { training: 1, medical: 1, stadium: 1, youth: 1 };
    if (!parsed.facilities.stadium) parsed.facilities.stadium = 1;
    if (!parsed.facilities.youth) parsed.facilities.youth = 1;
    if (!parsed.loans) parsed.loans = [];
    if (parsed.managerReputation === undefined) parsed.managerReputation = 50;
    if (!parsed.lastRatings) parsed.lastRatings = {};
    if (parsed.lastMotm === undefined) parsed.lastMotm = null;

    parsed.version = 36;
    return parsed;
  } catch {
    return null;
  }
}

function persist(): void {
  if (!state) return;
  try {
    const key = slotKey(activeSlot);
    const previous = localStorage.getItem(key);
    if (previous) localStorage.setItem(slotBackupKey(activeSlot), previous);
    localStorage.setItem(key, JSON.stringify(state));
    localStorage.setItem(ACTIVE_SLOT_KEY, String(activeSlot));
  } catch {
    toast('存档失败：浏览器存储空间不足');
  }
}

function saveToSlot(slot: number): void {
  if (!state) return;
  activeSlot = slot;
  localStorage.setItem(ACTIVE_SLOT_KEY, String(slot));
  persist();
  toast(`已保存到存档 ${slot}`);
}

function loadSlot(slot: number): void {
  const loaded = loadSave(slot);
  if (!loaded) {
    toast(`存档 ${slot} 是空的`);
    return;
  }
  activeSlot = slot;
  localStorage.setItem(ACTIVE_SLOT_KEY, String(slot));
  state = loaded;
  rebuildWorld();
  persist();
  toast(`已读取存档 ${slot}`);
  renderHub('table');
}

function deleteSlot(slot: number): void {
  localStorage.removeItem(slotKey(slot));
  localStorage.removeItem(slotBackupKey(slot));
  if (slot === activeSlot) state = null;
  toast(`已删除存档 ${slot}`);
}

/** 放弃当前生涯：清空当前槽位与老存档键 */
function clearActiveSave(): void {
  localStorage.removeItem(slotKey(activeSlot));
  localStorage.removeItem(slotBackupKey(activeSlot));
  clearActiveSave();
  state = null;
}

/** 导出存档为 JSON 文件 */
function exportSave(): void {
  if (!state) return;
  const blob = new Blob([JSON.stringify(state, null, 2)], { type: 'application/json' });
  const url = URL.createObjectURL(blob);
  const link = document.createElement('a');
  link.href = url;
  link.download = `fm-save-${state.teamId}-s${state.season}.json`;
  link.click();
  URL.revokeObjectURL(url);
  toast('存档已导出到下载文件夹');
}

/** 从 JSON 文件导入存档 */
function importSaveFile(file: File): void {
  const reader = new FileReader();
  reader.onload = () => {
    try {
      const parsed = JSON.parse(String(reader.result)) as SaveState;
      if (!parsed.teamId || !teamById.has(parsed.teamId)) throw new Error('不是有效存档');
      if (typeof parsed.version !== 'number' || parsed.version > 23) {
        throw new Error('存档版本过新');
      }
      state = parsed;
      rebuildWorld();
      persist();
      toast('存档导入成功');
      renderHub('table');
    } catch (error) {
      toast(`导入失败：${(error as Error).message}`);
    }
  };
  reader.readAsText(file);
}

/** 弹出文件选择器导入存档 */
function pickSaveFile(): void {
  const input = document.createElement('input');
  input.type = 'file';
  input.accept = '.json,application/json';
  input.addEventListener('change', () => {
    const file = input.files?.[0];
    if (file) importSaveFile(file);
  });
  input.click();
}

function openHelp(): void {
  const overlay = h('div', { class: 'modal-backdrop' });
  const modal = h('div', { class: 'modal' });
  modal.append(
    h('div', { class: 'modal-head' }, [
      h('div', { class: 'modal-title', text: '玩法说明' }),
      h('button', { class: 'modal-close', text: '×', on: { click: () => overlay.remove() } }),
    ]),
  );

  const body = h('div', { class: 'modal-body' });
  const sections: [string, string][] = [
    ['目标', '带队打联赛：董事会按球队强度给出目标（夺冠 / 前四 / 中游 / 保级）。赛季末按最终排名结算，长期不达标会被解雇。'],
    ['每周流程', '先看「备战」拿到对手情报并选针对指令，再排「首发」，然后「开始比赛」。比赛里可以临场指挥、换人、半场训话。'],
    ['比赛怎么分胜负', '每分钟判定一次进攻机会，机会再按 xG 判定进球；90 分钟进球多的一方获胜，相同即平局。阵容评分、战术、主场、体能、士气和备战都会影响机会与 xG。'],
    ['体能和伤病', '连续首发会累积负荷，体能低容易受伤、表现下降。训练和日程会影响恢复；伤病会显示剩余周数。'],
    ['转会', '转会窗在赛季前 3 轮和第 19–21 轮。「谈判」会和卖方来回砍价，报价达到要价约 90% 对方才会还价，太低会直接谈崩。'],
    ['合同与青训', '球员合同 1–4 年，到期前可在转会页续约；不续约赛季末会自由离队。每年青训营出 3 名小将，可免费提拔。'],
    ['欧战', '联赛前 6 名获得下赛季欧战资格；欧战是 32 队单场淘汰，在第 6/14/22/30/36 轮后推进。'],
    ['存档', '游戏自动保存在浏览器本地，并保留一份上一版本备份。菜单里可以导出/导入 JSON 存档。'],
  ];
  for (const [title, text] of sections) {
    body.append(
      h('div', { class: 'help-block' }, [
        h('div', { class: 'help-title', text: title }),
        h('div', { class: 'muted small', text }),
      ]),
    );
  }
  modal.append(body);
  overlay.append(modal);
  overlay.addEventListener('click', (event) => {
    if (event.target === overlay) overlay.remove();
  });
  document.body.append(overlay);
}

function openGameMenu(): void {
  const overlay = h('div', { class: 'modal-backdrop' });
  const modal = h('div', { class: 'modal' });
  const fileInput = h('input') as HTMLInputElement;
  fileInput.type = 'file';
  fileInput.accept = '.json,application/json';
  fileInput.style.display = 'none';
  fileInput.addEventListener('change', () => {
    const file = fileInput.files?.[0];
    if (file) {
      overlay.remove();
      importSaveFile(file);
    }
  });

  const slots = h('div', { class: 'menu-slots' });
  for (let slot = 1; slot <= SLOT_COUNT; slot++) {
    const info = slotInfo(slot);
    const row = h('div', { class: `menu-slot${slot === activeSlot ? ' active' : ''}` }, [
      h('div', { class: 'menu-slot-main' }, [
        h('span', { class: 'menu-slot-name', text: `存档 ${slot}${slot === activeSlot ? ' · 当前' : ''}` }),
        h('span', {
          class: 'muted small',
          text: info
            ? `${info.team.short} · 第 ${info.season} 赛季 · 第 ${Math.min(info.round + 1, 38)} 轮`
            : '空',
        }),
      ]),
    ]);
    const actions = h('div', { class: 'menu-slot-actions' });
    if (info) {
      actions.append(
        h('button', {
          class: 'btn btn-sm',
          text: '读取',
          on: {
            click: () => {
              overlay.remove();
              loadSlot(slot);
            },
          },
        }),
      );
    }
    if (state) {
      actions.append(
        h('button', {
          class: 'btn btn-sm',
          text: '保存',
          on: {
            click: () => {
              saveToSlot(slot);
              overlay.remove();
            },
          },
        }),
      );
    }
    if (info) {
      actions.append(
        h('button', {
          class: 'btn btn-sm btn-ghost',
          text: '删除',
          on: {
            click: () => {
              deleteSlot(slot);
              overlay.remove();
              openGameMenu();
            },
          },
        }),
      );
    }
    row.append(actions);
    slots.append(row);
  }

  modal.append(
    h('div', { class: 'modal-head' }, [
      h('div', { class: 'modal-title', text: '菜单' }),
      h('button', { class: 'modal-close', text: '×', on: { click: () => overlay.remove() } }),
    ]),
    h('div', { class: 'menu-body' }, [
      h('div', { class: 'card-title', text: '存档槽位' }),
      slots,
      h('div', { class: 'card-title', text: '选项' }),
      h('div', { class: 'menu-list' }, [
        h('button', { class: 'btn', text: '继续游戏', on: { click: () => overlay.remove() } }),
        h('button', {
          class: 'btn',
          text: '玩法说明',
          on: {
            click: () => {
              overlay.remove();
              openHelp();
            },
          },
        }),
        h('button', {
          class: 'btn',
          text: '设置',
          on: {
            click: () => {
              overlay.remove();
              openSettings();
            },
          },
        }),
        h('button', { class: 'btn', text: '导出存档', on: { click: () => exportSave() } }),
        h('button', { class: 'btn', text: '导入存档', on: { click: () => fileInput.click() } }),
        h('button', {
          class: 'btn',
          text: '情景挑战',
          on: {
            click: () => {
              persist();
              overlay.remove();
              renderScenarioList();
            },
          },
        }),
        h('button', {
          class: 'btn',
          text: 'Roguelike 狂飙',
          on: {
            click: () => {
              persist();
              overlay.remove();
              renderRogueSetup();
            },
          },
        }),
        h('button', {
          class: 'btn btn-ghost',
          text: '返回主菜单',
          on: {
            click: () => {
              persist();
              overlay.remove();
              state = null;
              renderSetup();
            },
          },
        }),
      ]),
    ]),
    fileInput,
  );

  overlay.append(modal);
  overlay.addEventListener('click', (event) => {
    if (event.target === overlay) overlay.remove();
  });
  document.body.append(overlay);
}

function openSettings(): void {
  const overlay = h('div', { class: 'modal-backdrop' });
  const modal = h('div', { class: 'modal' });
  const body = h('div', { class: 'menu-body' });

  const difficultyRow = h('div', { class: 'segmented' });
  const difficulties: { id: Difficulty; label: string }[] = [
    { id: 'easy', label: '轻松' },
    { id: 'normal', label: '普通' },
    { id: 'hard', label: '困难' },
  ];
  for (const item of difficulties) {
    const btn = h('button', {
      class: `seg-btn${settings.difficulty === item.id ? ' active' : ''}`,
      text: item.label,
      on: {
        click: () => {
          settings.difficulty = item.id;
          saveSettings();
          for (const child of difficultyRow.children) child.classList.remove('active');
          btn.classList.add('active');
          toast(`难度：${item.label}`);
        },
      },
    });
    difficultyRow.append(btn);
  }

  const speedRow = h('div', { class: 'segmented' });
  for (const speed of [1, 2, 4]) {
    const btn = h('button', {
      class: `seg-btn${settings.speed === speed ? ' active' : ''}`,
      text: `${speed}x`,
      on: {
        click: () => {
          settings.speed = speed;
          saveSettings();
          for (const child of speedRow.children) child.classList.remove('active');
          btn.classList.add('active');
          toast(`比賽速度：${speed}x（下一场生效）`);
        },
      },
    });
    speedRow.append(btn);
  }

  body.append(
    h('div', { class: 'help-block' }, [
      h('div', { class: 'help-title', text: '难度' }),
      h('div', { class: 'muted small', text: '影响对手的进攻与防守系数，普通为基准。' }),
      difficultyRow,
    ]),
    h('div', { class: 'help-block' }, [
      h('div', { class: 'help-title', text: '比赛速度' }),
      h('div', { class: 'muted small', text: '比赛播放和事件间隔的速度，下一场生效。' }),
      speedRow,
    ]),
    h('div', { class: 'muted small', text: '版本 0.4 · 2026-27 · 存档自动保存在浏览器本地' }),
  );

  modal.append(
    h('div', { class: 'modal-head' }, [
      h('div', { class: 'modal-title', text: '设置' }),
      h('button', { class: 'modal-close', text: '×', on: { click: () => overlay.remove() } }),
    ]),
    body,
  );
  overlay.append(modal);
  overlay.addEventListener('click', (event) => {
    if (event.target === overlay) overlay.remove();
  });
  document.body.append(overlay);
}

/** 首次进入的 5 步引导 */
function openOnboarding(): void {
  const steps: { title: string; text: string }[] = [
    { title: '1 / 5 · 选队与目标', text: '你接手一支球队，董事会按实力给出赛季目标（夺冠 / 前四 / 中游 / 保级）。赛季末按最终排名结算。' },
    { title: '2 / 5 · 备战与阵容', text: '每周先到「备战」看对手情报并选针对指令，再到「首发」确认 11 人；体能低于 70 的球员建议轮换。' },
    { title: '3 / 5 · 比赛', text: '点「开始比赛」进入比赛播放。遇到关键机会可以临场指挥，播放中可点「调整」换人/改战术，中场还能训话。' },
    { title: '4 / 5 · 转会与合同', text: '转会窗在赛季前 3 轮和第 19–21 轮。点「谈判」和卖方砍价；合同到期的球员记得续约，否则赛季末自由离队。' },
    { title: '5 / 5 · 欧战与青训', text: '联赛前 6 名获得下赛季欧战资格。每年青训营出 3 名小将，可以免费提拔；「菜单」里能存档、导出和查看说明。' },
  ];

  const overlay = h('div', { class: 'modal-backdrop' });
  const modal = h('div', { class: 'modal' });
  let index = 0;

  const render = (): void => {
    modal.replaceChildren();
    const step = steps[index];
    const body = h('div', { class: 'menu-body' }, [
      h('div', { class: 'card-title', text: step.title }),
      h('div', { class: 'muted', text: step.text }),
      h('div', { class: 'controls' }, [
        h('button', {
          class: 'btn',
          text: '上一步',
          on: { click: () => { if (index > 0) { index -= 1; render(); } } },
        }),
        h('button', {
          class: 'btn btn-primary',
          text: index === steps.length - 1 ? '开始游戏' : '下一步',
          on: {
            click: () => {
              if (index < steps.length - 1) {
                index += 1;
                render();
              } else {
                localStorage.setItem(ONBOARD_KEY, '1');
                overlay.remove();
              }
            },
          },
        }),
      ]),
    ]);
    modal.append(
      h('div', { class: 'modal-head' }, [
        h('div', { class: 'modal-title', text: '新手引导' }),
        h('button', {
          class: 'modal-close',
          text: '×',
          on: {
            click: () => {
              localStorage.setItem(ONBOARD_KEY, '1');
              overlay.remove();
            },
          },
        }),
      ]),
      body,
    );
  };

  render();
  overlay.append(modal);
  document.body.append(overlay);
}

function maybeShowOnboarding(): void {
  if (params.get('skiponboard') === '1') {
    localStorage.setItem(ONBOARD_KEY, '1');
    return;
  }
  if (localStorage.getItem(ONBOARD_KEY)) return;
  setTimeout(() => openOnboarding(), 400);
}

/* ------------------------------------------------------------------ */
/* 积分榜 / 射手榜                                                      */
/* ------------------------------------------------------------------ */

function computeTable(results: MatchResult[], leagueId: string): TableRow[] {
  const rows = new Map<string, TableRow>();
  for (const entry of TEAMS_BY_LEAGUE[leagueId] ?? []) {
    rows.set(entry.id, {
      teamId: entry.id,
      played: 0,
      won: 0,
      drawn: 0,
      lost: 0,
      goalsFor: 0,
      goalsAgainst: 0,
      points: 0,
    });
  }
  for (const match of results) {
    const home = rows.get(match.homeId);
    const away = rows.get(match.awayId);
    if (!home || !away) continue;
    home.played += 1;
    away.played += 1;
    home.goalsFor += match.homeGoals;
    home.goalsAgainst += match.awayGoals;
    away.goalsFor += match.awayGoals;
    away.goalsAgainst += match.homeGoals;
    if (match.homeGoals > match.awayGoals) {
      home.won += 1;
      home.points += 3;
      away.lost += 1;
    } else if (match.homeGoals < match.awayGoals) {
      away.won += 1;
      away.points += 3;
      home.lost += 1;
    } else {
      home.drawn += 1;
      away.drawn += 1;
      home.points += 1;
      away.points += 1;
    }
  }
  return sortTable([...rows.values()]);
}

function sortedTable(results: MatchResult[], leagueId: string): TableRow[] {
  const table = computeTable(results, leagueId);
  // 赛季还没开打时，按俱乐部强度排，避免按队名 id 随机排列
  if (results.length === 0) {
    table.sort((a, b) => (teamById.get(b.teamId)?.strength ?? 0) - (teamById.get(a.teamId)?.strength ?? 0));
  }
  return table;
}

/* 选队                                                                */
/* ------------------------------------------------------------------ */

let setupLeague = 'laliga';

/** 阵容页排序方式：位置 / 能力 / 身价 / 年龄 / 体能 */
let squadSort: 'position' | 'overall' | 'value' | 'age' | 'condition' = 'position';

function renderSetup(): void {
  clear();

  const existing = loadSave();

  const hero = h('div', { class: 'hero' }, [
    h('div', { class: 'hero-badge', text: '⚽' }),
    h('h1', { text: '五大联赛经理' }),
    h('p', { text: '2026-27 赛季 · 五大联赛 · 96 队 · 从保级到欧冠' }),
    h('div', { class: 'hero-tags' }, [
      h('span', { text: '真实升降级' }),
      h('span', { text: '转会谈判' }),
      h('span', { text: '欧冠 / 欧联 / 欧协联' }),
      h('span', { text: '青训与设施' }),
    ]),
  ]);
  app.append(hero);

  app.append(
    h('div', { class: 'controls' }, [
      h('button', { class: 'btn btn-sm', text: '玩法说明', on: { click: () => openHelp() } }),
      h('button', { class: 'btn btn-sm', text: '导入存档', on: { click: () => pickSaveFile() } }),
    ]),
  );

  if (existing) {
    const team = teamById.get(existing.teamId);
    if (team) {
      const league = LEAGUE_BY_ID.get(existing.leagueId);
      const total = scheduleOf(existing.leagueId).length;
      app.append(
        h('div', { class: 'card' }, [
          h('div', { class: 'card-title', text: '发现存档' }),
          h('div', { class: 'next-match' }, [
            h('div', { class: 'fixture' }, [
              badge(team),
              h('div', {}, [
                h('div', { text: `${team.name} · ${league?.short ?? ''}` }),
                h('div', {
                  class: 'muted small',
                  text: `第 ${existing.season} 赛季 · 第 ${Math.min(existing.round + 1, total)} / ${total} 轮`,
                }),
              ]),
            ]),
            h('div', { style: { display: 'flex', gap: '8px' } }, [
              h('button', {
                class: 'btn btn-primary',
                text: '继续游戏',
                on: {
                  click: () => {
                    state = existing;
                    renderHub('table');
                  },
                },
              }),
              h('button', {
                class: 'btn btn-ghost',
                text: '重新开始',
                on: {
                  click: () => {
                    clearActiveSave();
                    state = null;
                    renderSetup();
                  },
                },
              }),
            ]),
          ]),
        ]),
      );
    }
  }

  // Roguelike 入口
  app.append(
    h('div', { class: 'card' }, [
      h('div', { class: 'card-title', text: 'Roguelike 狂飙' }),
      h('div', {
        class: 'muted small',
        text: '10 场一局，赢一场三选一强化卡，卡片叠加。独立存档，不影响生涯模式。',
      }),
      h('div', { class: 'controls' }, [
        h('button', {
          class: 'btn btn-primary',
          text: '开始 Roguelike',
          on: {
            click: () => {
              rogueSetupLeague = 'laliga';
              renderRogueSetup();
            },
          },
        }),
      ]),
    ]),
  );

  // 情景挑战入口
  app.append(
    h('div', { class: 'card' }, [
      h('div', { class: 'card-title', text: '情景挑战' }),
      h('div', {
        class: 'muted small',
        text: '4 个残局：半场 0-2、10 人应战、最后 10 分钟、以弱抗强。按结果给 1–3 星。',
      }),
      h('div', { class: 'controls' }, [
        h('button', {
          class: 'btn btn-primary',
          text: '开始挑战',
          on: { click: () => renderScenarioList() },
        }),
      ]),
    ]),
  );

  // 联赛切换
  const leagueTabs = h('div', { class: 'tabs', style: { marginTop: '18px' } });
  for (const league of LEAGUES) {
    leagueTabs.append(
      h('button', {
        class: `tab${league.id === setupLeague ? ' active' : ''}`,
        text: `${league.short} · ${(TEAMS_BY_LEAGUE[league.id] ?? []).length} 队`,
        on: {
          click: () => {
            setupLeague = league.id;
            renderSetup();
          },
        },
      }),
    );
  }
  app.append(leagueTabs);

  const league = LEAGUE_BY_ID.get(setupLeague);
  app.append(h('div', { class: 'card-title', text: `选择你的球队 · ${league?.name ?? ''}` }));

  const grid = h('div', { class: 'team-grid' });
  const sorted = [...(TEAMS_BY_LEAGUE[setupLeague] ?? [])].sort((a, b) => b.strength - a.strength);
  for (const team of sorted) {
    const card = h('div', { class: 'team-card' }, [
      badge(team, 40),
      h('div', {}, [
        h('div', { class: 'name', text: team.name }),
        h('div', { class: 'muted small', text: `${team.city} · ${team.stadium}` }),
      ]),
      h('div', { class: 'strength', text: `强度 ${team.strength}` }),
    ]);
    card.addEventListener('click', () => {
    startNewGame(team.id);
    maybeShowOnboarding();
  });
    grid.append(card);
  }
  app.append(grid);
}

function startNewGame(teamId: string, tab: 'table' | 'fixtures' | 'squad' | 'scorers' | 'tactics' = 'table'): void {
  const team = teamById.get(teamId);
  if (!team) return;

  state = {
    version: 7,
    leagueId: team.leagueId,
    teamId,
    season: 1,
    seed: Math.floor(Math.random() * 1_000_000_000),
    round: 0,
    results: [],
    tactics: { ...DEFAULT_TACTICS },
    lineup: null,
    budget: startingBudget(team.strength),
    wageBudget: 0,
    negotiations: {},
    plan: null,
    missions: [],
    cup: null,
    europe: null,
    europa: null,
    conference: null,
    pendingEurope: false,
    pendingEuropa: false,
    pendingConference: false,
    worldTables: {},
    youth: [],
    potential: {},
    boardConfidence: 60,
    finances: { gate: 0, prize: 0, sponsor: 0, installments: 0 },
    installments: [],
    sponsor: null,
    sacked: false,
    history: [],
    records: { biggestWin: null, longestStreak: 0, topScorer: null },
    achievements: {},
    seasonGoals: {},
    injuryHistory: [],
    facilities: { training: 1, medical: 1, stadium: 1, youth: 1 },
    loans: [],
    managerReputation: 50,
    lastRatings: {},
    lastMotm: null,
    pendingCup: false,
    training: 'recovery',
    condition: {},
    playerEdits: {},
    transfersOut: [],
    transfersIn: [],
    worldAdditions: {},
    worldRemovals: {},
    transferLog: [],
    scoutMissions: [],
    analysts: ['analyst-1'],
    planHistory: [],
    analystRep: {},
    contracts: {},
    freeAgents: [],
    injuries: {},
    injuryTypes: {},
    matchLoad: {},
    yellows: {},
    suspensions: {},
    morale: 60,
    fans: 60,
    pendingEvent: null,
    sponsorDeal: null,
    unhappy: [],
  };
  rebuildWorld();
  state.wageBudget = Math.round((wageBill() + wageAllowance(team.strength)) * 10) / 10;
  state.missions = generateMissions(
    state.seed,
    state.season,
    team,
    TEAMS_BY_LEAGUE[team.leagueId] ?? [],
    scheduleOf(team.leagueId).length,
  );
  state.cup = createCup(state.seed, TEAMS_BY_LEAGUE[team.leagueId] ?? [], teamId);
  const competitions = europeFromStrength(state.seed, teamId);
  state.europe = competitions.ucl;
  state.europa = competitions.uel;
  state.conference = competitions.conference;
  state.youth = generateYouth(team);
  persist();
  renderHub(tab);
}

/** 接受豪门邀请：保留队史、成就与声望，在新俱乐部开启新生涯 */
function acceptJobOffer(club: Team): void {
  if (!state) return;
  const meta = {
    history: state.history,
    achievements: state.achievements,
    managerReputation: state.managerReputation,
    records: state.records,
  };
  startNewGame(club.id);
  if (!state) return;
  state.history = meta.history;
  state.achievements = meta.achievements;
  state.managerReputation = meta.managerReputation;
  state.records = meta.records;
  persist();
  toast(`你成为 ${club.name} 的主教练`);
  renderHub('table');
}

/* 主页                                                                */
/* ------------------------------------------------------------------ */

/* ------------------------------------------------------------------ */
/* 国内杯赛                                                            */
/* ------------------------------------------------------------------ */

function simulateCupFixture(match: CupMatch, detailed: boolean): { homeGoals: number; awayGoals: number } {
  if (!state) return { homeGoals: 0, awayGoals: 0 };
  const home = teamById.get(match.homeId);
  const away = teamById.get(match.awayId);
  const stage = state.cup?.stage ?? 0;
  const rand = seededRandom(`cup:${state.seed}:${state.season}:${stage}:${match.homeId}:${match.awayId}`);
  const detail = simulateDetailedMatch(
    {
      teamId: match.homeId,
      teamName: home?.name ?? match.homeId,
      players: matchPlayers(match.homeId),
    },
    {
      teamId: match.awayId,
      teamName: away?.name ?? match.awayId,
      players: matchPlayers(match.awayId),
    },
    rand,
    detailed,
    conditionsFor(match.homeId, match.awayId),
  );
  return { homeGoals: detail.homeGoals, awayGoals: detail.awayGoals };
}

/** 推进杯赛：到了检查点就结算。auto=true 时连玩家的比赛也自动模拟 */
function advanceCup(auto: boolean): void {
  if (!state?.cup) return;
  const cup = state.cup;

  while (cup.stage < 4 && state.round >= CUP_CHECKPOINTS[cup.stage]) {
    const mine = userCupMatch(cup, state.teamId);
    if (!auto && cup.userAlive && mine) {
      state.pendingCup = true;
      return;
    }
    const rand = seededRandom(`cup-stage:${state.seed}:${state.season}:${cup.stage}`);
    simulateCupStage(cup, (match) => simulateCupFixture(match, false), rand, state.teamId);
    state.pendingCup = false;
    if (!auto) return;
  }
}

function playCupMatch(): void {
  if (!state?.cup) return;
  const cup = state.cup;
  const match = userCupMatch(cup, state.teamId);
  if (!match) return;

  const roundName = cupRoundName(cup.stage);
  const rand = seededRandom(`cup-user:${state.seed}:${state.season}:${cup.stage}`);
  const home = teamById.get(match.homeId);
  const away = teamById.get(match.awayId);
  const detail = simulateDetailedMatch(
    {
      teamId: match.homeId,
      teamName: home?.name ?? match.homeId,
      players: matchPlayers(match.homeId),
    },
    {
      teamId: match.awayId,
      teamName: away?.name ?? match.awayId,
      players: matchPlayers(match.awayId),
    },
    rand,
    true,
    conditionsFor(match.homeId, match.awayId),
  );

  match.homeGoals = detail.homeGoals;
  match.awayGoals = detail.awayGoals;

  const stageRand = seededRandom(`cup-stage:${state.seed}:${state.season}:${cup.stage}`);
  simulateCupStage(cup, (other) => simulateCupFixture(other, false), stageRand, state.teamId);
  state.pendingCup = false;
  persist();
  renderCupResult(detail, match, roundName);
}

function renderCupResult(detail: DetailedMatch, match: CupMatch, roundName: string): void {
  clear();
  if (!state) return;
  const advanced =
    (match.homeId === state.teamId && (match.homeGoals ?? 0) >= (match.awayGoals ?? 0)) ||
    (match.awayId === state.teamId && (match.awayGoals ?? 0) >= (match.homeGoals ?? 0));

  app.append(
    h('div', { class: 'final-banner' }, [
      h('div', { class: 'muted', text: `杯赛 · ${roundName}` }),
      h('div', {
        class: 'big',
        text: `${teamName(match.homeId)} ${match.homeGoals} - ${match.awayGoals} ${teamName(match.awayId)}`,
      }),
      h('div', {
        class: advanced ? 'mission-pass' : 'mission-fail',
        text: advanced ? '晋级' : '出局',
      }),
    ]),
  );

  const goals = detail.events.filter((event) => event.type === 'goal' && event.text);
  if (goals.length > 0) {
    const list = h('div', { class: 'card' }, [h('div', { class: 'card-title', text: '进球' })]);
    for (const event of goals) {
      list.append(
        h('div', { class: 'event goal' }, [
          h('div', { class: 'min', text: `${event.minute}'` }),
          h('div', { text: event.text }),
        ]),
      );
    }
    app.append(list);
  }

  app.append(
    h('div', { class: 'controls', style: { justifyContent: 'center' } }, [
      h('button', { class: 'btn btn-primary', text: '继续', on: { click: () => renderHub('cup') } }),
    ]),
  );
}

function renderCupTab(panel: HTMLElement): void {
  if (!state?.cup) {
    panel.append(h('div', { class: 'muted', text: '本赛季没有杯赛。' }));
    return;
  }
  const cup = state.cup;

  panel.append(h('div', { class: 'card-title', text: '国内杯赛 · 16 队单场淘汰' }));

  if (cup.stage >= 4) {
    panel.append(
      h('div', { class: 'board-row' }, [
        h('span', { class: 'muted', text: '冠军' }),
        h('span', { text: teamName(cup.champion ?? '') }),
      ]),
    );
  } else {
    panel.append(
      h('div', {
        class: 'muted small',
        text: `当前：${cupRoundName(cup.stage)}${cup.userAlive ? '' : '（你已出局）'}`,
      }),
    );
  }

  for (let stage = 0; stage < Math.min(cup.rounds.length, 4); stage++) {
    const match = cup.rounds[stage].find(
      (item) => item.homeId === state!.teamId || item.awayId === state!.teamId,
    );
    if (!match) continue;
    const text =
      match.homeGoals !== undefined
        ? `${teamName(match.homeId)} ${match.homeGoals} - ${match.awayGoals} ${teamName(match.awayId)}`
        : `${teamName(match.homeId)} vs ${teamName(match.awayId)}（未赛）`;
    panel.append(
      h('div', { class: 'board-row' }, [
        h('span', { class: 'muted', text: cupRoundName(stage) }),
        h('span', { text }),
      ]),
    );
  }

  if (cup.stage < 4 && cup.userAlive && !state.pendingCup) {
    panel.append(
      h('div', {
        class: 'muted small',
        text: `下一轮在联赛第 ${CUP_CHECKPOINTS[cup.stage]} 轮之后。`,
      }),
    );
  }
}

/* ------------------------------------------------------------------ */
/* 欧战                                                                */
/* ------------------------------------------------------------------ */

/** 新赛季/首季：按实力排出五大联赛前 6 进欧冠，7–12 名进欧联 */
function europeFromStrength(
  seed: number,
  userId: string,
): { ucl: EuropeState; uel: EuropeState; conference: EuropeState } {
  const order = LEAGUES.map((league) => ({
    leagueId: league.id,
    teamIds: [...(TEAMS_BY_LEAGUE[league.id] ?? [])]
      .sort((a, b) => b.strength - a.strength)
      .map((team) => team.id),
  }));
  const uclTeams = europeParticipants(order, ALL_TEAMS);
  const uelTeams = europeParticipants(
    order.map((league) => ({ leagueId: league.leagueId, teamIds: league.teamIds.slice(6, 12) })),
    ALL_TEAMS,
    uclTeams,
  );
  const conferenceTeams = europeParticipants(
    order.map((league) => ({ leagueId: league.leagueId, teamIds: league.teamIds.slice(12, 18) })),
    ALL_TEAMS,
    [...uclTeams, ...uelTeams],
  );
  return {
    ucl: createEurope(seed, uclTeams, userId, 'ucl'),
    uel: createEurope(seed + 1, uelTeams, userId, 'uel'),
    conference: createEurope(seed + 2, conferenceTeams, userId, 'uecl'),
  };
}

function competitionName(comp: EuropeComp): string {
  return comp === 'ucl' ? '欧冠' : comp === 'uel' ? '欧联杯' : '欧协联';
}

function simulateEuropeFixture(
  match: CupMatch,
  detailed: boolean,
  comp: EuropeComp = 'ucl',
): DetailedMatch | { homeGoals: number; awayGoals: number } {
  if (!state) return { homeGoals: 0, awayGoals: 0 };
  const home = teamById.get(match.homeId);
  const away = teamById.get(match.awayId);
  const rand = seededRandom(
    `europe:${comp}:${state.seed}:${state.season}:${match.homeId}:${match.awayId}`,
  );
  const detail = simulateDetailedMatch(
    {
      teamId: match.homeId,
      teamName: home?.name ?? match.homeId,
      players: matchPlayers(match.homeId),
    },
    {
      teamId: match.awayId,
      teamName: away?.name ?? match.awayId,
      players: matchPlayers(match.awayId),
    },
    rand,
    detailed,
    conditionsFor(match.homeId, match.awayId),
  );
  return detailed ? detail : { homeGoals: detail.homeGoals, awayGoals: detail.awayGoals };
}

/** 推进一项欧战：到检查点结算；auto=true 时玩家比赛也自动模拟 */
function advanceCompetition(
  euro: EuropeState | null,
  pendingKey: 'pendingEurope' | 'pendingEuropa' | 'pendingConference',
  auto: boolean,
): void {
  if (!state || !euro) return;

  while (euro.stage < 5 && state.round >= EUROPE_CHECKPOINTS[euro.stage]) {
    const mine = userEuropeMatch(euro, state.teamId);
    if (!auto && euro.userAlive && mine) {
      state[pendingKey] = true;
      return;
    }
    const rand = seededRandom(
      `${euro.comp}-stage:${state.seed}:${state.season}:${euro.stage}`,
    );
    simulateEuropeStage(
      euro,
      (match) => simulateEuropeFixture(match, false, euro.comp) as { homeGoals: number; awayGoals: number },
      rand,
      state.teamId,
    );
    state[pendingKey] = false;
    if (!auto) return;
  }
}

function playCompetition(
  euro: EuropeState | null,
  pendingKey: 'pendingEurope' | 'pendingEuropa' | 'pendingConference',
): void {
  if (!state || !euro) return;
  const match = userEuropeMatch(euro, state.teamId);
  if (!match) return;

  const roundName = europeRoundName(euro.stage);
  const detail = simulateEuropeFixture(match, true, euro.comp) as DetailedMatch;
  match.homeGoals = detail.homeGoals;
  match.awayGoals = detail.awayGoals;

  const rand = seededRandom(`${euro.comp}-stage:${state.seed}:${state.season}:${euro.stage}`);
  simulateEuropeStage(
    euro,
    (other) => simulateEuropeFixture(other, false, euro.comp) as { homeGoals: number; awayGoals: number },
    rand,
    state.teamId,
  );
  state[pendingKey] = false;
  persist();
  renderEuropeResult(detail, match, roundName, euro.comp);
}

function renderEuropeResult(
  detail: DetailedMatch,
  match: CupMatch,
  roundName: string,
  comp: EuropeComp,
): void {
  clear();
  if (!state) return;
  const advanced =
    (match.homeId === state.teamId && (match.homeGoals ?? 0) >= (match.awayGoals ?? 0)) ||
    (match.awayId === state.teamId && (match.awayGoals ?? 0) >= (match.homeGoals ?? 0));

  app.append(
    h('div', { class: 'final-banner' }, [
      h('div', { class: 'muted', text: `${competitionName(comp)} · ${roundName}` }),
      h('div', {
        class: 'big',
        text: `${teamName(match.homeId)} ${match.homeGoals} - ${match.awayGoals} ${teamName(match.awayId)}`,
      }),
      h('div', { class: advanced ? 'mission-pass' : 'mission-fail', text: advanced ? '晋级' : '出局' }),
    ]),
  );

  const goals = detail.events.filter((event) => event.type === 'goal' && event.text);
  if (goals.length > 0) {
    const list = h('div', { class: 'card' }, [h('div', { class: 'card-title', text: '进球' })]);
    for (const event of goals) {
      list.append(
        h('div', { class: 'event goal' }, [
          h('div', { class: 'min', text: `${event.minute}'` }),
          h('div', { text: event.text }),
        ]),
      );
    }
    app.append(list);
  }

  app.append(
    h('div', { class: 'controls', style: { justifyContent: 'center' } }, [
      h('button', { class: 'btn btn-primary', text: '继续', on: { click: () => renderHub('europe') } }),
    ]),
  );
}

function renderEuropeTab(panel: HTMLElement): void {
  if (!state) return;
  panel.append(h('div', { class: 'card-title', text: '欧战' }));

  const entries: {
    euro: EuropeState | null;
    label: string;
    pending: boolean;
    pendingKey: 'pendingEurope' | 'pendingEuropa' | 'pendingConference';
  }[] = [
    { euro: state.europe, label: '欧冠', pending: state.pendingEurope, pendingKey: 'pendingEurope' },
    { euro: state.europa, label: '欧联杯', pending: state.pendingEuropa, pendingKey: 'pendingEuropa' },
    {
      euro: state.conference,
      label: '欧协联',
      pending: state.pendingConference,
      pendingKey: 'pendingConference',
    },
  ];

  for (const entry of entries) {
    const block = h('div', { class: 'card', style: { marginTop: '12px' } });
    block.append(h('div', { class: 'card-title', text: `${entry.label} · 32 队单场淘汰` }));
    panel.append(block);

    if (!entry.euro) {
      block.append(
        h('div', { class: 'muted', text: `本赛季没有${entry.label}资格。` }),
      );
      continue;
    }

    const euro = entry.euro;
    const qualified = euro.rounds[0]?.some(
      (match) => match.homeId === state!.teamId || match.awayId === state!.teamId,
    );
    if (!qualified) {
      block.append(h('div', { class: 'muted', text: `本赛季没有拿到${entry.label}资格。` }));
      if (euro.stage >= 5) {
        block.append(
          h('div', { class: 'board-row' }, [
            h('span', { class: 'muted', text: `${entry.label}冠军` }),
            h('span', { text: teamName(euro.champion ?? '') }),
          ]),
        );
      }
      continue;
    }

    if (euro.stage >= 5) {
      block.append(
        h('div', { class: 'board-row' }, [
          h('span', { class: 'muted', text: `${entry.label}冠军` }),
          h('span', { text: teamName(euro.champion ?? '') }),
        ]),
      );
    } else {
      block.append(
        h('div', {
          class: 'muted small',
          text: `当前：${europeRoundName(euro.stage)}${euro.userAlive ? '' : '（你已出局）'}`,
        }),
      );
    }

    for (let stage = 0; stage < Math.min(euro.rounds.length, 5); stage++) {
      const match = euro.rounds[stage].find(
        (item) => item.homeId === state!.teamId || item.awayId === state!.teamId,
      );
      if (!match) continue;
      const text =
        match.homeGoals !== undefined
          ? `${teamName(match.homeId)} ${match.homeGoals} - ${match.awayGoals} ${teamName(match.awayId)}`
          : `${teamName(match.homeId)} vs ${teamName(match.awayId)}（未赛）`;
      block.append(
        h('div', { class: 'board-row' }, [
          h('span', { class: 'muted', text: europeRoundName(stage) }),
          h('span', { text }),
        ]),
      );
    }

    if (entry.pending) {
      block.append(
        h('div', { class: 'controls' }, [
          h('button', {
            class: 'btn btn-primary',
            text: `进行${entry.label} · ${europeRoundName(euro.stage)}`,
            on: {
              click: () => playCompetition(euro, entry.pendingKey),
            },
          }),
        ]),
      );
    } else if (euro.stage < 5 && euro.userAlive) {
      block.append(
        h('div', {
          class: 'muted small',
          text: `下一轮在联赛第 ${EUROPE_CHECKPOINTS[euro.stage]} 轮之后。`,
        }),
      );
    }
  }

  // 上赛季五大联赛冠军
  const champions = LEAGUES.map((league) => {
    const order = state!.worldTables[league.id];
    return order?.[0] ? `${league.short}：${teamName(order[0])}` : null;
  }).filter(Boolean);
  if (champions.length > 0) {
    panel.append(h('div', { class: 'card-title', text: '上赛季五大联赛冠军' }));
    panel.append(h('div', { class: 'muted small', text: champions.join(' · ') }));
  }
}



function userStreak(): { type: 'win' | 'draw' | 'loss' | null; count: number } {
  if (!state) return { type: null, count: 0 };
  const mine = state.results.filter(
    (match) => match.homeId === state!.teamId || match.awayId === state!.teamId,
  );

  let type: 'win' | 'draw' | 'loss' | null = null;
  let count = 0;
  for (let i = mine.length - 1; i >= 0; i--) {
    const match = mine[i];
    const isHome = match.homeId === state.teamId;
    const scored = isHome ? match.homeGoals : match.awayGoals;
    const conceded = isHome ? match.awayGoals : match.homeGoals;
    const outcome: 'win' | 'draw' | 'loss' =
      scored > conceded ? 'win' : scored === conceded ? 'draw' : 'loss';
    if (type === null) {
      type = outcome;
      count = 1;
    } else if (outcome === type) {
      count += 1;
    } else {
      break;
    }
  }
  return { type, count };
}

function maybeTriggerEvent(): void {
  if (!state || state.pendingEvent) return;
  const streak = userStreak();
  const team = teamById.get(state.teamId);
  const event = eventForStreak(
    streak.type,
    streak.count,
    state.seed + state.season,
    state.round,
    team?.strength ?? 70,
    Boolean(state.sponsorDeal),
  );
  if (event) {
    state.pendingEvent = event;
    persist();
    return;
  }

  // 每 5 轮一次更衣室事件
  if (state.round > 0 && state.round % 5 === 0) {
    const rand = seededRandom(`locker:${state.seed}:${state.season}:${state.round}`);
    if (rand() < 0.7) {
      const squad = squadById.get(state.teamId) ?? [];
      const notable = squad.filter((player) => player.overall >= 70);
      const pool = notable.length > 0 ? notable : squad;
      if (pool.length > 0) {
        const player = pool[Math.floor(rand() * pool.length)];
        state.pendingEvent = lockerEvent(
          state.round,
          player.id,
          player.name,
          Math.floor(rand() * 1000),
        );
        persist();
      }
    }
  }
}

function applyEvent(option: EventOption): void {
  if (!state) return;
  const effect = option.effect;
  if (effect.fans) state.fans = Math.max(0, Math.min(100, state.fans + effect.fans));
  if (effect.morale) state.morale = Math.max(0, Math.min(100, state.morale + effect.morale));
  if (effect.budget) state.budget = Math.round((state.budget + effect.budget) * 10) / 10;
  if (effect.wage) state.wageBudget = Math.round((state.wageBudget + effect.wage) * 10) / 10;
  if (effect.unhappy && !state.unhappy.includes(effect.unhappy)) state.unhappy.push(effect.unhappy);
  if (option.clause) state.sponsorDeal = option.clause;
  state.pendingEvent = null;
  persist();
  toast(`已处理：${option.label}`);
  renderHub('table');
}

function renderEventCard(): void {
  if (!state?.pendingEvent) return;
  const event = state.pendingEvent;
  const card = h('div', { class: 'card decision-card', style: { marginTop: '14px' } }, [
    h('div', { class: 'card-title', text: event.title }),
    h('div', { class: 'muted', text: event.text }),
  ]);

  for (const option of event.options) {
    card.append(
      h('button', {
        class: 'btn decision-btn',
        text: `${option.label}　${option.detail}`,
        on: { click: () => applyEvent(option) },
      }),
    );
  }
  app.append(card);
}

function renderHub(
  tab:
    | 'table'
    | 'mission'
    | 'cup'
    | 'schedule'
    | 'fixtures'
    | 'squad'
    | 'lineup'
    | 'prep'
    | 'tactics'
    | 'training'
    | 'transfers'
    | 'scorers'
    | 'europe'
    | 'history',
): void {
  clear();
  if (!state) {
    renderSetup();
    return;
  }

  const team = teamById.get(state.teamId);
  if (!team) {
    renderSetup();
    return;
  }

  if (state.sacked) {
    renderSacked(team);
    return;
  }

  const table = sortedTable(state.results, state.leagueId);
  const leagueSchedule = scheduleOf(state.leagueId);
  const totalRounds = leagueSchedule.length;
  const leagueInfo = LEAGUE_BY_ID.get(state.leagueId);
  const myRow = table.find((row) => row.teamId === state!.teamId);
  const myPosition = table.findIndex((row) => row.teamId === state!.teamId) + 1;

  // 顶栏
  app.append(
    h('div', { class: 'topbar' }, [
      h('div', { class: 'club-id' }, [
        badge(team, 40),
        h('div', {}, [
          h('div', { class: 'title', text: team.name }),
          h('div', {
            class: 'muted small',
            text: `${leagueInfo?.short ?? ''} · 第 ${state.season} 赛季 · 第 ${Math.min(state.round + 1, totalRounds)} / ${totalRounds} 轮`,
          }),
        ]),
      ]),
      h('div', { class: 'topbar-stats' }, [
        h('div', { class: 'small muted', text: objectiveFor(team) }),
        h('div', { class: 'small muted', text: `预算 ${formatMoney(state.budget)}` }),
        h('div', { class: 'small muted', text: `工资 ${formatMoney(wageBill())}/${formatMoney(wageBudget())}` }),
        h('div', { class: 'small muted', text: `士气 ${state.morale}` }),
        h('div', { class: 'small muted', text: `球迷 ${state.fans}` }),
        h('div', { class: 'small muted', text: `董事会 ${state.boardConfidence}` }),
        h('div', { class: 'small muted', text: `声望 ${Math.round(state.managerReputation)}` }),
        h('div', { class: 'small muted', text: `排名 ${myPosition || '—'} · ${myRow?.points ?? 0} 分` }),
      ]),
      h('div', { class: 'topbar-actions' }, [
        h('button', {
          class: 'btn btn-ghost btn-sm',
          text: '菜单',
          on: { click: () => openGameMenu() },
        }),
        h('button', {
          class: 'btn btn-ghost btn-sm',
          text: '重新开始',
          on: {
            click: () => {
              if (!confirm('确定要放弃当前赛季吗？')) return;
              clearActiveSave();
              state = null;
              renderSetup();
            },
          },
        }),
      ]),
    ]),
  );

  if (state.round >= totalRounds) {
    renderSeasonEnd(table);
    return;
  }

  if (state.pendingEvent) renderEventCard();

  if (state.pendingCup && state.cup && state.cup.stage < 4) {
    const opponentId = cupOpponent(state.cup, state.teamId);
    const opponent = opponentId ? teamById.get(opponentId) : undefined;
    app.append(
      h('div', { class: 'card decision-card' }, [
        h('div', { class: 'card-title', text: `杯赛 · ${cupRoundName(state.cup.stage)}` }),
        h('div', { class: 'next-match' }, [
          h('div', { class: 'fixture' }, [
            badge(opponent ?? team, 44),
            h('div', {}, [
              h('div', { text: `${team.name} vs ${opponent?.name ?? ''}` }),
              h('div', { class: 'muted small', text: '单场淘汰，平局点球决胜' }),
            ]),
          ]),
          h('button', {
            class: 'btn btn-primary',
            text: '打杯赛',
            on: { click: () => playCupMatch() },
          }),
        ]),
      ]),
    );
  }

  // 下一场
  const fixture = leagueSchedule[state.round].find(
    (pair) => pair[0] === state!.teamId || pair[1] === state!.teamId,
  );
  if (fixture && tab === 'table') {
    const isHome = fixture[0] === state.teamId;
    const opponentId = isHome ? fixture[1] : fixture[0];
    const opponent = teamById.get(opponentId);
    app.append(
      h('div', { class: 'card match-card' }, [
        h('div', { class: 'match-meta' }, [
          h('span', { text: `第 ${state.round + 1} 轮` }),
          h('span', { text: isHome ? '主场' : '客场' }),
          h('span', { text: opponent?.stadium ?? '' }),
        ]),
        h('div', { class: 'match-poster' }, [
          h('div', { class: 'poster-side' }, [
            badge(team, 56),
            h('div', { class: 'poster-name', text: team.name }),
            h('div', { class: 'muted small', text: isHome ? '主场' : '客场' }),
          ]),
          h('div', { class: 'poster-vs' }, [
            h('span', { text: 'VS' }),
            h('div', { class: 'poster-round', text: state.tactics.formation }),
          ]),
          h('div', { class: 'poster-side' }, [
            opponent ? badge(opponent, 56) : h('span'),
            h('div', { class: 'poster-name', text: opponent?.name ?? '' }),
            h('div', { class: 'muted small', text: `强度 ${opponent?.strength ?? '—'}` }),
          ]),
        ]),
        h('div', { class: 'controls', style: { justifyContent: 'center' } }, [
          h('button', {
            class: 'btn btn-primary',
            text: '开始比赛',
            on: { click: () => startMatch(fixture[0], fixture[1]) },
          }),
        ]),
      ]),
    );
  }

  // 赞助商选择
  if (!state.sponsor && state.round === 0 && tab === 'table') {
    const sponsorCard = h('div', { class: 'card' }, [
      h('div', { class: 'card-title', text: '选择赞助商' }),
      h('div', {
        class: 'muted small',
        text: '签约后固定赞助费立刻到账，奖金在赛季末按最终排名或进球数结算。',
      }),
    ]);
    for (const offer of SPONSOR_OFFERS) {
      sponsorCard.append(
        h('div', { class: 'contract-row' }, [
          h('span', { class: 'contract-name', text: offer.name }),
          h('span', { class: 'muted small', text: offer.desc }),
          h('span', { class: 'contract-fee', text: `${formatMoney(offer.fixed)}` }),
          h('button', {
            class: 'btn btn-sm',
            text: '签约',
            on: { click: () => signSponsor(offer) },
          }),
        ]),
      );
    }
    app.append(sponsorCard);
  }

  // 标签页
  const tabs: { key: typeof tab; label: string; icon: string }[] = [
    { key: 'table', label: '积分榜', icon: '🏆' },
    { key: 'mission', label: '任务', icon: '🎯' },
    { key: 'cup', label: '杯赛', icon: '🏅' },
    { key: 'europe', label: '欧战', icon: '⭐' },
    { key: 'schedule', label: '日程', icon: '📅' },
    { key: 'fixtures', label: '赛程', icon: '🗓️' },
    { key: 'squad', label: '阵容', icon: '👥' },
    { key: 'lineup', label: '首发', icon: '📋' },
    { key: 'prep', label: '备战', icon: '🔎' },
    { key: 'tactics', label: '战术', icon: '♟️' },
    { key: 'training', label: '训练', icon: '💪' },
    { key: 'transfers', label: '转会', icon: '💰' },
    { key: 'scorers', label: '射手榜', icon: '⚽' },
    { key: 'history', label: '队史', icon: '📜' },
  ];
  const tabBar = h('div', { class: 'tabs' });
  for (const item of tabs) {
    tabBar.append(
      h('button', {
        class: `tab${item.key === tab ? ' active' : ''}`,
        on: { click: () => renderHub(item.key) },
      }, [
        h('span', { class: 'tab-icon', text: item.icon }),
        h('span', { text: item.label }),
      ]),
    );
  }
  app.append(tabBar);

  const panel = h('div', { class: 'card' });
  app.append(panel);

  if (params.get('debug') === '1') {
    app.append(
      h('pre', {
        class: 'small',
        text: JSON.stringify(
          {
            round: state.round,
            morale: state.morale,
            injuries: state.injuries,
            suspensions: state.suspensions,
            yellows: state.yellows,
          },
          null,
          1,
        ),
      }),
    );
  }

  if (tab === 'table') renderTableTab(panel, table);
  else if (tab === 'mission') renderMissionTab(panel, team);
  else if (tab === 'cup') renderCupTab(panel);
  else if (tab === 'europe') renderEuropeTab(panel);
  else if (tab === 'schedule') renderScheduleTab(panel);
  else if (tab === 'fixtures') renderFixturesTab(panel);
  else if (tab === 'squad') renderSquadTab(panel, team);
  else if (tab === 'lineup') renderLineupTab(panel, team);
  else if (tab === 'prep') renderPrepTab(panel);
  else if (tab === 'tactics') renderTacticsTab(panel, team);
  else if (tab === 'training') renderTrainingTab(panel, team);
  else if (tab === 'transfers') renderTransfersTab(panel);
  else if (tab === 'history') renderHistoryTab(panel);
  else renderScorersTab(panel);

  applyV2Layout();
}

/** 把顶栏和标签重排成“侧边栏 + 主区域”的经理模式外壳 */
function applyV2Layout(): void {
  if (params.get('legacy') === '1') return;
  const root = document.getElementById('app');
  if (!root) return;
  const topbar = root.querySelector('.topbar');
  const tabs = root.querySelector('.tabs');
  if (!topbar || !tabs) return;

  const rest = [...root.children].filter((el) => el !== topbar && el !== tabs);
  const side = h('aside', { class: 'v2-side' });
  const badgeEl = topbar.querySelector('.badge')?.cloneNode(true) as HTMLElement | undefined;
  const clubName = topbar.querySelector('.title')?.textContent ?? '';
  side.append(
    h('div', { class: 'v2-brand' }, [
      badgeEl ?? h('span'),
      h('div', { class: 'v2-brand-text' }, [
        h('div', { class: 'v2-club', text: clubName }),
        h('div', { class: 'v2-sub', text: '经理模式' }),
      ]),
    ]),
    h('div', { class: 'v2-nav-label', text: '导航' }),
    tabs,
    h('button', {
      class: 'btn btn-ghost btn-sm v2-menu',
      text: '菜单',
      on: { click: () => openGameMenu() },
    }),
  );

  const main = h('main', { class: 'v2-main' }, [topbar, ...rest]);
  root.replaceChildren(h('div', { class: 'v2-shell' }, [side, main]));
}

function renderSquadTab(panel: HTMLElement, team: Team): void {
  if (!state) return;
  const players = [...(squadById.get(team.id) ?? [])];

  // 医疗室：伤停名单 + 高风险名单
  const injured = players.filter((player) => (state!.injuries[player.id] ?? 0) > 0);
  const atRisk = players.filter(
    (player) =>
      (state!.injuries[player.id] ?? 0) === 0 &&
      ((state!.matchLoad[player.id] ?? 0) >= 3 || (state!.condition[player.id] ?? 100) < 50),
  );

  const medical = h('div', { class: 'medical-card' }, [
    h('div', { class: 'medical-head' }, [
      h('div', { class: 'medical-title', text: '医疗室' }),
      h('span', { class: 'medical-count', text: `${injured.length} 人伤停` }),
    ]),
  ]);

  if (injured.length === 0) {
    medical.append(h('div', { class: 'muted small', text: '全员健康。' }));
  } else {
    for (const player of injured) {
      const weeks = state.injuries[player.id] ?? 0;
      medical.append(
        h('div', { class: 'medical-row' }, [
          h('span', { class: 'medical-name', text: player.name }),
          h('span', { class: 'injury-tag', text: injuryLabel(state.injuryTypes[player.id]) }),
          h('span', { class: 'medical-weeks', text: `${weeks} 周` }),
        ]),
      );
    }
  }

  if (atRisk.length > 0) {
    medical.append(
      h('div', {
        class: 'medical-warn',
        text: `高风险：${atRisk
          .slice(0, 5)
          .map((player) => player.name)
          .join('、')}${atRisk.length > 5 ? ' 等' : ''}（连续首发或体能偏低，建议轮换）`,
      }),
    );
  }

  panel.append(medical);

  // 排序切换
  const sortOptions: { id: typeof squadSort; label: string }[] = [
    { id: 'position', label: '位置' },
    { id: 'overall', label: '能力' },
    { id: 'value', label: '身价' },
    { id: 'age', label: '年龄' },
    { id: 'condition', label: '体能' },
  ];
  const sortBar = h('div', { class: 'sort-bar' }, [h('span', { class: 'sort-label', text: '排序' })]);
  for (const option of sortOptions) {
    sortBar.append(
      h('button', {
        class: `sort-btn${squadSort === option.id ? ' active' : ''}`,
        text: option.label,
        on: {
          click: () => {
            squadSort = option.id;
            renderHub('squad');
          },
        },
      }),
    );
  }
  panel.append(sortBar);

  const conditionOf = (player: Player): number => state!.condition[player.id] ?? 100;

  // 表头随排序方式变化
  const headerLabels =
    squadSort === 'value'
      ? ['位置', '球员', '年龄', '能力', '身价']
      : squadSort === 'condition'
        ? ['位置', '球员', '体能', '能力', '特点']
        : ['位置', '球员', '年龄', '能力', '特点'];
  panel.append(h('div', { class: 'squad-header' }, headerLabels.map((text) => h('span', { text }))));

  const renderRow = (player: Player): HTMLElement => {
    const top = ATTRIBUTE_KEYS.map((key) => ({ key, value: player.attributes[key] }))
      .sort((a, b) => b.value - a.value)
      .slice(0, 2)
      .map((entry) => `${ATTRIBUTE_LABELS[entry.key]} ${entry.value}`)
      .join(' · ');

    const injury = state!.injuries[player.id] ?? 0;
    const suspension = state!.suspensions[player.id] ?? 0;
    const load = state!.matchLoad[player.id] ?? 0;

    const tags: HTMLElement[] = [];
    if (injury > 0) {
      tags.push(
        h('span', { class: 'status-tag injury', text: `${injuryLabel(state!.injuryTypes[player.id])} ${injury} 周` }),
      );
    }
    if (suspension > 0) tags.push(h('span', { class: 'status-tag ban', text: `停 ${suspension} 场` }));
    if (state!.unhappy.includes(player.id)) {
      tags.push(h('span', { class: 'status-tag unhappy', text: '想离队' }));
    }
    if (load >= 3 && injury === 0) {
      tags.push(h('span', { class: 'status-tag load', text: `连续 ${load} 场` }));
    }
    const contractYear = contractEnd(player);
    if (contractYear <= (state?.season ?? 1) + 1) {
      const left = Math.max(0, contractYear - (state?.season ?? 1));
      tags.push(h('span', { class: 'status-tag contract', text: left === 0 ? '合同本赛季到期' : `合同剩 ${left} 年` }));
    }
    const lastRating = state?.lastRatings[player.id];
    if (lastRating !== undefined) {
      tags.push(h('span', { class: 'status-tag rating', text: `上场 ${lastRating.toFixed(1)}` }));
    }
    if (player.age <= 23) {
      const potential = potentialFor(player);
      if (potential > player.overall) {
        tags.push(h('span', { class: 'status-tag potential', text: `潜力 ${potential}` }));
      }
    }

    const third =
      squadSort === 'condition'
        ? h('div', { class: 'muted small', text: `体能 ${conditionOf(player)}` })
        : h('div', { class: 'muted small', text: `${player.age}` });

    const fifth =
      squadSort === 'value'
        ? h('div', { class: 'value-cell', text: formatMoney(playerValue(player)) })
        : h('div', { class: 'attrs', text: top });

    return h('div', { class: `squad-row${injury > 0 ? ' injured' : ''}` }, [
      h('div', { class: 'pos-chip', text: player.position }),
      h('div', { class: 'player-name' }, [h('span', { class: 'pname', text: player.name }), ...tags]),
      third,
      h('div', { class: 'ovr-pill', text: String(Math.round(player.overall)) }),
      fifth,
    ]);
  };

  if (squadSort === 'position') {
    // 按门将 / 后卫 / 中场 / 前锋分组，组内按位置和能力的自然顺序
    const groups = [
      { key: 'GK', label: '门将', positions: ['GK'] },
      { key: 'DEF', label: '后卫', positions: ['LB', 'CB', 'RB'] },
      { key: 'MID', label: '中场', positions: ['DM', 'CM', 'AM'] },
      { key: 'ATT', label: '前锋', positions: ['LW', 'ST', 'RW'] },
    ];
    const posIndex: Record<string, number> = {
      GK: 0,
      LB: 1,
      CB: 2,
      RB: 3,
      DM: 4,
      CM: 5,
      AM: 6,
      LW: 7,
      ST: 8,
      RW: 9,
    };
    const sorted = [...players].sort((a, b) => {
      const posDiff = (posIndex[a.position] ?? 99) - (posIndex[b.position] ?? 99);
      return posDiff !== 0 ? posDiff : b.overall - a.overall;
    });

    for (const group of groups) {
      const members = sorted.filter((player) => group.positions.includes(player.position));
      if (members.length === 0) continue;

      panel.append(
        h('div', { class: 'squad-group-title' }, [
          h('span', { text: group.label }),
          h('span', { class: 'squad-group-count', text: `${members.length} 人` }),
        ]),
      );
      const list = h('div', { class: 'squad-list' });
      for (const player of members) list.append(renderRow(player));
      panel.append(list);
    }
    return;
  }

  const comparators: Record<string, (a: Player, b: Player) => number> = {
    overall: (a, b) => b.overall - a.overall,
    value: (a, b) => playerValue(b) - playerValue(a),
    age: (a, b) => b.age - a.age || b.overall - a.overall,
    condition: (a, b) => conditionOf(a) - conditionOf(b),
  };
  const sorted = [...players].sort(comparators[squadSort] ?? comparators.overall);

  const list = h('div', { class: 'squad-list' });
  for (const player of sorted) list.append(renderRow(player));
  panel.append(list);
}

function effectCell(label: string, value: number): HTMLElement {
  const diff = (value - 1) * 100;
  const text = `${diff >= 0 ? '+' : ''}${diff.toFixed(0)}%`;
  const cls = diff > 1 ? 'up' : diff < -1 ? 'down' : 'flat';
  return h('div', { class: `effect ${cls}` }, [
    h('div', { class: 'effect-label', text: label }),
    h('div', { class: 'effect-value', text }),
  ]);
}

/* ------------------------------------------------------------------ */
/* 训练 / 转会                                                         */
/* ------------------------------------------------------------------ */

function renderTrainingTab(panel: HTMLElement, team: Team): void {
  if (!state) return;

  panel.append(h('div', { class: 'card-title', text: '每周训练重点' }));
  panel.append(
    h('div', {
      class: 'muted small',
      text: '一周节奏随赛程变化：正常一周是“比赛 → 2 恢复 → 2 训练 → 2 恢复”，周中补赛会压缩恢复和训练天数。',
    }),
  );

  const grid = h('div', { class: 'formation-grid' });
  for (const option of TRAINING_OPTIONS) {
    const active = state.training === option.id;
    const focus = option.attributes.length
      ? ` · 提升 ${option.attributes.map((key) => ATTRIBUTE_LABELS[key]).join(' / ')}`
      : '';
    const loadText =
      option.condition === 0 ? '训练日全部转为恢复' : `训练日每天体能 −${option.condition}`;
    const card = h('div', { class: `formation-card${active ? ' active' : ''}` }, [
      h('div', { class: 'formation-name', text: option.label }),
      h('div', { class: 'formation-desc', text: option.description }),
      h('div', {
        class: 'small',
        text: `${loadText}${focus}`,
        style: { color: option.condition === 0 ? '#22c55e' : '#f59e0b', marginTop: '6px' },
      }),
    ]);
    card.addEventListener('click', () => {
      if (!state) return;
      state.training = option.id;
      persist();
      renderHub('training');
    });
    grid.append(card);
  }
  panel.append(grid);

  panel.append(h('div', { class: 'card-title', text: '球员体能' }));
  const list = h('div', { class: 'condition-list' });
  const players = [...(squadById.get(team.id) ?? [])].sort(
    (a, b) => (state!.condition[a.id] ?? 100) - (state!.condition[b.id] ?? 100),
  );
  for (const player of players) {
    const condition = state.condition[player.id] ?? 100;
    const color = condition >= 80 ? '#22c55e' : condition >= 60 ? '#facc15' : '#ef4444';
    list.append(
      h('div', { class: 'condition-row' }, [
        h('div', { class: 'condition-name', text: `${player.position} ${player.name}` }),
        h('div', { class: 'condition-bar' }, [h('i', { style: { width: `${condition}%`, background: color } })]),
        h('div', { class: 'condition-value', text: String(condition) }),
      ]),
    );
  }
  panel.append(list);

  panel.append(h('div', { class: 'card-title', text: '训练设施' }));
  const facilityInfo = [
    { key: 'training' as const, name: '训练场', desc: '年轻球员成长概率每级 +5%', base: 15 },
    { key: 'medical' as const, name: '医疗中心', desc: '恢复更快、受伤概率更低', base: 15 },
    {
      key: 'stadium' as const,
      name: '球场',
      desc: `扩建看台（当前 ${stadiumCapacity(teamById.get(state.teamId)!).toLocaleString('en-US')} 座）`,
      base: 40,
    },
    {
      key: 'youth' as const,
      name: '青训营',
      desc: '每年小将的初始能力与潜力更高',
      base: 20,
    },
  ];
  for (const item of facilityInfo) {
    const level = state.facilities[item.key];
    const cost = item.base + level * 10;
    const button = h('button', {
      class: 'btn btn-sm',
      text: level >= 5 ? '已满级' : '升级',
      on: {
        click: () => {
          if (!state) return;
          if (level >= 5) {
            toast('已经满级');
            return;
          }
          if (state.budget < cost) {
            toast(`预算不足，需要 ${formatMoney(cost)}`);
            return;
          }
          state.budget = Math.round((state.budget - cost) * 10) / 10;
          state.facilities[item.key] = level + 1;
          persist();
          toast(`${item.name} 升级到 Lv.${level + 1}`);
          renderHub('training');
        },
      },
    }) as HTMLButtonElement;
    button.disabled = level >= 5;
    panel.append(
      h('div', { class: 'contract-row' }, [
        h('span', { class: 'contract-name', text: item.name }),
        h('span', { class: 'muted small', text: `Lv.${level} · ${item.desc}` }),
        h('span', { class: 'contract-fee', text: level >= 5 ? '已满级' : formatMoney(cost) }),
        button,
      ]),
    );
  }
}

/** 转会窗：赛季前 3 轮 + 第 19-21 轮。 */
function transferWindowOpen(): boolean {
  if (!state) return false;
  return state.round <= 2 || (state.round >= 18 && state.round <= 20);
}

function marketList(): Player[] {
  // 每队放 3 人：1 个核心（贵、可能不卖）+ 2 个轮换（可谈），保证市场有梯度
  const picked: Player[] = [];
  for (const [teamId, players] of squadById) {
    if (teamId === state?.teamId) continue;
    const ranked = [...players].sort((a, b) => playerValue(b) - playerValue(a));
    for (const index of [0, 3, 7]) {
      if (ranked[index]) picked.push(ranked[index]);
    }
  }
  return picked.sort((a, b) => playerValue(b) - playerValue(a));
}

function mySquad(): Player[] {
  return state ? (squadById.get(state.teamId) ?? []) : [];
}

/** 招募吸引力：球队强度 + 主教练声望加成 */
function clubAppeal(): number {
  const strength = teamById.get(state?.teamId ?? '')?.strength ?? 70;
  const reputation = state?.managerReputation ?? 50;
  return strength + (reputation - 50) / 4;
}

function wageBill(): number {
  return Math.round(mySquad().reduce((sum, player) => sum + playerWage(player), 0) * 10) / 10;
}

/** 工资帽：赛季初按「当前工资 + 空间」确定，之后卖出释放、买入占用。 */
function wageBudget(): number {
  if (!state) return 0;
  if (!state.wageBudget) {
    const team = teamById.get(state.teamId);
    state.wageBudget = Math.round((wageBill() + wageAllowance(team?.strength ?? 70)) * 10) / 10;
  }
  return state.wageBudget;
}

/** 是否为原俱乐部的核心球员（身价前二）。 */
function isStar(player: Player): boolean {
  const squad = squadById.get(player.teamId) ?? [];
  const top = [...squad].sort((a, b) => playerValue(b) - playerValue(a)).slice(0, 2);
  return top.some((item) => item.id === player.id);
}


/** 要价：核心球员加价；只有豪门的头号球星才是非卖品。 */
function askingFor(player: Player): { price: number; blocked: boolean } {
  const origin = teamById.get(player.teamId);
  const base = askingPrice(player);
  const squad = squadById.get(player.teamId) ?? [];
  const ranked = [...squad].sort((a, b) => playerValue(b) - playerValue(a));
  const rank = ranked.findIndex((item) => item.id === player.id);

  if (rank === 0 && (origin?.strength ?? 0) >= 85) {
    return { price: Math.round(base * 1.6 * 10) / 10, blocked: true };
  }
  if (rank <= 1) {
    return { price: Math.round(base * 1.4 * 10) / 10, blocked: false };
  }
  return { price: base, blocked: false };
}

/** AI 之间的转会：每个轮次有小概率发生一笔，双方阵容都会变 */
function runAiTransfers(): void {
  if (!state) return;
  const rand = seededRandom(`ai-transfers:${state.seed}:${state.season}:${state.round}`);
  if (rand() > 0.45) return;

  const leagueTeams = (TEAMS_BY_LEAGUE[state.leagueId] ?? []).filter(
    (team) => team.id !== state!.teamId,
  );
  if (leagueTeams.length < 2) return;

  const seller = leagueTeams[Math.floor(rand() * leagueTeams.length)];
  const buyerCandidates = leagueTeams.filter((team) => team.id !== seller.id);
  const buyer = buyerCandidates[Math.floor(rand() * buyerCandidates.length)];

  const sellerSquad = squadById.get(seller.id) ?? [];
  const buyerSquad = squadById.get(buyer.id) ?? [];
  if (sellerSquad.length <= 16 || buyerSquad.length >= 26) return;

  const candidates = sellerSquad.filter((player) => player.overall < 85);
  if (candidates.length === 0) return;
  const player = candidates[Math.floor(rand() * candidates.length)];

  const additions = state.worldAdditions[seller.id];
  if (additions?.some((item) => item.id === player.id)) {
    state.worldAdditions[seller.id] = additions.filter((item) => item.id !== player.id);
  } else {
    (state.worldRemovals[seller.id] ??= []).push(player.id);
  }
  (state.worldAdditions[buyer.id] ??= []).push({ ...player, teamId: buyer.id });
  rebuildWorld();
}

function completeSign(player: Player, fee: number, wage: number, useInstallments = false): void {
  if (!state) return;
  const seller = teamById.get(player.teamId);
  // 从所有俱乐部的“接收名单”里移除，避免同一球员出现在两家
  for (const clubId of Object.keys(state.worldAdditions)) {
    state.worldAdditions[clubId] = state.worldAdditions[clubId].filter((item) => item.id !== player.id);
  }
  const plan = useInstallments && fee >= 15 ? installmentPlan(fee) : null;
  state.budget = Math.round((state.budget - (plan ? plan.down : fee)) * 10) / 10;
  if (plan) {
    state.installments.push({
      player: player.name,
      club: seller?.short ?? '原俱乐部',
      perSeason: plan.perSeason,
      seasonsLeft: plan.seasonsLeft,
    });
  }
  state.transfersOut.push(player.id);
  state.transfersIn.push({ ...player, teamId: state.teamId });
  state.transferLog.unshift({
    season: state.season,
    round: state.round,
    incoming: true,
    player: player.name,
    club: seller?.short ?? '原俱乐部',
    fee,
  });
  state.transferLog = state.transferLog.slice(0, 30);
  delete state.negotiations[player.id];
  rebuildWorld();
  persist();
  toast(
    `已从 ${seller?.short ?? '原俱乐部'} 签下 ${player.name}：${formatMoney(fee)}${
      plan ? `（首付 ${formatMoney(plan.down)}，剩余分 2 年）` : ''
    }，年薪 ${formatMoney(wage)}`,
  );
  renderHub('transfers');
}

/**
 * 报价流程：意愿 → 非卖品 → 工资空间 → 预算 → 谈判。
 * 谈判规则见 src/domain/negotiation.ts（隐藏底价、逐轮让步、谈崩）。
 */
type OfferOutcome =
  | { status: 'error'; message: string }
  | { status: 'accept'; price: number }
  | { status: 'counter'; price: number }
  | { status: 'dead'; message: string };

/** 报价核心：校验 → 谈判 → 返回结果（对话框和列表共用）。 */
function tryOffer(player: Player, offer: number, budgetBasis = offer): OfferOutcome {
  if (!state) return { status: 'error', message: '没有进行中的赛季' };
  const team = teamById.get(state.teamId);
  if (!team) return { status: 'error', message: '找不到你的球队' };
  if (!transferWindowOpen()) return { status: 'error', message: '转会窗已关闭' };
  if (mySquad().length >= 26) return { status: 'error', message: '阵容已满（26 人）' };

  const interest = transferInterest(player, clubAppeal());
  if (interest === 'refuse') return { status: 'error', message: `${player.name} 无意加盟` };

  const { price, blocked } = askingFor(player);
  if (blocked) {
    return { status: 'error', message: `${player.name} 是${teamById.get(player.teamId)?.short ?? '对方'}的非卖品` };
  }

  const wage = demandedWage(player, interest);
  if (wageBill() + wage > wageBudget()) return { status: 'error', message: '工资空间不足' };
  if (state.budget < budgetBasis) return { status: 'error', message: '转会预算不足' };

  const neg = (state.negotiations[player.id] ??= createNegotiation(
    price,
    `floor:${player.id}`,
    (teamById.get(player.teamId)?.strength ?? 70) >= 82,
  ));

  const result = evaluateOffer(neg, price, offer);
  state.negotiations[player.id] = result.state;

  if (result.kind === 'accept') return { status: 'accept', price: result.price };
  if (result.kind === 'counter') return { status: 'counter', price: result.price };
  return {
    status: 'dead',
    message: result.reason === 'lowball' ? '报价太低，对方拒绝继续谈' : '对方已经关闭谈判',
  };
}

function submitOffer(player: Player, offer: number): void {
  if (!state) return;
  const team = teamById.get(state.teamId);
  if (!team) return;
  const outcome = tryOffer(player, offer);
  if (outcome.status === 'error') {
    toast(outcome.message);
    return;
  }
  if (outcome.status === 'accept') {
    const wage = demandedWage(player, transferInterest(player, clubAppeal()));
    completeSign(player, outcome.price, wage);
    return;
  }
  if (outcome.status === 'counter') {
    toast(`对方还价 ${formatMoney(outcome.price)}`);
    persist();
    renderHub('transfers');
    return;
  }
  toast(outcome.message);
  persist();
  renderHub('transfers');
}

/** 接受对方上一轮的还价。 */
function acceptCounter(player: Player): void {
  if (!state) return;
  const neg = state.negotiations[player.id];
  if (!neg || neg.counter <= 0) return;
  const team = teamById.get(state.teamId);
  if (!team) return;

  const wage = demandedWage(player, transferInterest(player, clubAppeal()));
  if (wageBill() + wage > wageBudget()) {
    toast('工资空间不足');
    return;
  }
  if (state.budget < neg.counter) {
    toast('转会预算不足');
    return;
  }
  completeSign(player, neg.counter, wage);
}

/** 给卖出的球员找一家接收的俱乐部：同联赛、阵容未满、强度接近 */
function pickBuyer(player: Player): Team | undefined {
  if (!state) return undefined;
  const rand = seededRandom(`buyer:${state.season}:${state.round}:${player.id}`);
  const candidates = (TEAMS_BY_LEAGUE[state.leagueId] ?? [])
    .filter((team) => team.id !== state!.teamId)
    .filter((team) => (squadById.get(team.id)?.length ?? 0) < 26)
    .sort((a, b) => Math.abs(a.strength - player.overall) - Math.abs(b.strength - player.overall));
  const pool = candidates.slice(0, 4);
  return pool.length > 0 ? pool[Math.floor(rand() * pool.length)] : undefined;
}

function sellPlayer(player: Player): void {
  if (!state) return;
  const squad = squadById.get(state.teamId) ?? [];
  if (squad.length <= 16) {
    toast('阵容不能少于 16 人');
    return;
  }
  const price = sellingPrice(player);
  const freed = playerWage(player);
  const buyer = pickBuyer(player);
  const index = state.transfersIn.findIndex((item) => item.id === player.id);
  if (index >= 0) state.transfersIn.splice(index, 1);
  else state.transfersOut.push(player.id);

  // 转会必须有人接：把球员加进买方俱乐部
  if (buyer) {
    const additions = (state.worldAdditions[buyer.id] ??= []);
    if (!additions.some((item) => item.id === player.id)) {
      additions.push({ ...player, teamId: buyer.id });
    }
  }

  state.budget = Math.round((state.budget + price) * 10) / 10;
  state.transferLog.unshift({
    season: state.season,
    round: state.round,
    incoming: false,
    player: player.name,
    club: buyer?.short ?? '自由转会',
    fee: price,
  });
  state.transferLog = state.transferLog.slice(0, 30);
  state.unhappy = state.unhappy.filter((id) => id !== player.id);
  if (state.lineup && state.lineup.includes(player.id)) state.lineup = null;
  rebuildWorld();
  persist();
  toast(
    buyer
      ? `已卖给 ${buyer.short}：${player.name}，${formatMoney(price)}，释放年薪 ${formatMoney(freed)}`
      : `已出售 ${player.name}：${formatMoney(price)}，释放年薪 ${formatMoney(freed)}`,
  );
  renderHub('transfers');
}

/** 转会市场筛选：默认只看买得起的 */
let transferFilter: 'affordable' | 'willing' | 'all' = 'affordable';

const negotiationChats = new Map<string, { side: 'you' | 'club' | 'info'; text: string }[]>();

/** 对话框式谈判：和卖方俱乐部来回砍价 */
function openNegotiation(player: Player): void {
  if (!state) return;
  const team = teamById.get(state.teamId);
  const club = teamById.get(player.teamId);
  if (!team) return;
  if (!transferWindowOpen()) {
    toast('转会窗已关闭');
    return;
  }
  const { price, blocked } = askingFor(player);
  if (blocked) {
    toast(`${player.name} 是${club?.short ?? '对方'}的非卖品`);
    return;
  }
  const interest = transferInterest(player, clubAppeal());
  if (interest === 'refuse') {
    toast(`${player.name} 无意加盟`);
    return;
  }

  let chat = negotiationChats.get(player.id);
  if (!chat) {
    chat = [
      { side: 'info', text: `${club?.name ?? ''} 对 ${player.name} 的要价是 ${formatMoney(price)}。` },
      {
        side: 'info',
        text: `你的预算 ${formatMoney(state.budget)}，工资空间 ${formatMoney(Math.max(0, wageBudget() - wageBill()))}。`,
      },
    ];
    if (interest === 'hesitant') {
      chat.push({ side: 'club', text: `球员本人希望拿到 ${formatMoney(demandedWage(player, interest))} 的年薪。` });
    }
    negotiationChats.set(player.id, chat);
  }

  const overlay = h('div', { class: 'modal-backdrop' });
  const modal = h('div', { class: 'modal' });
  const body = h('div', { class: 'modal-chat' });
  const footer = h('div', { class: 'modal-foot' });

  const close = (): void => overlay.remove();

  modal.append(
    h('div', { class: 'modal-head' }, [
      h('div', {}, [
        h('div', { class: 'modal-title', text: `谈判 · ${player.name}` }),
        h('div', {
          class: 'muted small',
          text: `${club?.name ?? ''} · ${player.position} ${Math.round(player.overall)} · 标价 ${formatMoney(price)}`,
        }),
      ]),
      h('button', { class: 'modal-close', text: '×', on: { click: close } }),
    ]),
    body,
    footer,
  );
  overlay.append(modal);
  overlay.addEventListener('click', (event) => {
    if (event.target === overlay) close();
  });

  const renderChat = (): void => {
    body.replaceChildren();
    for (const line of chat!) {
      body.append(h('div', { class: `chat-line ${line.side}` }, [h('span', { text: line.text })]));
    }
    body.scrollTop = body.scrollHeight;
  };

  const input = h('input', { class: 'offer-input' }) as HTMLInputElement;
  input.type = 'number';
  input.min = '0';
  input.step = '1';
  input.value = String(Math.max(1, Math.ceil(price * 0.9)));

  const send = h('button', { class: 'btn btn-primary', text: '报价' });
  const acceptBtn = h('button', { class: 'btn', text: '接受还价' });
  const leaveBtn = h('button', { class: 'btn btn-ghost', text: '离开' });

  const quick = h('div', { class: 'quick-offers' });
  for (const ratio of [1, 0.95, 0.9, 0.8]) {
    quick.append(
      h('button', {
        class: 'quick-btn',
        text: ratio === 1 ? '按要价' : `要价 ${Math.round(ratio * 100)}%`,
        on: {
          click: () => {
            input.value = String(Math.max(1, Math.ceil(price * ratio)));
          },
        },
      }),
    );
  }

  const refreshButtons = (): void => {
    const neg = state?.negotiations[player.id];
    const dead = Boolean(neg?.dead);
    send.disabled = dead;
    input.disabled = dead;
    acceptBtn.disabled = !neg || neg.counter <= 0 || dead;
    acceptBtn.textContent = neg && neg.counter > 0 ? `接受 ${formatMoney(neg.counter)}` : '接受还价';
  };

  send.addEventListener('click', () => {
    if (!state) return;
    const offer = Number(input.value);
    if (!Number.isFinite(offer) || offer <= 0) {
      chat!.push({ side: 'info', text: '请输入一个有效报价。' });
      renderChat();
      return;
    }
    const own = swapSelect.value ? mySquad().find((item) => item.id === swapSelect.value) : undefined;
    const swapValue = own ? Math.round(playerValue(own) * 0.8 * 10) / 10 : 0;
    const totalOffer = Math.round((offer + swapValue) * 10) / 10;
    const outcome = tryOffer(player, totalOffer, Math.max(0, totalOffer - swapValue));
    chat!.push({
      side: 'you',
      text: own
        ? `我出 ${formatMoney(offer)} + ${own.name}（折价 ${formatMoney(swapValue)}）。`
        : `我出 ${formatMoney(offer)}。`,
    });

    if (outcome.status === 'error') {
      chat!.push({ side: 'info', text: outcome.message });
    } else if (outcome.status === 'accept') {
      chat!.push({ side: 'club', text: `成交，${formatMoney(outcome.price)}。合作愉快。` });
      renderChat();
      persist();
      const wage = demandedWage(player, transferInterest(player, clubAppeal()));
      if (own) {
        const cash = Math.max(0, Math.round((outcome.price - swapValue) * 10) / 10);
        if (!state || state.budget < cash) {
          chat!.push({ side: 'info', text: '现金部分不足，先卖人或者降低工资占用。' });
          renderChat();
          return;
        }
        window.setTimeout(() => {
          overlay.remove();
          completeSwap(player, own, cash, wage);
        }, 450);
      } else {
        window.setTimeout(() => {
          overlay.remove();
          completeSign(player, outcome.price, wage, installmentInput.checked);
        }, 450);
      }
      return;
    } else if (outcome.status === 'counter') {
      chat!.push({ side: 'club', text: `这个价不够。至少要 ${formatMoney(outcome.price)}。` });
    } else {
      chat!.push({ side: 'club', text: outcome.message });
    }
    persist();
    renderChat();
    refreshButtons();
  });

  acceptBtn.addEventListener('click', () => {
    if (!state) return;
    const neg = state.negotiations[player.id];
    if (!neg || neg.counter <= 0) return;
    const wage = demandedWage(player, transferInterest(player, clubAppeal()));
    if (state.budget < neg.counter) {
      chat!.push({ side: 'info', text: '转会预算不够，先卖人或等下个窗口。' });
      renderChat();
      return;
    }
    if (wageBill() + wage > wageBudget()) {
      chat!.push({ side: 'info', text: '工资空间不够，先清理薪资。' });
      renderChat();
      return;
    }
    overlay.remove();
    acceptCounter(player);
  });

  leaveBtn.addEventListener('click', close);
  const installmentInput = h('input') as HTMLInputElement;
  installmentInput.type = 'checkbox';
  installmentInput.id = 'installment-opt';
  const installmentLabel = h('label', { class: 'checkbox-row' }, [
    installmentInput,
    h('span', { text: '分期付款（首付 1/3，剩余分 2 年，仅限 15M 以上）' }),
  ]);
  installmentLabel.htmlFor = 'installment-opt';

  const swapSelect = h('select', { class: 'analyst-target' }) as HTMLSelectElement;
  const noSwap = h('option', { text: '不加入球员交换' }) as HTMLOptionElement;
  noSwap.value = '';
  swapSelect.append(noSwap);
  for (const own of [...mySquad()].sort((a, b) => playerValue(a) - playerValue(b))) {
    if (own.id === player.id) continue;
    const option = h('option', {
      text: `${own.name}（${own.position} ${Math.round(own.overall)} · 折价 ${formatMoney(playerValue(own) * 0.8)}）`,
    }) as HTMLOptionElement;
    option.value = own.id;
    swapSelect.append(option);
  }

  footer.append(input, send, acceptBtn, leaveBtn, quick, swapSelect, installmentLabel);

  renderChat();
  refreshButtons();
  document.body.append(overlay);
  window.setTimeout(() => input.focus(), 30);
}

/** 青训营：每年出 3 名 16–19 岁小将，可以免费提拔进一线队 */
function generateYouth(team: Team): Player[] {
  const seeds = generateSquad({ ...team, strength: 55 });
  const rand = seededRandom(`youth:${state?.seed}:${state?.season}:${team.id}`);
  const positions: Player['position'][] = ['GK', 'CB', 'CM', 'ST'];
  const usedNames = new Set<string>();
  const players: Player[] = [];

  for (let i = 0; i < 3; i++) {
    let seed = seeds[Math.floor(rand() * seeds.length)];
    let guard = 0;
    while (usedNames.has(seed[0]) && guard++ < 30) {
      seed = seeds[Math.floor(rand() * seeds.length)];
    }
    usedNames.add(seed[0]);

    const position = positions[i % positions.length];
    const age = 16 + Math.floor(rand() * 4);
    const youthLevel = state?.facilities.youth ?? 1;
    const base = 46 + rand() * 10 + (youthLevel - 1) * 2;
    const attributes = {} as Player['attributes'];
    for (const key of ATTRIBUTE_KEYS) {
      const profile = ATTRIBUTE_PROFILE[position][key];
      attributes[key] = Math.round(
        Math.max(30, Math.min(74, base + profile + rand() * 6 - 3)),
      );
    }

    const youthPlayer: Player = {
      id: `youth:${team.id}:${state?.season ?? 1}:${i}`,
      name: seed[0],
      position,
      age,
      teamId: team.id,
      attributes,
      overall: Math.round(weightedOverall(position, attributes)),
    };
    const potential = Math.min(
      95,
      Math.round(youthPlayer.overall + 14 + rand() * 16 + (youthLevel - 1) * 2),
    );
    if (state) state.potential[youthPlayer.id] = potential;
    players.push(youthPlayer);
  }

  return players;
}

function promoteYouth(player: Player): void {
  if (!state) return;
  if (mySquad().length >= 26) {
    toast('阵容已满（26 人）');
    return;
  }
  const wage = playerWage(player);
  if (wageBill() + wage > wageBudget()) {
    toast('工资空间不足');
    return;
  }
  state.youth = state.youth.filter((item) => item.id !== player.id);
  state.transfersIn.push({ ...player, teamId: state.teamId });
  state.contracts[player.id] = state.season + 3;
  state.transferLog.unshift({
    season: state.season,
    round: state.round,
    incoming: true,
    player: player.name,
    club: '青训营',
    fee: 0,
  });
  unlockAchievement('youth');
  rebuildWorld();
  persist();
  toast(`提拔 ${player.name} 进入一线队`);
  renderHub('transfers');
}

function renderYouthSection(panel: HTMLElement): void {
  if (!state || state.youth.length === 0) return;
  const box = h('div', { class: 'contract-box' }, [
    h('div', { class: 'card-title', text: '青训营' }),
    h('div', { class: 'muted small', text: '每年 3 名小将，免费提拔；名额有限，先到先得。' }),
  ]);
  for (const player of state.youth) {
    box.append(
      h('div', { class: 'contract-row' }, [
        h('span', { class: 'contract-name', text: player.name }),
        h('span', {
          class: 'muted small',
          text: `${player.position} · ${player.age} 岁 · 能力 ${Math.round(player.overall)} · 潜力 ${state.potential[player.id] ?? '—'}`,
        }),
        h('span', { class: 'contract-fee', text: `年薪 ${formatMoney(playerWage(player))}` }),
        h('button', {
          class: 'btn btn-sm',
          text: '提拔',
          on: { click: () => promoteYouth(player) },
        }),
      ]),
    );
  }
  panel.append(box);
}

/** 租借：24 岁以下、能力 82 以下，付 15% 身价租借费，赛季末自动归队 */
function completeLoan(player: Player): void {
  if (!state) return;
  if (!transferWindowOpen()) {
    toast('转会窗已关闭');
    return;
  }
  if (mySquad().length >= 26) {
    toast('阵容已满（26 人）');
    return;
  }
  if (player.age > 24 || player.overall > 82) {
    toast('对方只愿意出售，不出租');
    return;
  }
  const team = teamById.get(state.teamId);
  const interest = transferInterest(player, clubAppeal());
  if (interest === 'refuse') {
    toast(`${player.name} 无意加盟`);
    return;
  }
  const { blocked } = askingFor(player);
  if (blocked) {
    toast(`${player.name} 是${teamById.get(player.teamId)?.short ?? '对方'}的非卖品`);
    return;
  }
  const wage = playerWage(player);
  if (wageBill() + wage > wageBudget()) {
    toast('工资空间不足');
    return;
  }
  const fee = Math.round(playerValue(player) * 0.15 * 10) / 10;
  if (state.budget < fee) {
    toast(`租借费需要 ${formatMoney(fee)}`);
    return;
  }
  const seller = teamById.get(player.teamId);
  state.budget = Math.round((state.budget - fee) * 10) / 10;
  state.transfersIn.push({ ...player, teamId: state.teamId });
  state.loans.push({
    playerId: player.id,
    name: player.name,
    parentId: player.teamId,
    untilSeason: state.season,
  });
  state.transferLog.unshift({
    season: state.season,
    round: state.round,
    incoming: true,
    player: player.name,
    club: `${seller?.short ?? '原俱乐部'}（租借）`,
    fee,
  });
  state.transferLog = state.transferLog.slice(0, 30);
  rebuildWorld();
  persist();
  toast(`租借签下 ${player.name}，租借费 ${formatMoney(fee)}，赛季末归队`);
  renderHub('transfers');
}

/** 解约金：约 38% 的球员有，价格约为身价的 1.55 倍 */
function releaseClauseFor(player: Player): number | null {
  const hash = [...player.id].reduce((value, char) => (value * 31 + char.charCodeAt(0)) % 1009, 11);
  if (hash % 100 >= 38) return null;
  return Math.round(playerValue(player) * 1.55 * 10) / 10;
}

/** 直接支付解约金，跳过砍价 */
function payReleaseClause(player: Player): void {
  if (!state) return;
  if (!transferWindowOpen()) {
    toast('转会窗已关闭');
    return;
  }
  if (mySquad().length >= 26) {
    toast('阵容已满（26 人）');
    return;
  }
  const clause = releaseClauseFor(player);
  if (clause === null) {
    toast('这名球员没有解约金条款');
    return;
  }
  const team = teamById.get(state.teamId);
  const interest = transferInterest(player, clubAppeal());
  if (interest === 'refuse') {
    toast(`${player.name} 无意加盟`);
    return;
  }
  const wage = demandedWage(player, interest);
  if (wageBill() + wage > wageBudget()) {
    toast('工资空间不足');
    return;
  }
  if (state.budget < clause) {
    toast(`预算不足，解约金需要 ${formatMoney(clause)}`);
    return;
  }
  completeSign(player, clause, wage);
  toast(`已支付 ${formatMoney(clause)} 解约金签下 ${player.name}`);
}

/** 球员交换：送出自家球员 + 现金，完成目标球员签约 */
function completeSwap(target: Player, own: Player, cash: number, wage: number): void {
  if (!state) return;
  const seller = teamById.get(target.teamId);
  if (!seller) return;
  const index = state.transfersIn.findIndex((item) => item.id === own.id);
  if (index >= 0) state.transfersIn.splice(index, 1);
  else state.transfersOut.push(own.id);
  (state.worldAdditions[seller.id] ??= []).push({ ...own, teamId: seller.id });
  state.transferLog.unshift({
    season: state.season,
    round: state.round,
    incoming: false,
    player: own.name,
    club: seller.short,
    fee: 0,
  });
  if (state.lineup) state.lineup = null;
  rebuildWorld();
  completeSign(target, Math.max(0, Math.round(cash * 10) / 10), wage);
}

function renderTransfersTab(panel: HTMLElement): void {
  if (!state) return;
  const open = transferWindowOpen();
  const team = teamById.get(state.teamId);
  const squad = mySquad();
  const bill = wageBill();
  const cap = wageBudget();

  panel.append(
    h('div', {
      class: 'card-title',
      text: `转会市场 · 预算 ${formatMoney(state.budget)} · 工资 ${formatMoney(bill)} / ${formatMoney(cap)} · 阵容 ${squad.length} / 26 人`,
    }),
  );

  if (state.transferLog.length > 0) {
    const log = h('div', { class: 'transfer-log' }, [
      h('div', { class: 'card-title', text: '最近转会' }),
    ]);
    for (const entry of state.transferLog.slice(0, 8)) {
      log.append(
        h('div', { class: 'transfer-log-row' }, [
          h('span', {
            class: `trade-badge ${entry.incoming ? 'in' : 'out'}`,
            text: entry.incoming ? '转入' : '转出',
          }),
          h('span', { class: 'trade-player', text: entry.player }),
          h('span', {
            class: 'muted small',
            text: entry.incoming ? `来自 ${entry.club}` : `加盟 ${entry.club}`,
          }),
          h('span', { class: 'trade-fee', text: formatMoney(entry.fee) }),
        ]),
      );
    }
    panel.append(log);
  }

  renderContractSections(panel);
  renderYouthSection(panel);

  if (!open) {
    panel.append(
      h('div', {
        class: 'muted',
        text: '转会窗已关闭。开放时间：赛季前 3 轮、第 19–21 轮。',
      }),
    );
  } else {
    panel.append(
      h('div', {
        class: 'muted small',
        text: '报价达到要价 90% 时对方会还价；核心球员加价，豪门头号球星不卖；球员是否愿意来取决于你的球队强度。',
      }),
    );

    // 筛选
    const filters: { key: typeof transferFilter; label: string }[] = [
      { key: 'affordable', label: '买得起' },
      { key: 'willing', label: '愿意来' },
      { key: 'all', label: '全部' },
    ];
    const filterBar = h('div', { class: 'segmented', style: { margin: '4px 0 12px' } });
    for (const item of filters) {
      filterBar.append(
        h('button', {
          class: `seg-btn${transferFilter === item.key ? ' active' : ''}`,
          text: item.label,
          on: {
            click: () => {
              transferFilter = item.key;
              renderHub('transfers');
            },
          },
        }),
      );
    }
    panel.append(filterBar);

    const budget = state.budget;
    const visible = marketList()
      .filter((player) => {
        const info = askingFor(player);
        if (info.blocked) return transferFilter === 'all';
        const interest = transferInterest(player, clubAppeal());
        if (transferFilter === 'affordable') return info.price <= budget && interest !== 'refuse';
        if (transferFilter === 'willing') return interest !== 'refuse';
        return true;
      })
      .slice(0, 60);

    if (visible.length === 0) {
      panel.append(
        h('div', {
          class: 'muted',
          text: '没有符合条件的球员。可以切到「全部」看看，或者先卖人换预算、等下个转会窗。',
        }),
      );
    } else {
      const table = h('table');
    const tbody = h('tbody');
    for (const player of visible) {
      const interest = transferInterest(player, clubAppeal());
      const { price, blocked } = askingFor(player);
      const wage = demandedWage(player, interest);
      const club = teamById.get(player.teamId)?.short ?? '';

      const interestText = blocked
        ? '非卖品'
        : interest === 'refuse'
          ? '不愿加盟'
          : interest === 'hesitant'
            ? '要求加薪'
            : '愿意';
      const interestClass = blocked || interest === 'refuse' ? 'bad' : interest === 'hesitant' ? 'warn' : 'good';

      const input = h('input', { class: 'offer-input' }) as HTMLInputElement;
      input.type = 'number';
      input.min = '0';
      input.step = '1';
      input.value = String(Math.max(1, Math.ceil(price * 0.9)));
      input.disabled = blocked || interest === 'refuse';

      const btn = h('button', { class: 'btn btn-sm', text: '谈判' }) as HTMLButtonElement;
      btn.disabled = blocked || interest === 'refuse';
      btn.addEventListener('click', () => openNegotiation(player));

      const loanBtn = h('button', { class: 'btn btn-sm', text: '租借' }) as HTMLButtonElement;
      loanBtn.disabled = blocked || interest === 'refuse' || player.age > 24 || player.overall > 82;
      loanBtn.addEventListener('click', () => completeLoan(player));

      const clause = releaseClauseFor(player);
      const clauseBtn = h('button', {
        class: 'btn btn-sm',
        text: clause === null ? '无解约金' : '解约金',
      }) as HTMLButtonElement;
      clauseBtn.disabled = clause === null || interest === 'refuse' || (clause ?? 0) > state.budget;
      clauseBtn.addEventListener('click', () => payReleaseClause(player));

      const neg = state.negotiations[player.id];
      const dealCell = h('td');
      if (neg && neg.dead) {
        dealCell.append(h('span', { class: 'interest bad', text: '谈崩' }));
      } else if (neg && neg.counter > 0) {
        dealCell.append(
          h('button', {
            class: 'btn btn-sm btn-primary',
            text: `接受 ${formatMoney(neg.counter)}`,
            on: { click: () => acceptCounter(player) },
          }),
        );
      } else {
        dealCell.append(h('span', { class: 'muted small', text: '—' }));
      }

      const tr = h('tr');
      tr.append(
        h('td', { text: player.name }),
        h('td', { text: player.position }),
        h('td', { text: String(Math.round(player.overall)) }),
        h('td', { text: String(player.age) }),
        h('td', { text: club }),
        h('td', { text: formatMoney(wage) }),
        h('td', { text: formatMoney(price) }),
        h('td', {}, [h('span', { class: `interest ${interestClass}`, text: interestText })]),
        h('td', {}, [input]),
        h('td', {}, [h('div', { style: { display: 'flex', gap: '4px' } }, [btn, loanBtn, clauseBtn])]),
        dealCell,
      );
      tbody.append(tr);
    }
    table.append(
      h('thead', {}, [
        h('tr', {}, [
          h('th', { text: '球员' }),
          h('th', { text: '位置' }),
          h('th', { text: '能力' }),
          h('th', { text: '年龄' }),
          h('th', { text: '所属' }),
          h('th', { text: '年薪' }),
          h('th', { text: '要价' }),
          h('th', { text: '意愿' }),
          h('th', { text: '报价' }),
          h('th', { text: '' }),
          h('th', { text: '还价' }),
        ]),
      ]),
      tbody,
    );
      panel.append(h('div', { class: 'table-wrap' }, [table]));
    }
  }

  panel.append(h('div', { class: 'card-title', text: '出售球员' }));
  const sellTable = h('table');
  const sellBody = h('tbody');
  const sorted = [...squad].sort((a, b) => playerValue(b) - playerValue(a));
  for (const player of sorted) {
    const price = sellingPrice(player);
    const wage = playerWage(player);
    const sellBtn = h('button', {
      class: 'btn btn-sm btn-ghost',
      text: '出售',
      on: { click: () => sellPlayer(player) },
    }) as HTMLButtonElement;
    sellBtn.disabled = squad.length <= 16;
    const tr = h('tr');
    tr.append(
      h('td', { text: player.name }),
      h('td', { text: player.position }),
      h('td', { text: String(Math.round(player.overall)) }),
      h('td', { text: `${player.age} 岁` }),
      h('td', { text: formatMoney(wage) }),
      h('td', { text: formatMoney(price) }),
      h('td', {}, [sellBtn]),
    );
    sellBody.append(tr);
  }
  sellTable.append(
    h('thead', {}, [
      h('tr', {}, [
        h('th', { text: '球员' }),
        h('th', { text: '位置' }),
        h('th', { text: '能力' }),
        h('th', { text: '年龄' }),
        h('th', { text: '年薪' }),
        h('th', { text: '可卖' }),
        h('th', { text: '' }),
      ]),
    ]),
    sellBody,
  );
  panel.append(h('div', { class: 'table-wrap' }, [sellTable]));
}

/* ------------------------------------------------------------------ */
/* 针对性备战                                                          */
/* ------------------------------------------------------------------ */

function xiOf(teamId: string): Player[] {
  const squad = squadById.get(teamId) ?? [];
  return pickBestXI(squad, FORMATIONS['4-3-3'].slots);
}

/** 对手最真实的两个弱点（按阵容属性算，确定性） */
function opponentWeaknesses(teamId: string): string[] {
  return weaknessesFromXI(xiOf(teamId));
}

/** 球探报告：两条，各 70% 为真 */
function scoutReport(opponentId: string, accuracy = 0.7, count = 2): { id: string; real: boolean }[] {
  if (!state) return [];
  const rand = seededRandom(`scout:${state.seed}:${state.season}:${state.round}:${opponentId}`);
  return buildScoutReport(rand, opponentWeaknesses(opponentId), accuracy, count);
}

/** AI 反制：最近 3 场里被你用过至少 2 次的弱点，会被对手重点照顾 */
function counteredWeaknesses(opponentId: string): string[] {
  if (!state) return [];
  const recent = state.planHistory.slice(-3);
  const counts = new Map<string, number>();
  for (const entry of recent) {
    for (const pick of entry.picks) counts.set(pick, (counts.get(pick) ?? 0) + 1);
  }
  const countered = [...counts.entries()].filter(([, count]) => count >= 2).map(([id]) => id);
  if (countered.length === 0) return [];

  // 对手是否真的做了调整：按队名+轮次确定性判定，约 70% 会针对
  const rand = seededRandom(`counter:${opponentId}:${state.round}`);
  if (params.get('counter') === '1') return countered;
  if (rand() > 0.7) return [];
  return countered;
}

/** 根据本轮的针对指令生成加成（只算真正命中弱点的指令） */
function userBoosts(homeId: string, awayId: string): { home?: MatchBoosts; away?: MatchBoosts } {
  if (!state || !state.plan || state.plan.round !== state.round) return {};
  const picks = state.plan.picks;
  if (picks.length === 0) return {};

  const userIsHome = homeId === state.teamId;
  const opponentId = userIsHome ? awayId : homeId;
  const countered = new Set(counteredWeaknesses(opponentId));
  const effectivePicks = picks.filter((pick) => !countered.has(pick));
  if (effectivePicks.length === 0) return {};

  const boosts = boostsFromPicks(effectivePicks, opponentWeaknesses(opponentId));

  // 盲信错误情报：进攻组织被带偏，防守也更容易被打穿
  if (state.plan.trusted && state.plan.wrong) {
    boosts.chance = (boosts.chance ?? 1) * 0.94;
    boosts.defenseXg = (boosts.defenseXg ?? 1) * 1.06;
  }

  return Object.keys(boosts).length === 0 ? {} : userIsHome ? { home: boosts } : { away: boosts };
}

/** 根据分析师的等级生成一份可能出错的赛前预测 */
interface ScoutPrediction {
  lineup: Player[];
  formation: string;
  style: string;
  picks: string[];
  wrongLineup: boolean;
  wrongStyle: boolean;
  wrongPlan: boolean;
  accuracy: number;
}

function scoutPrediction(opponentId: string, analyst?: (typeof ANALYSTS)[number]): ScoutPrediction {
  const squad = squadById.get(opponentId) ?? [];
  const tactics = tacticsOf(opponentId);
  const xi = pickBestXI(squad, FORMATIONS[tactics.formation].slots);
  const accuracy = analyst
    ? Math.min(
        0.97,
        0.7 +
          analyst.skill * 0.08 +
          (() => {
            const rep = state!.analystRep[analyst.id];
            if (!rep || rep.correct + rep.wrong < 2) return 0;
            return ((rep.correct - rep.wrong) / (rep.correct + rep.wrong)) * 0.04;
          })(),
      )
    : 0.7;
  const rand = seededRandom(`prediction:${state!.seed}:${state!.season}:${state!.round}:${opponentId}`);
  const forceBad = params.get('badintel') === '1';
  const wrongLineup = forceBad || rand() > accuracy;
  const wrongStyle = forceBad || rand() > accuracy;
  const wrongPlan = forceBad || rand() > accuracy;

  let lineup = xi;
  if (wrongLineup) {
    const bench = squad.filter((player) => !xi.some((starter) => starter.id === player.id));
    lineup = [...xi];
    for (let i = 0; i < 3 && bench.length > 0; i++) {
      const pool = bench.filter((player) => !lineup.some((item) => item.id === player.id));
      if (pool.length === 0) break;
      const slot = Math.floor(rand() * lineup.length);
      lineup[slot] = pool[Math.floor(rand() * pool.length)];
    }
  }

  const actualStyle = styleOf(tactics);
  const styles = ['高位逼抢', '稳守反击', '两翼齐飞', '长传冲吊', '控球渗透', '均衡推进'];
  const style = wrongStyle ? styles[Math.floor(rand() * styles.length)] : actualStyle;

  const real = weaknessesFromXI(xi);
  const picks = wrongPlan
    ? INSTRUCTION_OPTIONS.map((option) => option.id)
        .filter((id) => !real.includes(id))
        .sort(() => rand() - 0.5)
        .slice(0, 2)
    : real.slice(0, 2);

  return {
    lineup,
    formation: tactics.formation,
    style,
    picks,
    wrongLineup,
    wrongStyle,
    wrongPlan,
    accuracy,
  };
}

function renderPrepTab(panel: HTMLElement): void {
  if (!state) return;
  const fixture = scheduleOf(state.leagueId)[state.round]?.find(
    (pair) => pair[0] === state!.teamId || pair[1] === state!.teamId,
  );
  if (!fixture) {
    panel.append(h('div', { class: 'muted', text: '本赛季已经结束。' }));
    return;
  }

  const opponentId = fixture[0] === state.teamId ? fixture[1] : fixture[0];
  const opponent = teamById.get(opponentId);
  const mission = state.scoutMissions.find(
    (item) => item.round === state.round && item.opponentId === opponentId,
  );
  const analyst = mission ? ANALYSTS.find((item) => item.id === mission.analystId) : undefined;
  const accuracy = analyst
    ? Math.min(
        0.97,
        0.7 +
          analyst.skill * 0.08 +
          (() => {
            const rep = state!.analystRep[analyst.id];
            if (!rep || rep.correct + rep.wrong < 2) return 0;
            return ((rep.correct - rep.wrong) / (rep.correct + rep.wrong)) * 0.04;
          })(),
      )
    : 0.7;
  const picks = state.plan && state.plan.round === state.round ? state.plan.picks : [];

  panel.append(
    h('div', { class: 'card-title', text: `第 ${state.round + 1} 轮 · 对手 ${opponent?.name ?? ''}` }),
  );
  panel.append(
    h('div', {
      class: 'muted small',
      text: analyst
        ? `情报来源：分析师 ${analyst.name} · 准确率约 ${Math.round(accuracy * 100)}%`
        : '没有提前派分析师，只能拿到默认球探的弱点提示（约 70%）。',
    }),
  );

  const countered = counteredWeaknesses(opponentId);
  const conditions = conditionsFor(fixture[0], fixture[1]);
  panel.append(
    h('div', {
      class: 'muted small',
      text: `本场条件：天气 ${WEATHER_LABELS[conditions.weather]} · 裁判 ${REFEREE_LABELS[conditions.referee]}${
        conditions.weather === 'rain'
          ? '（传中效率下降）'
          : conditions.weather === 'wind'
            ? '（远射更难）'
            : ''
      }`,
    }),
  );
  if (countered.length > 0) {
    panel.append(
      h('div', {
        class: 'warn-text',
        text: `对手已经研究你的习惯：${countered
          .map((id) => INSTRUCTION_OPTIONS.find((option) => option.id === id)?.label ?? id)
          .join('、')} 会被重点照顾，本场不再生效。`,
      }),
    );
  }

  if (mission && analyst) {
    const prediction = scoutPrediction(opponentId, analyst);
    const box = h('div', { class: 'report-box' }, [
      h('div', { class: 'card-title', text: '赛前分析报告' }),
      h('div', {
        class: 'muted small',
        text: `预测阵型 ${prediction.formation} · 主要打法 ${prediction.style}`,
      }),
      h('div', { class: 'muted small', text: '预测首发' }),
    ]);

    const lineupRow = h('div', { class: 'pred-lineup' });
    for (const player of prediction.lineup) {
      lineupRow.append(h('span', { class: 'pred-player', text: `${player.position} ${player.name}` }));
    }
    box.append(lineupRow);

    const planText = prediction.picks
      .map((id) => INSTRUCTION_OPTIONS.find((option) => option.id === id)?.label ?? id)
      .join('、');
    box.append(h('div', { class: 'pred-plan', text: `建议方案：${planText}` }));
    box.append(
      h('div', {
        class: 'warn-text',
        text: '分析师也会判断错。完全相信报告、盲目照做，可能正好踩进对手的圈套。',
      }),
    );

    const adopted =
      state.plan?.trusted && state.plan.round === state.round && state.plan.picks.length > 0;
    box.append(
      h('button', {
        class: 'btn btn-primary adopt-plan-btn',
        text: adopted ? '已采用分析师的方案' : '采用分析师的方案',
        on: {
          click: () => {
            if (!state) return;
            state.plan = {
              round: state.round,
              picks: prediction.picks,
              trusted: true,
              wrong: prediction.wrongLineup || prediction.wrongStyle || prediction.wrongPlan,
              predictedIds: prediction.lineup.map((player) => player.id),
              predictedStyle: prediction.style,
              analystId: analyst.id,
            };
            persist();
            toast('已采用分析师方案，风险自负');
            renderHub('prep');
          },
        },
      }),
    );
    panel.append(box);
  } else {
    const report = scoutReport(opponentId, accuracy, 2);
    const reportBox = h('div', { class: 'report-box' }, [
      h('div', { class: 'card-title', text: '球探报告' }),
    ]);
    for (const item of report) {
      reportBox.append(
        h('div', { class: 'report-item', text: `• ${WEAKNESS_LABELS[item.id] ?? item.id}` }),
      );
    }
    panel.append(reportBox);
  }

  // 分析师：周薪制，提前派出，最早下一轮生效
  panel.append(h('div', { class: 'card-title', text: '情报分析师' }));
  const payroll = state.analysts.reduce(
    (sum, id) => sum + (ANALYSTS.find((item) => item.id === id)?.wage ?? 0),
    0,
  );
  panel.append(
    h('div', {
      class: 'muted small',
      text: `周薪制：每轮结束自动扣工资。当前分析组周薪 ${formatMoney(payroll)}，需要提前派出，最早下一轮生效。`,
    }),
  );

  const leagueSchedule = scheduleOf(state.leagueId);
  const upcoming: { round: number; opponentId: string }[] = [];
  for (let round = state.round + 1; round < leagueSchedule.length && upcoming.length < 5; round++) {
    const nextFixture = leagueSchedule[round]?.find(
      (pair) => pair[0] === state.teamId || pair[1] === state.teamId,
    );
    if (!nextFixture) continue;
    upcoming.push({
      round,
      opponentId: nextFixture[0] === state.teamId ? nextFixture[1] : nextFixture[0],
    });
  }

  for (const person of ANALYSTS) {
    const hired = state.analysts.includes(person.id);
    const busy = state.scoutMissions.find(
      (item) => item.analystId === person.id && item.round >= state.round,
    );
    const row = h('div', { class: 'analyst-row' }, [
      h('div', { class: 'analyst-name', text: `分析师 · ${person.name}` }),
      h('span', { class: `analyst-level lv${person.skill}`, text: `Lv.${person.skill}` }),
      h('span', { class: 'muted small', text: `周薪 ${formatMoney(person.wage)}` }),
    ]);

    const rep = state.analystRep[person.id];
    if (rep && rep.correct + rep.wrong > 0) {
      row.append(h('span', { class: 'muted small', text: `战绩 ${rep.correct} 中 / ${rep.wrong} 误` }));
    }

    if (!hired) {
      row.append(
        h('button', {
          class: 'btn btn-sm',
          text: '雇佣',
          on: {
            click: () => {
              if (!state) return;
              state.analysts.push(person.id);
              persist();
              toast(`已雇佣分析师 ${person.name}，周薪 ${formatMoney(person.wage)}`);
              renderHub('prep');
            },
          },
        }),
      );
    } else if (busy) {
      const target = scheduleOf(state.leagueId)[busy.round]?.find(
        (pair) => pair[0] === state.teamId || pair[1] === state.teamId,
      );
      const targetOpponent = target
        ? teamById.get(target[0] === state.teamId ? target[1] : target[0])?.short
        : '';
      row.append(
        h('span', { class: 'analyst-status busy', text: `已派往第 ${busy.round + 1} 轮 vs ${targetOpponent}` }),
      );
    } else if (upcoming.length === 0) {
      row.append(h('span', { class: 'analyst-status', text: '没有可派赛程' }));
    } else {
      const select = h('select', { class: 'analyst-target' }) as HTMLSelectElement;
      for (const option of upcoming) {
        const opponent = teamById.get(option.opponentId);
        const opt = h('option', {
          text: `第 ${option.round + 1} 轮 vs ${opponent?.short ?? ''}`,
        }) as HTMLOptionElement;
        opt.value = String(option.round);
        select.append(opt);
      }
      const dispatch = h('button', { class: 'btn btn-sm', text: '派出' }) as HTMLButtonElement;
      dispatch.addEventListener('click', () => {
        if (!state) return;
        const round = Number(select.value);
        const targetFixture = leagueSchedule[round]?.find(
          (pair) => pair[0] === state.teamId || pair[1] === state.teamId,
        );
        if (!targetFixture) return;
        const targetOpponentId =
          targetFixture[0] === state.teamId ? targetFixture[1] : targetFixture[0];
        state.scoutMissions.push({ analystId: person.id, round, opponentId: targetOpponentId });
        persist();
        toast(`${person.name} 已出发，第 ${round + 1} 轮前提交报告`);
        renderHub('prep');
      });
      row.append(select, dispatch);
    }

    if (hired) {
      row.append(
        h('button', {
          class: 'btn btn-sm btn-ghost',
          text: '解雇',
          on: {
            click: () => {
              if (!state) return;
              state.analysts = state.analysts.filter((id) => id !== person.id);
              state.scoutMissions = state.scoutMissions.filter(
                (mission) => mission.analystId !== person.id,
              );
              persist();
              toast(`已解雇分析师 ${person.name}`);
              renderHub('prep');
            },
          },
        }),
      );
    }

    panel.append(row);
  }

  panel.append(h('div', { class: 'card-title', text: `针对指令（最多 2 条，已选 ${picks.length}）` }));
  const grid = h('div', { class: 'segmented', style: { flexWrap: 'wrap' } });
  const chosen = new Set(picks);
  for (const option of INSTRUCTION_OPTIONS) {
    const isCountered = countered.includes(option.id);
    const btn = h('button', {
      class: `seg-btn${chosen.has(option.id) ? ' active' : ''}${isCountered ? ' countered' : ''}`,
      text: option.label,
    });
    btn.addEventListener('click', () => {
      if (!state) return;
      if (isCountered) {
        toast('这条指令本场被对手针对，不会生效');
        return;
      }
      const current = new Set(state.plan && state.plan.round === state.round ? state.plan.picks : []);
      if (current.has(option.id)) {
        current.delete(option.id);
      } else if (current.size >= 2) {
        toast('最多选 2 条');
        return;
      } else {
        current.add(option.id);
      }
      state.plan = { round: state.round, picks: [...current] };
      persist();
      renderHub('prep');
    });
    grid.append(btn);
  }
  panel.append(grid);

  panel.append(
    h('div', {
      class: 'muted small',
      style: { marginTop: '10px' },
      text:
        picks.length === 0
          ? '没有针对指令，比赛按常规打。'
          : `本场指令：${picks
              .map((id) => INSTRUCTION_OPTIONS.find((option) => option.id === id)?.label ?? id)
              .join('、')}`,
    }),
  );

  if (params.get('adopt') === '1') {
    window.setTimeout(() => {
      (document.querySelector('.adopt-plan-btn') as HTMLButtonElement | null)?.click();
    }, 100);
  }
}

/** 本赛季进度汇总（任务进度用） */
function seasonSummary(): SeasonSummary {
  const summary: SeasonSummary = { scored: 0, conceded: 0, wins: 0, cleanSheets: 0, rivalPoints: 0 };
  if (!state) return summary;
  const rivalId = state.missions.find((mission) => mission.id === 'rival')?.rivalId;

  for (const match of state.results) {
    const isHome = match.homeId === state.teamId;
    const isAway = match.awayId === state.teamId;
    // results 里存了整轮 10 场，只统计自己的比赛
    if (!isHome && !isAway) continue;
    const scored = isHome ? match.homeGoals : match.awayGoals;
    const conceded = isHome ? match.awayGoals : match.homeGoals;
    summary.scored += scored;
    summary.conceded += conceded;
    if (scored > conceded) summary.wins += 1;
    if (conceded === 0) summary.cleanSheets += 1;
    if (rivalId && (match.homeId === rivalId || match.awayId === rivalId)) {
      summary.rivalPoints += scored > conceded ? 3 : scored === conceded ? 1 : 0;
    }
  }
  return summary;
}

function renderMissionTab(panel: HTMLElement, team: Team): void {
  if (!state) return;
  const summary = seasonSummary();

  panel.append(h('div', { class: 'card-title', text: '董事会任务' }));
  panel.append(
    h('div', { class: 'muted small', text: '赛季末结算：完成的任务会追加转会预算和工资空间。' }),
  );

  for (const mission of state.missions) {
    const rivalName = mission.rivalId ? (teamById.get(mission.rivalId)?.short ?? '') : '';
    const meta = missionLabel(mission, rivalName);
    const progress = missionProgress(mission, summary);
    const pct = Math.min(
      100,
      Math.round((progress.current / Math.max(1, progress.target)) * 100),
    );
    // 失球任务是“越少越好”，颜色按占用预算来
    const color =
      mission.id === 'conceded'
        ? pct < 60
          ? '#22c55e'
          : pct < 85
            ? '#facc15'
            : '#f87171'
        : progress.done
          ? '#22c55e'
          : pct >= 60
            ? '#facc15'
            : '#f87171';

    panel.append(
      h('div', { class: 'mission-row' }, [
        h('div', { class: 'mission-head' }, [
          h('span', { text: meta.title }),
          h('span', {
            class: 'mission-count',
            text: `${progress.current} / ${progress.target}`,
          }),
        ]),
        h('div', { class: 'condition-bar' }, [
          h('i', { style: { width: `${pct}%`, background: color } }),
        ]),
        h('div', { class: 'muted small', text: `${meta.detail} · 奖励 预算 +${mission.rewardBudget}M / 工资 +${mission.rewardWage}M` }),
      ]),
    );
  }

  const finance = h('div', { class: 'card', style: { marginTop: '14px' } }, [
    h('div', { class: 'card-title', text: '董事会与财政' }),
  ]);
  finance.append(
    h('div', { class: 'board-row' }, [
      h('span', { class: 'muted', text: '董事会信心' }),
      h('span', { text: `${state.boardConfidence} / 100${state.boardConfidence <= 30 ? '（危险）' : ''}` }),
    ]),
    h('div', { class: 'board-row' }, [
      h('span', { class: 'muted', text: '球场容量' }),
      h('span', {
        text: `${stadiumCapacity(teamById.get(state.teamId)!).toLocaleString('en-US')} 人`,
      }),
    ]),
    h('div', { class: 'board-row' }, [
      h('span', { class: 'muted', text: '本赛季门票' }),
      h('span', { text: formatMoney(state.finances.gate) }),
    ]),
    h('div', { class: 'board-row' }, [
      h('span', { class: 'muted', text: '上赛季奖金' }),
      h('span', { text: formatMoney(state.finances.prize) }),
    ]),
    h('div', { class: 'board-row' }, [
      h('span', { class: 'muted', text: '赞助收入' }),
      h('span', {
        text: state.sponsor
          ? `${state.sponsor.name} · ${formatMoney(state.finances.sponsor)}`
          : formatMoney(state.finances.sponsor),
      }),
    ]),
    h('div', { class: 'board-row' }, [
      h('span', { class: 'muted', text: '分期支出' }),
      h('span', { text: formatMoney(state.finances.installments) }),
    ]),
    h('div', { class: 'board-row' }, [
      h('span', { class: 'muted', text: '转会预算' }),
      h('span', { text: formatMoney(state.budget) }),
    ]),
    h('div', { class: 'board-row' }, [
      h('span', { class: 'muted', text: '工资占用' }),
      h('span', { text: `${formatMoney(wageBill())} / ${formatMoney(wageBudget())}` }),
    ]),
  );
  panel.append(finance);
}

function renderHistoryTab(panel: HTMLElement): void {
  if (!state) return;

  panel.append(h('div', { class: 'card-title', text: '成就' }));
  const grid = h('div', { class: 'achievement-grid' });
  for (const achievement of ACHIEVEMENTS) {
    const season = state.achievements[achievement.id];
    grid.append(
      h('div', { class: `achievement${season ? ' unlocked' : ''}` }, [
        h('div', { class: 'achievement-name', text: achievement.name }),
        h('div', { class: 'muted small', text: achievement.desc }),
        h('div', {
          class: 'achievement-state',
          text: season ? `第 ${season} 赛季解锁` : '未解锁',
        }),
      ]),
    );
  }
  panel.append(grid);

  panel.append(h('div', { class: 'card-title', text: '队史纪录' }));
  const records = state.records;
  panel.append(
    h('div', { class: 'board-row' }, [
      h('span', { class: 'muted', text: '最大比分' }),
      h('span', {
        text: records.biggestWin
          ? `${records.biggestWin.text}（第 ${records.biggestWin.season} 赛季）`
          : '—',
      }),
    ]),
    h('div', { class: 'board-row' }, [
      h('span', { class: 'muted', text: '最长连胜' }),
      h('span', { text: records.longestStreak > 0 ? `${records.longestStreak} 场` : '—' }),
    ]),
    h('div', { class: 'board-row' }, [
      h('span', { class: 'muted', text: '单赛季最佳射手' }),
      h('span', {
        text: records.topScorer
          ? `${records.topScorer.name} · ${records.topScorer.goals} 球（第 ${records.topScorer.season} 赛季）`
          : '—',
      }),
    ]),
  );

  panel.append(h('div', { class: 'card-title', text: '历届赛季' }));
  if (state.history.length === 0) {
    panel.append(h('div', { class: 'muted small', text: '还没有完成一个完整赛季。' }));
  }
  for (const entry of [...state.history].reverse()) {
    panel.append(
      h('div', { class: 'board-row' }, [
        h('span', { class: 'muted', text: `第 ${entry.season} 赛季` }),
        h('span', {
          text: `第 ${entry.position} 名 · ${entry.points} 分 · 冠军 ${entry.champion}`,
        }),
      ]),
    );
  }

  panel.append(h('div', { class: 'card-title', text: '伤病记录' }));
  if (state.injuryHistory.length === 0) {
    panel.append(h('div', { class: 'muted small', text: '还没有伤病记录。' }));
  }
  for (const injury of state.injuryHistory.slice(0, 12)) {
    panel.append(
      h('div', { class: 'board-row' }, [
        h('span', { text: injury.name }),
        h('span', {
          class: 'muted small',
          text: `${injuryLabel(injury.type)} · ${injury.weeks} 周 · 第 ${injury.season} 赛季第 ${injury.round + 1} 轮`,
        }),
      ]),
    );
  }
}

function renderLineupTab(panel: HTMLElement, team: Team): void {
  if (!state) return;
  const slots = FORMATIONS[state.tactics.formation].slots;
  const squad = squadById.get(team.id) ?? [];
  const pool = squad.filter((player) => !unavailable(player.id));
  const raw =
    state.lineup && state.lineup.length === slots.length
      ? state.lineup
      : pickBestXI(pool, slots).map((player) => player.id);
  const current = raw.some((id) => unavailable(id)) ? pickBestXI(pool, slots).map((player) => player.id) : raw;

  panel.append(h('div', { class: 'card-title', text: `首发 · ${state.tactics.formation}` }));
  panel.append(h('div', { class: 'muted small', text: '在「战术」里换阵型会自动重置为最强阵容。' }));

  const availableGk = pool.filter((player) => player.position === 'GK');
  if (availableGk.length === 0) {
    const hasGk = squad.some((player) => player.position === 'GK');
    panel.append(
      h('div', {
        class: 'misfit-warn',
        text: hasGk
          ? '没有可用门将（门将伤停或停赛中），请等伤员恢复，或签入一名门将。'
          : '队内没有门将，请到转会市场签入一名门将。',
      }),
    );
  }

  const list = h('div', { class: 'lineup-list' });

  slots.forEach((slot, slotIndex) => {
    const select = h('select', { class: 'lineup-select' }) as HTMLSelectElement;
    const options = [...squad].sort(
      (a, b) => b.overall * positionFit(slot, b.position) - a.overall * positionFit(slot, a.position),
    );
    for (const player of options) {
      const fit = positionFit(slot, player.position);
      const suffix = fit < 1 ? ` · 客串有效 ${effectiveOverall(player.overall, slot, player.position)}` : '';
      const hurt = unavailable(player.id);
      const option = h('option', {
        text: `${player.name}（${player.position} ${Math.round(player.overall)}${suffix} · 体能 ${state!.condition[player.id] ?? 100}${hurt ? ' · 伤停' : ''}）`,
      }) as HTMLOptionElement;
      option.value = player.id;
      option.disabled = hurt;
      select.append(option);
    }
    select.value = current[slotIndex] ?? options[0]?.id ?? '';
    select.addEventListener('change', () => {
      if (!state) return;
      const next = [...current];
      const duplicateIndex = next.findIndex((id, index) => id === select.value && index !== slotIndex);
      if (duplicateIndex >= 0) next[duplicateIndex] = next[slotIndex];
      next[slotIndex] = select.value;
      state.lineup = next;
      persist();
      renderHub('lineup');
    });

    const selectedId = current[slotIndex] ?? options[0]?.id ?? '';
    const selectedPlayer = options.find((player) => player.id === selectedId);
    const selectedFit = selectedPlayer ? positionFit(slot, selectedPlayer.position) : 1;

    list.append(
      h('div', { class: 'lineup-row' }, [
        h('div', { class: 'lineup-slot', text: `${POSITION_LABELS[slot]} · ${slot}` }),
        select,
        h('div', {
          class: `fit-tag${selectedFit < 1 ? ' warn' : ''}`,
          text:
            selectedPlayer && selectedFit < 1
              ? `客串 · 有效 ${effectiveOverall(selectedPlayer.overall, slot, selectedPlayer.position)}`
              : '',
        }),
      ]),
    );
  });

  panel.append(list);

  const misfitCount = current.filter((id, slotIndex) => {
    const player = pool.find((item) => item.id === id);
    return player && positionFit(slots[slotIndex], player.position) < 1;
  }).length;
  if (misfitCount > 0) {
    panel.append(
      h('div', {
        class: 'misfit-warn',
        text: `有 ${misfitCount} 名首发不在熟悉位置，球队攻防评分会被明显拉低。`,
      }),
    );
  }

  const tired = current.filter((id) => (state.condition[id] ?? 100) < 70).length;
  if (tired > 0) {
    panel.append(
      h('div', {
        class: 'muted small',
        style: { marginTop: '8px', color: '#f59e0b' },
        text: `首发里有 ${tired} 人体能低于 70，连续作战时建议轮换。`,
      }),
    );
  }

  panel.append(
    h('div', { class: 'controls' }, [
      h('button', {
        class: 'btn btn-sm',
        text: '自动选择最强阵容',
        on: {
          click: () => {
            if (!state) return;
            state.lineup = null;
            persist();
            renderHub('lineup');
          },
        },
      }),
      h('button', {
        class: 'btn btn-sm',
        text: '去调整战术',
        on: { click: () => renderHub('tactics') },
      }),
    ]),
  );
}

function renderTacticsTab(panel: HTMLElement, team: Team): void {
  if (!state) return;
  const tactics = state.tactics;

  // 阵型
  const grid = h('div', { class: 'formation-grid' });
  for (const id of FORMATION_IDS) {
    const formation = FORMATIONS[id];
    const active = tactics.formation === id;
    const card = h('div', { class: `formation-card${active ? ' active' : ''}` }, [
      h('div', { class: 'formation-name', text: formation.label }),
      h('div', { class: 'formation-desc', text: formation.description }),
    ]);
    card.addEventListener('click', () => {
      if (!state) return;
      state.tactics.formation = id;
      persist();
      renderHub('tactics');
    });
    grid.append(card);
  }
  panel.append(h('div', { class: 'card-title', text: '阵型' }), grid);

  // 战术风格预设：一键套用一组滑块
  const presets = [
    {
      id: 'press',
      name: '高位逼抢',
      desc: '前场抢回球权，体能消耗大',
      values: { pressing: 80, lineHeight: 75, tempo: 72, width: 55, passing: 'mixed' as const },
    },
    {
      id: 'counter',
      name: '稳守反击',
      desc: '低位防守，拿球后快速直接',
      values: { pressing: 35, lineHeight: 30, tempo: 45, width: 45, passing: 'long' as const },
    },
    {
      id: 'possession',
      name: '控球渗透',
      desc: '短传推进，耐心寻找空当',
      values: { pressing: 60, lineHeight: 55, tempo: 45, width: 60, passing: 'short' as const },
    },
    {
      id: 'wing',
      name: '两翼齐飞',
      desc: '拉开宽度，多打边路传中',
      values: { pressing: 55, lineHeight: 55, tempo: 65, width: 85, passing: 'mixed' as const },
    },
  ];
  const presetGrid = h('div', { class: 'formation-grid' });
  for (const preset of presets) {
    const active =
      tactics.pressing === preset.values.pressing &&
      tactics.lineHeight === preset.values.lineHeight &&
      tactics.tempo === preset.values.tempo &&
      tactics.width === preset.values.width &&
      tactics.passing === preset.values.passing;
    const card = h('div', { class: `formation-card${active ? ' active' : ''}` }, [
      h('div', { class: 'formation-name', text: preset.name }),
      h('div', { class: 'formation-desc', text: preset.desc }),
    ]);
    card.addEventListener('click', () => {
      if (!state) return;
      state.tactics.pressing = preset.values.pressing;
      state.tactics.lineHeight = preset.values.lineHeight;
      state.tactics.tempo = preset.values.tempo;
      state.tactics.width = preset.values.width;
      state.tactics.passing = preset.values.passing;
      persist();
      renderHub('tactics');
    });
    presetGrid.append(card);
  }
  panel.append(h('div', { class: 'card-title', text: '战术风格' }), presetGrid);

  // 滑块
  const sliders = h('div', { class: 'slider-list' });
  const effectRow = h('div', { class: 'effect-grid' });

  const updateEffects = (): void => {
    if (!state) return;
    const mods = tacticalModifiers(state.tactics);
    effectRow.replaceChildren(
      effectCell('进攻', mods.attack),
      effectCell('防守', mods.defense),
      effectCell('控制', mods.control),
      effectCell('机会', mods.chance),
      effectCell('射门质量', mods.xg),
    );
  };

  const sliderKeys = ['pressing', 'lineHeight', 'tempo', 'width'] as const;
  for (const key of sliderKeys) {
    const meta = TACTIC_LABELS[key];
    const valueEl = h('span', { class: 'slider-value', text: String(tactics[key]) });
    const input = h('input', { class: 'slider' }) as HTMLInputElement;
    input.type = 'range';
    input.min = '0';
    input.max = '100';
    input.step = '5';
    input.value = String(tactics[key]);
    input.addEventListener('input', () => {
      if (!state) return;
      state.tactics[key] = Number(input.value);
      valueEl.textContent = input.value;
      updateEffects();
      persist();
    });

    sliders.append(
      h('div', { class: 'slider-row' }, [
        h('div', { class: 'slider-head' }, [h('span', { text: meta.label }), valueEl]),
        input,
        h('div', { class: 'slider-scale' }, [h('span', { text: meta.low }), h('span', { text: meta.high })]),
      ]),
    );
  }

  // 传球风格
  const segmented = h('div', { class: 'segmented' });
  const styles: { key: 'short' | 'mixed' | 'long'; label: string }[] = [
    { key: 'short', label: '短传' },
    { key: 'mixed', label: '混合' },
    { key: 'long', label: '长传' },
  ];
  for (const style of styles) {
    const btn = h('button', {
      class: `seg-btn${tactics.passing === style.key ? ' active' : ''}`,
      text: style.label,
    });
    btn.addEventListener('click', () => {
      if (!state) return;
      state.tactics.passing = style.key;
      persist();
      renderHub('tactics');
    });
    segmented.append(btn);
  }

  // 定位球
  const setPieceRow = h('div', { class: 'segmented' });
  const setPieceStyles: { key: 'near' | 'far' | 'short'; label: string; hint: string }[] = [
    { key: 'near', label: '前点争顶', hint: '中卫前插，争顶成功率更高' },
    { key: 'far', label: '后点包抄', hint: '绕后点，射门机会更好' },
    { key: 'short', label: '短传战术', hint: '不开大脚，重新组织' },
  ];
  for (const style of setPieceStyles) {
    const btn = h('button', {
      class: `seg-btn${tactics.setPiece === style.key ? ' active' : ''}`,
      text: style.label,
    });
    btn.addEventListener('click', () => {
      if (!state) return;
      state.tactics.setPiece = style.key;
      persist();
      renderHub('tactics');
    });
    setPieceRow.append(btn);
  }

  panel.append(h('div', { class: 'card-title', text: '比赛指令' }), sliders);
  panel.append(h('div', { class: 'card-title', text: '传球风格' }), segmented);
  panel.append(h('div', { class: 'card-title', text: '定位球' }), setPieceRow);
  panel.append(
    h('div', {
      class: 'muted small',
      text: '定位球：前点争顶更稳、后点包抄射门质量更高、短传战术重新组织但威胁较低。',
    }),
  );
  panel.append(h('div', { class: 'card-title', text: '当前效果' }), effectRow);
  updateEffects();
  panel.append(
    h('div', {
      class: 'muted small',
      text: '每个选项都有代价：压迫能换来更多机会，也会把身后空当送给对手；深防线少丢球，但自己也更难进球。',
    }),
  );
}

/* 比赛                                                                */
/* ------------------------------------------------------------------ */

function toMatchResult(detail: DetailedMatch, round: number): MatchResult {
  return {
    round,
    homeId: detail.homeId,
    awayId: detail.awayId,
    homeGoals: detail.homeGoals,
    awayGoals: detail.awayGoals,
    homeXg: detail.stats.xg[0],
    awayXg: detail.stats.xg[1],
    scorers: detail.events
      .filter((event) => event.type === 'goal' && event.playerId && event.teamId)
      .map((event) => ({
        playerId: event.playerId as string,
        teamId: event.teamId as string,
        minute: event.minute,
      })),
  };
}

function tacticsOf(teamId: string): Tactics {
  if (state && state.teamId === teamId && state.tactics) return state.tactics;
  return aiTactics(teamId, state?.season ?? 1);
}

function lineupOf(teamId: string): string[] | undefined {
  if (state && state.teamId === teamId && state.lineup && state.lineup.length === 11) return state.lineup;
  return undefined;
}

function startMatch(homeId: string, awayId: string): void {
  if (!state) return;
  const homeTeam = teamById.get(homeId);
  const awayTeam = teamById.get(awayId);
  if (!homeTeam || !awayTeam) return;

  const rand = seededRandom(`m:${state.seed}:${state.season}:${state.round}:${homeId}:${awayId}`);
  const boosts = userBoosts(homeId, awayId);
  const engine = createMatch(
    {
      teamId: homeId,
      teamName: homeTeam.name,
      players: matchPlayers(homeId),
      tactics: tacticsOf(homeId),
      lineup: lineupOf(homeId),
      boosts: boosts.home,
      support: state.fans,
    },
    {
      teamId: awayId,
      teamName: awayTeam.name,
      players: matchPlayers(awayId),
      tactics: tacticsOf(awayId),
      lineup: lineupOf(awayId),
      boosts: boosts.away,
      support: state.fans,
    },
    rand,
    true,
    state.teamId,
    params.get('forcecmd') === '1' ? 1 : 0.35,
    undefined,
    conditionsFor(homeId, awayId),
  );

  // 难度：只调整 AI 一方的攻防系数
  if (settings.difficulty !== 'normal') {
    const factor = settings.difficulty === 'hard' ? 1.05 : 0.95;
    const aiSide = engine.sides.find((side) => side.team.teamId !== state.teamId);
    if (aiSide) {
      aiSide.boosts.chance = (aiSide.boosts.chance ?? 1) * factor;
      aiSide.boosts.xg = (aiSide.boosts.xg ?? 1) * factor;
      aiSide.boosts.defenseXg = (aiSide.boosts.defenseXg ?? 1) * (2 - factor);
    }
  }
  // 先模拟开场 10 分钟，之后按 5 分钟一段推进，方便比赛中调整
  playMinutes(engine, Math.min(10, engine.lastMinute));

  renderMatch(engine, homeTeam, awayTeam);
}

function renderMatch(engine: MatchState, homeTeam: Team, awayTeam: Team): void {
  clear();

  const scoreEl = h('div', { class: 'score', text: '0 - 0' });
  const minuteEl = h('div', { class: 'minute', text: "0'" });

  app.append(
    h('div', { class: 'scoreboard' }, [
      h('div', { class: 'team' }, [badge(homeTeam, 34), h('span', { text: homeTeam.short })]),
      h('div', {}, [scoreEl, minuteEl]),
      h('div', { class: 'team' }, [badge(awayTeam, 34), h('span', { text: awayTeam.short })]),
    ]),
  );

  const timeline = h('div', { class: 'timeline' });
  const canvas = h('canvas') as HTMLCanvasElement;
  const caption = h('div', { class: 'pitch-caption' }, [
    h('span', { text: '等待关键镜头…' }),
    h('span', { class: 'muted', text: '黄：进攻方　灰：防守方' }),
  ]);

  const grid = h('div', { class: 'match-grid' }, [
    h('div', { class: 'card' }, [
      h('div', { class: 'card-title', text: '比赛实况' }),
      timeline,
    ]),
    h('div', { class: 'pitch-card' }, [canvas, caption]),
  ]);
  app.append(grid);

  const status = h('span', { class: 'muted small', text: '上半场进行中' });
  const pauseBtn = h('button', { class: 'btn btn-sm', text: '暂停' });
  const adjustBtn = h('button', { class: 'btn btn-sm', text: '调整' });
  const skipBtn = h('button', { class: 'btn btn-sm', text: '跳过全场' });
  const speeds = [1, 2, 4, 8];
  const speedBtns: HTMLElement[] = [];
  const speedGroup = h('div', { class: 'speed-group' });
  for (const speed of speeds) {
    const btn = h('button', { class: `btn btn-sm speed-btn${speed === 1 ? ' active' : ''}`, text: `${speed}x` });
    btn.addEventListener('click', () => {
      currentSpeed = speed;
      speedBtns.forEach((item) => item.classList.toggle('active', item === btn));
    });
    speedBtns.push(btn);
    speedGroup.append(btn);
  }

  const pointsEl = h('span', { class: 'muted small', text: `指挥点 ${engine.decisionsLeft}` });
  app.append(h('div', { class: 'controls' }, [status, pauseBtn, adjustBtn, skipBtn, pointsEl, speedGroup]));

  // 播放状态
  let phase: 'first' | 'second' = 'first';
  let index = 0;
  let playing = true;
  let currentSpeed = settings.speed;
  let timer: number | null = null;
  let finished = false;
  let halftimePanel: HTMLElement | null = null;
  let lastDetail: DetailedMatch | null = null;

  function stopTimer(): void {
    if (timer !== null) {
      clearTimeout(timer);
      timer = null;
    }
  }

  function scoreNow(): [number, number] {
    let home = 0;
    let away = 0;
    for (let i = 0; i < index; i++) {
      const event = engine.events[i];
      if (event.type !== 'goal') continue;
      if (event.teamId === homeTeam.id) home += 1;
      else away += 1;
    }
    return [home, away];
  }

  function updateScore(): void {
    const [home, away] = scoreNow();
    scoreEl.textContent = `${home} - ${away}`;
  }

  function appendEvent(event: MatchEvent): void {
    const kind =
      event.type === 'goal'
        ? ' goal'
        : event.type === 'halftime' || event.type === 'fulltime'
          ? ' ' + event.type
          : event.type === 'substitution'
            ? ' sub'
            : event.type === 'injury'
              ? ' injury'
              : event.type === 'red'
                ? ' red'
                : event.type === 'var'
                  ? ' var'
                  : '';
    const row = h('div', { class: `event${kind}`.trim() }, [
      h('div', { class: 'min', text: `${event.minute}'` }),
      h('div', { text: event.text ?? '' }),
    ]);
    timeline.append(row);
    timeline.scrollTop = timeline.scrollHeight;
    minuteEl.textContent = `${event.minute}'`;
  }

  const captionByKind: Record<string, string> = {
    counter: '快速反击',
    through: '直塞打穿防线',
    cross: '边路传中',
    longshot: '禁区外远射',
    setpiece: '定位球',
    penalty: '点球',
  };

  async function showScene(event: MatchEvent): Promise<void> {
    if (!event.scene) return;
    caption.firstElementChild!.textContent = `关键镜头 · ${captionByKind[event.scene.kind] ?? ''}`;
    try {
      await playScene(canvas, event.scene);
    } catch (error) {
      // 动画失败不应该中断比赛，记录后继续
      console.warn('关键镜头播放失败', error);
    }
  }

  function statRow(label: string, left: string | number, right: string | number): HTMLElement {
    return h('div', { class: 'stats-grid', style: { marginTop: '6px' } }, [
      h('div', { text: String(left), style: { textAlign: 'right', fontWeight: '650' } }),
      h('div', { class: 'label', text: label }),
      h('div', { text: String(right) }),
    ]);
  }

  /** 赛后评分：进球/助攻/零封/胜负 + 一点随机，评出全场最佳 */
  function renderResult(detail: DetailedMatch): void {
    status.textContent = '比赛结束';
    pauseBtn.classList.add('hidden');
    adjustBtn.classList.add('hidden');
    skipBtn.classList.add('hidden');

    renderMatchResult(app, detail, {
      teamId: state!.teamId,
      seed: state!.seed,
      season: state!.season,
      round: state!.round,
      player: (id) => playerById.get(id),
      squad: () => squadById.get(state!.teamId) ?? [],
      conditionsFor,
      weatherLabel: (weather) => WEATHER_LABELS[weather],
      refereeLabel: (referee) => REFEREE_LABELS[referee],
      onRatings: (ratings, motm) => {
        if (!state) return;
        state.lastRatings = ratings;
        state.lastMotm = motm;
        persist();
      },
      adjustMorale: (delta) => {
        if (!state) return;
        state.morale = Math.max(0, Math.min(100, state.morale + delta));
      },
      adjustFans: (delta) => {
        if (!state) return;
        state.fans = Math.max(0, Math.min(100, state.fans + delta));
      },
      persist: () => persist(),
      commitRound: (next) => commitRound(next),
    });
  }

  function finish(): void {
    if (finished) return;
    finished = true;
    stopTimer();
    if (phase === 'first') {
      playMinutes(engine, engine.lastMinute);
      phase = 'second';
    }
    const detail = finishMatch(engine);
    lastDetail = detail;
    halftimePanel?.remove();
    halftimePanel = null;
    while (index < detail.events.length) appendEvent(detail.events[index++]);
    updateScore();
    renderResult(detail);
  }

  function showHalftime(): void {
    playing = false;
    pauseBtn.classList.add('hidden');
    adjustBtn.classList.add('hidden');
    status.textContent = '中场休息';

    const panel = h('div', { class: 'card', style: { marginTop: '14px' } });
    halftimePanel = panel;
    app.append(panel);

    const mySideIndex = engine.sides.findIndex((side) => side.team.teamId === state?.teamId);

    const refresh = (): void => {
      panel.replaceChildren();
      const [home, away] = scoreNow();
      const stats = getStats(engine);

      panel.append(
        h('div', { class: 'card-title', text: `中场休息　${homeTeam.short} ${home} - ${away} ${awayTeam.short}` }),
      );
      panel.append(statRow('射门', stats.shots[0], stats.shots[1]));
      panel.append(statRow('xG', stats.xg[0].toFixed(2), stats.xg[1].toFixed(2)));

      if (mySideIndex >= 0 && state) {
        const mySide = engine.sides[mySideIndex];
        const squad = squadById.get(state.teamId) ?? [];
        const bench = squad
          .filter((player) => !mySide.xi.some((starter) => starter.id === player.id))
          .filter((player) => !mySide.subbedOff.includes(player.id))
          .sort((a, b) => b.overall - a.overall);

        panel.append(h('div', { class: 'card-title', text: `换人（已用 ${mySide.subsUsed} / 5）` }));
        panel.append(
          h('div', {
            class: 'muted small',
            text: '每队最多 5 个换人名额；换下的球员不能再次上场。',
          }),
        );

        for (const starter of mySide.xi) {
          const select = h('select', { class: 'sub-select' }) as HTMLSelectElement;
          const none = h('option', { text: `不换 · ${starter.name}` }) as HTMLOptionElement;
          none.value = '';
          select.append(none);
          for (const candidate of bench) {
            const option = h('option', {
              text: `换下 → ${candidate.name}（${candidate.position} ${Math.round(candidate.overall)}）`,
            }) as HTMLOptionElement;
            option.value = candidate.id;
            select.append(option);
          }
          select.disabled = mySide.subsUsed >= 5;
          select.addEventListener('change', () => {
            if (!select.value || mySide.subsUsed >= 5) return;
            if (applySubstitution(engine, mySide.team.teamId, [starter.id], [select.value])) {
              refresh();
            }
          });
          panel.append(
            h('div', { class: 'sub-row' }, [
              h('div', { class: 'sub-name', text: `${starter.position} ${starter.name}` }),
              select,
            ]),
          );
        }

        panel.append(h('div', { class: 'card-title', text: '半场战术' }));
        const presetRow = h('div', { class: 'segmented' });
        const presets: { label: string; tactics: Tactics }[] = [
          { label: '全线压上', tactics: { ...state.tactics, lineHeight: 85, pressing: 80, tempo: 75 } },
          { label: '稳守反击', tactics: { ...state.tactics, lineHeight: 30, pressing: 40, tempo: 35 } },
        ];
        for (const preset of presets) {
          const btn = h('button', { class: 'seg-btn', text: preset.label });
          btn.addEventListener('click', () => {
            if (!state) return;
            state.tactics = { ...preset.tactics };
            applyTactics(engine, state.teamId, state.tactics);
            persist();
            toast(`战术已调整为「${preset.label}」`);
          });
          presetRow.append(btn);
        }
        panel.append(presetRow);

        panel.append(h('div', { class: 'card-title', text: '半场训话' }));
        const talkRow = h('div', { class: 'segmented' });
        const talkStatus = h('div', { class: 'muted small', text: '训话只生效一次，会影响下半场的攻防系数和士气。' });
        let talked = false;
        const talks = [
          {
            label: '鼓励',
            text: '球员们点头，下半场更敢做动作。',
            boosts: { chance: 1.04 },
            morale: 4,
          },
          {
            label: '训斥',
            text: '更衣室安静了，有人憋着一口气。',
            boosts: { chance: 1.06, defenseXg: 1.04 },
            morale: -5,
          },
          {
            label: '稳住',
            text: '先把阵型稳住，别急着压上。',
            boosts: { defenseXg: 0.96 },
            morale: 1,
          },
        ];
        for (const talk of talks) {
          const btn = h('button', { class: 'seg-btn', text: talk.label });
          btn.addEventListener('click', () => {
            if (!state || talked) return;
            talked = true;
            applyTalk(engine, state.teamId, talk.boosts);
            state.morale = Math.max(0, Math.min(100, state.morale + talk.morale));
            persist();
            talkStatus.textContent = talk.text;
            for (const child of talkRow.children) {
              (child as HTMLButtonElement).disabled = true;
            }
          });
          talkRow.append(btn);
        }
        panel.append(talkRow, talkStatus);
      }

      panel.append(
        h('div', { class: 'controls', style: { justifyContent: 'center' } }, [
          h('button', {
            class: 'btn btn-primary',
            text: '开始下半场',
            on: {
              click: () => {
                panel.remove();
                halftimePanel = null;
                playMinutes(engine, engine.lastMinute);
                phase = 'second';
                playing = true;
                pauseBtn.classList.remove('hidden');
                adjustBtn.classList.remove('hidden');
                status.textContent = '下半场进行中';
                step();
              },
            },
          }),
        ]),
      );
    };

    refresh();
  }

  function showDecision(): void {
    const pending = engine.pending;
    if (!pending) {
      step();
      return;
    }
    playing = false;
    stopTimer();
    pauseBtn.classList.add('hidden');
    adjustBtn.classList.add('hidden');
    status.textContent = `第 ${pending.minute} 分钟 · 临场指挥`;
    minuteEl.textContent = `${pending.minute}'`;
    pointsEl.textContent = `指挥点 ${engine.decisionsLeft}`;

    const panel = h('div', { class: 'card decision-card', style: { marginTop: '14px' } });
    panel.append(
      h('div', { class: 'card-title', text: `临场指挥 · 第 ${pending.minute} 分钟` }),
      h('div', {
        class: 'muted',
        text:
          pending.side === 'defend'
            ? `${pending.attackerName} 打出了威胁，你决定怎么防？`
            : `${pending.attackerName} 的机会，你决定怎么打？`,
      }),
    );

    for (const option of decisionOptions(pending)) {
      panel.append(
        h('button', {
          class: 'btn decision-btn',
          text: `${option.label}　${option.description}`,
          dataset: { choice: option.id },
          on: {
            click: () => {
              panel.remove();
              pauseBtn.classList.remove('hidden');
              adjustBtn.classList.remove('hidden');
              resolvePending(engine, option.id);
              pointsEl.textContent = `指挥点 ${engine.decisionsLeft}`;
              playing = true;
              status.textContent = phase === 'first' ? '上半场进行中' : '下半场进行中';
              step();
            },
          },
        }),
      );
    }

    app.append(panel);

    // 调试：&autocmd=hold|press|offside|normal|power|placed 自动选择
    const auto = params.get('autocmd');
    if (auto) {
      setTimeout(() => {
        const button = panel.querySelector(`[data-choice="${auto}"]`) as HTMLButtonElement | null;
        button?.click();
      }, 200);
    }
  }

  function openMatchAdjust(force = false): void {
    if (finished || halftimePanel || (!force && engine.pending)) return;
    playing = false;
    stopTimer();
    status.textContent = '比赛暂停 · 调整';
    adjustBtn.classList.add('hidden');

    const myIndex = engine.sides.findIndex((side) => side.team.teamId === state?.teamId);
    if (myIndex < 0) return;
    const side = engine.sides[myIndex];
    const panel = h('div', { class: 'card decision-card', style: { marginTop: '14px' } });

    const presets = [
      { name: '高位逼抢', values: { pressing: 80, lineHeight: 75, tempo: 72, width: 55, passing: 'mixed' as const } },
      { name: '稳守反击', values: { pressing: 35, lineHeight: 30, tempo: 45, width: 45, passing: 'long' as const } },
      { name: '控球渗透', values: { pressing: 60, lineHeight: 55, tempo: 45, width: 60, passing: 'short' as const } },
      { name: '两翼齐飞', values: { pressing: 55, lineHeight: 55, tempo: 65, width: 85, passing: 'mixed' as const } },
    ];

    const render = (): void => {
      panel.replaceChildren();
      panel.append(h('div', { class: 'card-title', text: `比赛调整 · 第 ${engine.minute} 分钟` }));

      panel.append(h('div', { class: 'muted small', text: '战术风格' }));
      const presetRow = h('div', { class: 'segmented' });
      for (const preset of presets) {
        presetRow.append(
          h('button', {
            class: 'seg-btn',
            text: preset.name,
            on: {
              click: () => {
                if (!state) return;
                Object.assign(state.tactics, preset.values);
                applyTactics(engine, state.teamId, state.tactics);
                persist();
                toast(`${preset.name} 已生效`);
                render();
              },
            },
          }),
        );
      }
      panel.append(presetRow);

      panel.append(h('div', { class: 'card-title', text: `换人（已用 ${side.subsUsed} / 5）` }));
      const squad = squadById.get(state?.teamId ?? '') ?? [];
      const bench = squad.filter(
        (player) => !side.xi.some((starter) => starter.id === player.id) && !side.subbedOff.includes(player.id),
      );

      for (const starter of side.xi) {
        const select = h('select', { class: 'sub-select' }) as HTMLSelectElement;
        const none = h('option', { text: `不换 · ${starter.name}` }) as HTMLOptionElement;
        none.value = '';
        select.append(none);
        for (const candidate of bench) {
          const option = h('option', {
            text: `换下 → ${candidate.name}（${candidate.position} ${Math.round(candidate.overall)}）`,
          }) as HTMLOptionElement;
          option.value = candidate.id;
          select.append(option);
        }
        select.disabled = side.subsUsed >= 5;
        select.addEventListener('change', () => {
          if (!select.value || side.subsUsed >= 5) return;
          if (applySubstitution(engine, side.team.teamId, [starter.id], [select.value])) {
            render();
          }
        });
        panel.append(
          h('div', { class: 'sub-row' }, [
            h('div', { class: 'sub-name', text: `${starter.position} ${starter.name}` }),
            select,
          ]),
        );
      }

      panel.append(
        h('div', { class: 'controls' }, [
          h('button', {
            class: 'btn btn-primary',
            text: '继续比赛',
            on: {
              click: () => {
                panel.remove();
                adjustBtn.classList.remove('hidden');
                playing = true;
                status.textContent = phase === 'first' ? '上半场进行中' : '下半场进行中';
                step();
              },
            },
          }),
        ]),
      );
    };

    render();
    app.append(panel);
  }

  function step(): void {
    if (!playing) return;
    if (index >= engine.events.length) {
      if (engine.pending) {
        showDecision();
        return;
      }
      const halfEnd = phase === 'first' ? 45 : engine.lastMinute;
      if (engine.minute >= halfEnd) {
        if (phase === 'first') {
          showHalftime();
        } else {
          finish();
        }
        return;
      }
      // 每次只推进 5 分钟，留出比赛中调整的窗口
      playMinutes(engine, Math.min(halfEnd, engine.minute + 5));
      if (engine.pending) {
        showDecision();
        return;
      }
      if (index < engine.events.length) {
        step();
        return;
      }
      if (playing) timer = window.setTimeout(step, 80);
      return;
    }

    const event = engine.events[index++];
    appendEvent(event);
    updateScore();

    if (event.scene) {
      stopTimer();
      status.textContent = '关键镜头…';
      void showScene(event).then(() => {
        status.textContent = phase === 'first' ? '上半场进行中' : '下半场进行中';
        if (playing) timer = window.setTimeout(step, 900 / currentSpeed);
      });
      return;
    }

    timer = window.setTimeout(step, 620 / currentSpeed);
  }

  pauseBtn.addEventListener('click', () => {
    playing = !playing;
    pauseBtn.textContent = playing ? '暂停' : '继续';
    status.textContent = playing ? '自动播放中' : '已暂停';
    if (playing) {
      stopTimer();
      step();
    } else {
      stopTimer();
    }
  });

  adjustBtn.addEventListener('click', () => openMatchAdjust());

  skipBtn.addEventListener('click', () => {
    playing = false;
    stopTimer();
    // 跳过全场：遇到临场指挥就用默认策略自动处理
    let guard = 0;
    while (guard++ < 200) {
      if (engine.pending) {
        resolvePending(engine, engine.pending.side === 'defend' ? 'hold' : 'normal');
        continue;
      }
      const target = phase === 'first' ? 45 : engine.lastMinute;
      if (engine.minute < target) {
        playMinutes(engine, target);
        continue;
      }
      if (phase === 'first') {
        phase = 'second';
        continue;
      }
      break;
    }
    finish();
    if (params.get('commit') === '1' && lastDetail) {
      const detail = lastDetail;
      setTimeout(() => commitRound(detail), 120);
    }
  });

  if (params.get('skip') === '1') {
    setTimeout(() => skipBtn.click(), 80);
  }

  // 初始化画布
  const view = setupCanvas(canvas);
  drawPitch(view);

  if (params.get('half') === '1') {
    // 调试：直接跳到中场，方便看半场调整界面
    while (index < engine.events.length) appendEvent(engine.events[index++]);
    updateScore();
    showHalftime();
    return;
  }

  if (params.get('adjust') === '1') {
    openMatchAdjust(true);
  }

  step();
}

const SPONSOR_OFFERS = [
  {
    id: 'bank',
    name: '城市银行',
    fixed: 12,
    bonusType: 'none' as const,
    desc: '稳定 12M，无附加条件',
  },
  {
    id: 'airline',
    name: '远航航空',
    fixed: 6,
    bonusType: 'position' as const,
    desc: '6M + 排名奖金（每高一名 4M）',
  },
  {
    id: 'sport',
    name: '疾风运动',
    fixed: 8,
    bonusType: 'goals' as const,
    desc: '8M + 每个联赛进球 0.4M',
  },
];

function signSponsor(offer: (typeof SPONSOR_OFFERS)[number]): void {
  if (!state) return;
  state.sponsor = {
    id: offer.id,
    name: offer.name,
    fixed: offer.fixed,
    bonusType: offer.bonusType,
    season: state.season,
  };
  state.budget = Math.round((state.budget + offer.fixed) * 10) / 10;
  state.finances.sponsor = Math.round((state.finances.sponsor + offer.fixed) * 10) / 10;
  persist();
  toast(`与 ${offer.name} 签约，赞助费 ${formatMoney(offer.fixed)}`);
  renderHub('table');
}

/** 赛季末按合同条件结算赞助奖金 */
function sponsorBonus(position: number, goals: number): number {
  if (!state?.sponsor) return 0;
  if (state.sponsor.bonusType === 'position') {
    return Math.max(0, 11 - position) * 4;
  }
  if (state.sponsor.bonusType === 'goals') {
    return Math.round(goals * 0.4 * 10) / 10;
  }
  return 0;
}

/** 成就定义 */
const ACHIEVEMENTS = [
  { id: 'first-win', name: '首战告捷', desc: '赢下第一场联赛' },
  { id: 'streak-3', name: '三连胜', desc: '联赛三连胜' },
  { id: 'streak-5', name: '五连胜', desc: '联赛五连胜' },
  { id: 'goals-50', name: '火力全开', desc: '单赛季联赛进球 50+' },
  { id: 'clean-5', name: '铜墙铁壁', desc: '单赛季 5 场零封' },
  { id: 'europe', name: '欧战入场券', desc: '获得欧战资格' },
  { id: 'champion', name: '联赛冠军', desc: '夺得联赛冠军' },
  { id: 'youth', name: '青训出品', desc: '提拔一名青训球员' },
];

function unlockAchievement(id: string): void {
  if (!state || state.achievements[id]) return;
  const meta = ACHIEVEMENTS.find((item) => item.id === id);
  if (!meta) return;
  state.achievements[id] = state.season;
  toast(`成就解锁：${meta.name}`);
}

/** 天气与裁判：按比赛确定性生成，赛前可见 */
const WEATHER_LABELS = { clear: '晴', rain: '雨', wind: '大风', hot: '高温' } as const;
const REFEREE_LABELS = { lenient: '宽松', normal: '正常', strict: '严格' } as const;

function conditionsFor(homeId: string, awayId: string): MatchConditions {
  const rand = seededRandom(
    `conditions:${state?.seed}:${state?.season}:${state?.round}:${homeId}:${awayId}`,
  );
  const weather = (['clear', 'clear', 'rain', 'wind', 'hot'] as const)[
    Math.floor(rand() * 5)
  ];
  const referee = rand() < 0.2 ? 'strict' : rand() < 0.3 ? 'lenient' : 'normal';
  return { weather, referee };
}

/** 主场门票收入（百万欧元）：容量按球队强度估算，上座率跟球迷支持度走 */
/** 球场容量：按球队强度估算，球场等级每级 +6000 座 */
function stadiumCapacity(team: Team): number {
  const level = state?.facilities.stadium ?? 1;
  return 12000 + team.strength * 500 + (level - 1) * 6000;
}

/** 主场门票收入（百万欧元）：容量 × 上座率 × 票价，对手越强上座越高 */
function gateIncome(team: Team, opponentId: string): number {
  const capacity = stadiumCapacity(team);
  const opponent = teamById.get(opponentId);
  const attraction =
    0.55 + (state?.fans ?? 60) / 300 + ((opponent?.strength ?? 70) - 65) / 200;
  const attendance = Math.min(1, Math.max(0.35, attraction));
  const price = 38;
  return Math.round((capacity * attendance * price) / 100000) / 10;
}

function commitRound(detail: DetailedMatch): void {
  if (!state) return;

  const round = state.round;
  const fixtures = scheduleOf(state.leagueId)[round];
  const results: MatchResult[] = [toMatchResult(detail, round + 1)];

  for (const [homeId, awayId] of fixtures) {
    if (homeId === detail.homeId && awayId === detail.awayId) continue;
    const homeTeam = teamById.get(homeId);
    const awayTeam = teamById.get(awayId);
    if (!homeTeam || !awayTeam) continue;
    const rand = seededRandom(`m:${state.seed}:${state.season}:${round}:${homeId}:${awayId}`);
    const boosts = userBoosts(homeId, awayId);
    const other = simulateDetailedMatch(
      { teamId: homeId, teamName: homeTeam.name, players: matchPlayers(homeId), tactics: tacticsOf(homeId), boosts: boosts.home, support: state.fans },
      { teamId: awayId, teamName: awayTeam.name, players: matchPlayers(awayId), tactics: tacticsOf(awayId), boosts: boosts.away, support: state.fans },
      rand,
      false,
      conditionsFor(homeId, awayId),
    );
    results.push(toMatchResult(other, round + 1));
  }

  const starters = detail.homeId === state.teamId ? detail.lineups.home : detail.lineups.away;
  // 记录本场针对指令，供 AI 下一场反制
  if (state.plan && state.plan.round === state.round && state.plan.picks.length > 0) {
    state.planHistory.push({ round: state.round, picks: state.plan.picks });
    state.planHistory = state.planHistory.slice(-8);
  }
  // 赛后复盘：分析师到底看准了多少
  if (state.plan?.trusted && state.plan.round === state.round) {
    const opponentId = detail.homeId === state.teamId ? detail.awayId : detail.homeId;
    const actualXI = detail.homeId === state.teamId ? detail.lineups.away : detail.lineups.home;
    const predicted = state.plan.predictedIds ?? [];
    const hits = actualXI.filter((id) => predicted.includes(id)).length;
    const styleOk = state.plan.predictedStyle === styleOf(tacticsOf(opponentId));
    toast(
      `情报复盘：首发命中 ${hits}/11，打法判断${styleOk ? '正确' : '错误'}${
        state.plan.wrong ? '，方案被误导' : ''
      }`,
    );

    if (state.plan.analystId) {
      const rep = (state.analystRep[state.plan.analystId] ??= { correct: 0, wrong: 0, streak: 0 });
      if (state.plan.wrong) {
        rep.wrong += 1;
        rep.streak += 1;
      } else {
        rep.correct += 1;
        rep.streak = 0;
      }
      if (rep.streak >= 2) {
        toast('分析师连续判断失误，董事会建议解雇他');
      }
    }
  }
  processRoundAftermath(detail);
  applyWeeklyCycle(starters);
  internationalBreakIfDue();

  state.results.push(...results);

  // 进球记到球员；更新队史纪录与成就
  const opponentId = detail.homeId === state.teamId ? detail.awayId : detail.homeId;
  for (const event of detail.events) {
    if (event.type === 'goal' && event.teamId === state.teamId && event.playerId) {
      state.seasonGoals[event.playerId] = (state.seasonGoals[event.playerId] ?? 0) + 1;
    }
  }
  const userGoalsNow = detail.homeId === state.teamId ? detail.homeGoals : detail.awayGoals;
  const concededNow = detail.homeId === state.teamId ? detail.awayGoals : detail.homeGoals;
  const margin = userGoalsNow - concededNow;
  if (margin > 0 && (!state.records.biggestWin || margin > state.records.biggestWin.margin)) {
    state.records.biggestWin = {
      margin,
      text: `${teamName(state.teamId)} ${userGoalsNow}-${concededNow} ${teamName(opponentId)}`,
      season: state.season,
    };
  }
  const currentStreak = userStreak();
  if (currentStreak.type === 'win' && currentStreak.count > state.records.longestStreak) {
    state.records.longestStreak = currentStreak.count;
  }

  const goalsTotal = Object.values(state.seasonGoals).reduce((sum, value) => sum + value, 0);
  const cleanSheets = state.results.filter((match) => {
    if (match.homeId !== state.teamId && match.awayId !== state.teamId) return false;
    const conceded = match.homeId === state.teamId ? match.awayGoals : match.homeGoals;
    return conceded === 0;
  }).length;
  if (state.results.some((match) => {
    if (match.homeId !== state.teamId && match.awayId !== state.teamId) return false;
    const scored = match.homeId === state.teamId ? match.homeGoals : match.awayGoals;
    const conceded = match.homeId === state.teamId ? match.awayGoals : match.homeGoals;
    return scored > conceded;
  })) {
    unlockAchievement('first-win');
  }
  if (currentStreak.type === 'win' && currentStreak.count >= 3) unlockAchievement('streak-3');
  if (currentStreak.type === 'win' && currentStreak.count >= 5) unlockAchievement('streak-5');
  if (goalsTotal >= 50) unlockAchievement('goals-50');
  if (cleanSheets >= 5) unlockAchievement('clean-5');

  // 主场门票收入
  if (detail.homeId === state.teamId) {
    const gate = gateIncome(
      teamById.get(state.teamId) ?? teamById.get(detail.homeId)!,
      detail.awayId,
    );
    state.budget = Math.round((state.budget + gate) * 10) / 10;
    state.finances.gate = Math.round((state.finances.gate + gate) * 10) / 10;
  }

  // 董事会信心：胜负 + 与目标排名的差距
  const userGoals = detail.homeId === state.teamId ? detail.homeGoals : detail.awayGoals;
  const conceded = detail.homeId === state.teamId ? detail.awayGoals : detail.homeGoals;
  const delta = userGoals > conceded ? 2 : userGoals === conceded ? 0 : -3;
  const tableNow = computeTable(state.results, state.leagueId);
  const positionNow = tableNow.findIndex((row) => row.teamId === state.teamId) + 1;
  const target = objectiveFor(teamById.get(state.teamId)!);
  const pressure = target.includes('夺冠')
    ? positionNow > 5
      ? -1
      : 0
    : target.includes('前四')
      ? positionNow > 7
        ? -1
        : 0
      : target.includes('欧战')
        ? positionNow > 9
          ? -1
          : 0
        : target.includes('中游')
          ? positionNow > 14
            ? -1
            : 0
          : target.includes('保级') && positionNow > 17
            ? -2
            : 0;
  state.boardConfidence = Math.max(0, Math.min(100, state.boardConfidence + delta + pressure));

  // 主教练声望：赢球上涨、输球下降
  const repDelta = userGoals > conceded ? 0.6 : userGoals === conceded ? 0.1 : -0.5;
  state.managerReputation = Math.max(
    0,
    Math.min(100, Math.round((state.managerReputation + repDelta) * 10) / 10),
  );
  if (state.boardConfidence <= 20) {
    state.sacked = true;
    toast('董事会失去了耐心，你被解雇了');
  }

  state.round += 1;
  state.plan = null;
  state.scoutMissions = state.scoutMissions.filter((mission) => mission.round >= state.round);

  // 分析师周薪：每轮从预算里扣
  const analystPayroll = state.analysts.reduce(
    (sum, id) => sum + (ANALYSTS.find((item) => item.id === id)?.wage ?? 0),
    0,
  );
  if (analystPayroll > 0) {
    state.budget = Math.round((state.budget - analystPayroll) * 10) / 10;
    if (state.budget < 0) {
      state.budget = 0;
      state.analysts = [];
      state.scoutMissions = [];
      toast('预算见底，分析组已经解散');
    }
  }
  // 转会窗关闭或重开时，清掉上一轮的谈判记录
  if (state.round === 3 || state.round === 18) state.negotiations = {};
  maybeTriggerEvent();
  advanceCup(false);
  advanceCompetition(state.europe, 'pendingEurope', false);
  advanceCompetition(state.europa, 'pendingEuropa', false);
  advanceCompetition(state.conference, 'pendingConference', false);
  runAiTransfers();
  rebuildWorld();
  persist();
  renderHub('table');
}

function applyTacticsParams(): void {
  if (!state) return;
  const numeric: [string, 'pressing' | 'lineHeight' | 'tempo' | 'width'][] = [
    ['pressing', 'pressing'],
    ['line', 'lineHeight'],
    ['tempo', 'tempo'],
    ['width', 'width'],
  ];
  for (const [param, key] of numeric) {
    const raw = params.get(param);
    if (raw === null) continue;
    const value = Number(raw);
    if (!Number.isNaN(value)) state.tactics[key] = Math.max(0, Math.min(100, value));
  }

  const passing = params.get('passing');
  if (passing === 'short' || passing === 'mixed' || passing === 'long') state.tactics.passing = passing;

  const formation = params.get('formation');
  if (formation === '4-3-3' || formation === '4-4-2' || formation === '4-2-3-1' || formation === '3-5-2') {
    state.tactics.formation = formation;
  }

  const training = params.get('training');
  if (training === 'recovery' || training === 'fitness' || training === 'attack' || training === 'defense' || training === 'technique') {
    state.training = training;
  }

  if (params.get('sign') === '1') {
    const team = state ? teamById.get(state.teamId) : undefined;
    const candidates: Player[] = [];
    for (const players of squadById.values()) {
      for (const player of players) {
        if (player.teamId === state?.teamId) continue;
        const info = askingFor(player);
        if (info.blocked) continue;
        if (transferInterest(player, clubAppeal()) === 'refuse') continue;
        if (info.price <= (state?.budget ?? 0) * 0.9) candidates.push(player);
      }
    }
    candidates.sort((a, b) => askingFor(a).price - askingFor(b).price);
    if (candidates[0]) submitOffer(candidates[0], askingFor(candidates[0]).price);
  }

  if (params.get('deal') === '1') {
    const team = state ? teamById.get(state.teamId) : undefined;
    const pool: Player[] = [];
    for (const players of squadById.values()) {
      for (const player of players) {
        if (player.teamId === state?.teamId) continue;
        const info = askingFor(player);
        if (info.blocked) continue;
        if (transferInterest(player, clubAppeal()) === 'refuse') continue;
        // 太便宜的目标没有谈判空间（还价会被四舍五入抹平），演示只挑 2000 万以上
        if (info.price < 20) continue;
        if (info.price <= (state?.budget ?? 0)) pool.push(player);
      }
    }
    pool.sort((a, b) => askingFor(b).price - askingFor(a).price);
    for (const candidate of pool) {
      const ask = askingFor(candidate).price;
      const offer = Math.round(ask * 0.88 * 10) / 10;
      // 只挑一个会触发还价的候选，方便观察谈判界面
      const probe = createNegotiation(ask, `floor:${candidate.id}`, (teamById.get(candidate.teamId)?.strength ?? 70) >= 82);
      if (offer >= probe.floor * 0.92 && offer < ask * 0.97) {
        submitOffer(candidate, offer);
        break;
      }
    }
  }

  const planParam = params.get('plan');
  if (planParam && state) {
    state.plan = {
      round: state.round,
      picks: planParam
        .split(',')
        .map((id) => id.trim())
        .filter((id) => INSTRUCTION_OPTIONS.some((option) => option.id === id)),
    };
  }

  const eventParam = params.get('event');
  if (eventParam && state) {
    if (eventParam === 'protest') {
      state.pendingEvent = protestEvent(state.round);
    } else if (eventParam === 'sponsor') {
      const team = teamById.get(state.teamId);
      state.pendingEvent = sponsorEvent(state.round, team?.strength ?? 70, 7);
    } else if (eventParam === 'locker') {
      const squad = squadById.get(state.teamId) ?? [];
      const player = squad[0];
      if (player) state.pendingEvent = lockerEvent(state.round, player.id, player.name, 0);
    }
  }

  const eventOpt = params.get('eventopt');
  if (eventOpt && state?.pendingEvent) {
    const option = state.pendingEvent.options.find((item) => item.id === eventOpt);
    if (option) applyEvent(option);
  }

  const sortParam = params.get('sort');
  if (sortParam && ['position', 'overall', 'value', 'age', 'condition'].includes(sortParam)) {
    squadSort = sortParam as typeof squadSort;
  }

  const lineupParam = params.get('lineup');
  if (lineupParam === 'bad' && state) {
    const squad = squadById.get(state.teamId) ?? [];
    const slots = FORMATIONS[state.tactics.formation].slots;
    const best = pickBestXI(squad, slots);
    state.lineup = [...best].reverse().map((player) => player.id);
  }

  const negotiateParam = params.get('negotiate');
  if (negotiateParam === '1' && state) {
    const team = teamById.get(state.teamId);
    const target = marketList()
      .filter(
        (player) =>
          !askingFor(player).blocked &&
          askingFor(player).price <= (state?.budget ?? 0) &&
          transferInterest(player, clubAppeal()) !== 'refuse',
      )
      .sort((a, b) => askingFor(a).price - askingFor(b).price)[0];
    if (target) {
      openNegotiation(target);
      const offerParam = params.get('negoffer');
      if (offerParam) {
        window.setTimeout(() => {
          const input = document.querySelector('.modal-foot input') as HTMLInputElement | null;
          const button = document.querySelector('.modal-foot .btn-primary') as HTMLButtonElement | null;
          if (input && button) {
            input.value = offerParam;
            button.click();
          }
        }, 200);
      }
    }
  }

  const scoutParam = params.get('scout');
  if (scoutParam === '1' && state) {
    const leagueSchedule = scheduleOf(state.leagueId);
    const targetRound = state.round + 1;
    const targetFixture = leagueSchedule[targetRound]?.find(
      (pair) => pair[0] === state.teamId || pair[1] === state.teamId,
    );
    if (targetFixture) {
      const opponentId =
        targetFixture[0] === state.teamId ? targetFixture[1] : targetFixture[0];
      if (!state.analysts.includes('analyst-3')) state.analysts.push('analyst-3');
      state.scoutMissions.push({ analystId: 'analyst-3', round: targetRound, opponentId });
      persist();
    }
  }

  const counterParam = params.get('counter');
  if (counterParam === '1' && state) {
    const fixture = scheduleOf(state.leagueId)[state.round]?.find(
      (pair) => pair[0] === state!.teamId || pair[1] === state!.teamId,
    );
    if (fixture) {
      const opponentId = fixture[0] === state.teamId ? fixture[1] : fixture[0];
      const picks = weaknessesFromXI(xiOf(opponentId)).slice(0, 1);
      state.planHistory = [
        { round: state.round - 1, picks },
        { round: state.round - 2, picks },
      ];
    }
  }

  const repParam = params.get('rep');
  if (repParam === '1' && state) {
    state.analystRep['analyst-1'] = { correct: 3, wrong: 2, streak: 1 };
  }

  if (params.get('gkout') === '1' && state) {
    for (const player of mySquad()) {
      if (player.position === 'GK') {
        state.injuries[player.id] = 2;
        state.injuryTypes[player.id] = 'knock';
      }
    }
  }

  if (params.get('loan') === '1' && state) {    const target = marketList().find(
      (player) =>
        player.age <= 24 &&
        player.overall <= 82 &&
        !askingFor(player).blocked &&
        playerValue(player) * 0.15 <= state!.budget,
    );
    if (target) completeLoan(target);
  }

  if (params.get('buyout') === '1' && state) {
    const target = marketList().find(
      (player) =>
        releaseClauseFor(player) !== null &&
        (releaseClauseFor(player) ?? 0) <= state!.budget &&
        transferInterest(player, clubAppeal()) !== 'refuse',
    );
    if (target) payReleaseClause(target);
  }

  if (params.get('swap') === '1' && state) {
    const target = marketList().find(
      (player) =>
        player.overall <= 82 &&
        !askingFor(player).blocked &&
        transferInterest(player, clubAppeal()) !== 'refuse',
    );
    const own = [...mySquad()].sort((a, b) => playerValue(a) - playerValue(b))[0];
    if (target && own) {
      const swapValue = Math.round(playerValue(own) * 0.8 * 10) / 10;
      const cash = Math.max(
        0,
        Math.round((askingFor(target).price - swapValue) * 10) / 10,
      );
      const wage = demandedWage(target, transferInterest(target, clubAppeal()));
      completeSwap(target, own, cash, wage);
    }
  }

  if (params.get('sacked') === '1' && state) {
    state.sacked = true;
  }

  const reputationParam = params.get('reputation');
  if (reputationParam && state) {
    state.managerReputation = Math.max(0, Math.min(100, Number(reputationParam) || 70));
  }

  const faParam = params.get('fa');
  if (faParam === '1' && state) {
    const others = (TEAMS_BY_LEAGUE[state.leagueId] ?? []).filter(
      (team) => team.id !== state!.teamId,
    );
    for (let i = 0; i < 4 && i < others.length; i++) {
      const club = others[i * 3 % others.length];
      const squad = squadById.get(club.id) ?? [];
      const player = squad[0];
      if (!player) continue;
      (state.worldRemovals[club.id] ??= []).push(player.id);
      state.freeAgents.push({ ...player, teamId: 'free-agent' });
    }
    rebuildWorld();
  }

  const seedParam = params.get('seed');
  if (seedParam && state) {
    const value = Number(seedParam);
    if (!Number.isNaN(value)) state.seed = Math.floor(value);
  }
}

/** 调试用：不进入比赛界面，直接快进 N 轮。 */
function fastForward(rounds: number): void {
  if (!state) return;
  const leagueSchedule = scheduleOf(state.leagueId);
  const totalRounds = leagueSchedule.length;
  for (let i = 0; i < rounds && state.round < totalRounds; i++) {
    let userStarters: string[] = [];
    let userDetail: DetailedMatch | null = null;
    for (const [homeId, awayId] of leagueSchedule[state.round]) {
      const homeTeam = teamById.get(homeId);
      const awayTeam = teamById.get(awayId);
      if (!homeTeam || !awayTeam) continue;
      const rand = seededRandom(`m:${state.seed}:${state.season}:${state.round}:${homeId}:${awayId}`);
      const boosts = userBoosts(homeId, awayId);
      const detail = simulateDetailedMatch(
        { teamId: homeId, teamName: homeTeam.name, players: matchPlayers(homeId), tactics: tacticsOf(homeId), boosts: boosts.home, support: state.fans },
        { teamId: awayId, teamName: awayTeam.name, players: matchPlayers(awayId), tactics: tacticsOf(awayId), boosts: boosts.away, support: state.fans },
        rand,
        false,
        conditionsFor(homeId, awayId),
      );
      if (homeId === state.teamId) {
        userStarters = detail.lineups.home;
        userDetail = detail;
      } else if (awayId === state.teamId) {
        userStarters = detail.lineups.away;
        userDetail = detail;
      }
      state.results.push(toMatchResult(detail, state.round + 1));
    }
    if (userDetail) processRoundAftermath(userDetail);
    applyWeeklyCycle(userStarters);
    internationalBreakIfDue();
    state.round += 1;
    rebuildWorld();
    runAiTransfers();
  }
  advanceCup(true);
  advanceCompetition(state.europe, 'pendingEurope', true);
  advanceCompetition(state.europa, 'pendingEuropa', true);
  advanceCompetition(state.conference, 'pendingConference', true);
  persist();
}

function renderSacked(team: Team): void {
  if (!state) return;
  clear();
  app.append(
    h('div', { class: 'final-banner' }, [
      h('div', { class: 'muted', text: '董事会已解雇你' }),
      h('div', { class: 'big', text: `${team.name} · 第 ${state.season} 赛季` }),
      h('div', { class: 'muted', text: '连续战绩不达标，董事会失去了耐心。' }),
      h('div', { class: 'muted small', text: `最终信心 ${state.boardConfidence} / 100` }),
      h('div', { class: 'controls', style: { justifyContent: 'center' } }, [
        h('button', {
          class: 'btn btn-primary',
          text: '重新开始',
          on: {
            click: () => {
              clearActiveSave();
              renderSetup();
            },
          },
        }),
      ]),
    ]),
  );
}

function renderSeasonEnd(table: TableRow[]): void {
  if (!state) return;
  const team = teamById.get(state.teamId);
  const championRow = table[0];
  const champion = teamById.get(championRow.teamId);
  const myIndex = table.findIndex((row) => row.teamId === state!.teamId);
  const myRow = table[myIndex];
  const position = myIndex + 1;
  const evaluation = evaluateBoard(team?.strength ?? 70, position);
  const sponsorPenalty =
    state.sponsorDeal && position > state.sponsorDeal.minPosition
      ? state.sponsorDeal.penalty
      : 0;

  app.append(
    h('div', { class: 'final-banner' }, [
      h('div', { class: 'muted', text: `第 ${state.season} 赛季结束` }),
      h('div', { class: 'big', text: `${champion?.name ?? ''} 夺冠` }),
      h('div', {
        class: 'muted',
        text: `${championRow.points} 分夺冠 · 你的球队排名第 ${position}，${myRow?.points ?? 0} 分`,
      }),
    ]),
  );

  const evalCard = h('div', { class: 'card' }, [h('div', { class: 'card-title', text: '董事会评价' })]);
  evalCard.append(
    h('div', { class: 'board-row' }, [
      h('span', { class: 'muted', text: '赛季目标' }),
      h('span', { text: evaluation.target }),
    ]),
    h('div', { class: 'board-row' }, [
      h('span', { class: 'muted', text: '最终排名' }),
      h('span', { text: `第 ${position} 名` }),
    ]),
    h('div', {
      class: `board-result ${evaluation.passed ? 'pass' : 'fail'}`,
      text: evaluation.passed ? '目标达成' : '目标未达成',
    }),
    h('div', { class: 'muted', text: evaluation.comment }),
  );
  if (evaluation.passed) {
    evalCard.append(h('div', { class: 'muted small', text: `新赛季预算 +${evaluation.reward}M` }));
  }
  app.append(evalCard);

  // 董事会任务结算
  const summary = seasonSummary();
  const missionResults = state.missions.map((mission) => ({
    mission,
    meta: missionLabel(
      mission,
      mission.rivalId ? (teamById.get(mission.rivalId)?.short ?? '') : '',
    ),
    progress: missionProgress(mission, summary),
  }));
  const rewardBudget = missionResults
    .filter((item) => item.progress.done)
    .reduce((sum, item) => sum + item.mission.rewardBudget, 0);
  const rewardWage = missionResults
    .filter((item) => item.progress.done)
    .reduce((sum, item) => sum + item.mission.rewardWage, 0);

  const missionCard = h('div', { class: 'card' }, [
    h('div', { class: 'card-title', text: '董事会任务结算' }),
  ]);
  for (const item of missionResults) {
    missionCard.append(
      h('div', { class: 'board-row' }, [
        h('span', { text: item.meta.title }),
        h('span', {
          class: item.progress.done ? 'mission-pass' : 'mission-fail',
          text: item.progress.done
            ? `完成（${item.progress.current}/${item.progress.target}）`
            : `未完成（${item.progress.current}/${item.progress.target}）`,
        }),
      ]),
    );
  }
  missionCard.append(
    h('div', {
      class: 'muted small',
      text: `任务奖励：预算 +${rewardBudget}M · 工资空间 +${rewardWage}M`,
    }),
  );
  if (state.sponsorDeal) {
    missionCard.append(
      h('div', {
        class: sponsorPenalty > 0 ? 'mission-fail' : 'mission-pass',
        text:
          sponsorPenalty > 0
            ? `赞助条款：未进前 ${state.sponsorDeal.minPosition}，赔 ${sponsorPenalty}M`
            : `赞助条款：达成前 ${state.sponsorDeal.minPosition}，不扣款`,
      }),
    );
  }
  app.append(missionCard);

  const panel = h('div', { class: 'card' });
  app.append(panel);
  renderTableTab(panel, table);

  if (evaluation.sacked) {
    app.append(
      h('div', { class: 'controls', style: { justifyContent: 'center' } }, [
        h('button', {
          class: 'btn btn-primary',
          text: '被解雇了 —— 重新开始',
          on: {
            click: () => {
              clearActiveSave();
              state = null;
              renderSetup();
            },
          },
        }),
      ]),
    );
    return;
  }

  // 豪门邀请：声望足够高时，更大的俱乐部会来挖人
  if (state.managerReputation >= 65) {
    const currentStrength = team?.strength ?? 70;
    const offers = ALL_TEAMS.filter(
      (club) => club.id !== state!.teamId && club.strength >= currentStrength + 5,
    )
      .sort((a, b) => b.strength - a.strength)
      .slice(0, 2);
    if (offers.length > 0) {
      if (params.get('acceptoffer') === '1' && offers[0]) {
        acceptJobOffer(offers[0]);
        return;
      }
      const offerCard = h('div', { class: 'card' }, [
        h('div', { class: 'card-title', text: '豪门邀请' }),
        h('div', {
          class: 'muted small',
          text: '你的声望引起了更大俱乐部的注意。接受后会以该俱乐部开启新的执教生涯，保留队史、成就与声望。',
        }),
      ]);
      for (const club of offers) {
        offerCard.append(
          h('div', { class: 'contract-row' }, [
            h('span', { class: 'contract-name', text: club.name }),
            h('span', {
              class: 'muted small',
              text: `强度 ${club.strength} · ${LEAGUE_BY_ID.get(club.leagueId)?.short ?? ''}`,
            }),
            h('button', {
              class: 'btn btn-sm',
              text: '接受邀请',
              on: {
                click: () => acceptJobOffer(club),
              },
            }),
          ]),
        );
      }
      app.append(offerCard);
    }
  }

  app.append(
    h('div', { class: 'controls', style: { justifyContent: 'center' } }, [
      h('button', {
        class: 'btn btn-primary',
        text: '开始新赛季',
        on: {
          click: () => {
            if (!state) return;

            // 租借球员赛季末归队
            if (state.loans.length > 0) {
              const loanIds = new Set(state.loans.map((loan) => loan.playerId));
              state.transfersIn = state.transfersIn.filter((player) => !loanIds.has(player.id));
              state.lineup = null;
              toast(`${state.loans.length} 名租借球员已返回原俱乐部`);
              state.loans = [];
            }

            // 合同到期：自家球员离队进入自由市场
            const expiring = mySquad().filter((player) => contractEnd(player) <= state!.season);
            for (const player of expiring) {
              const index = state.transfersIn.findIndex((item) => item.id === player.id);
              if (index >= 0) state.transfersIn.splice(index, 1);
              else state.transfersOut.push(player.id);
              state.freeAgents.push({ ...player, teamId: 'free-agent' });
              delete state.contracts[player.id];
            }
            if (expiring.length > 0) toast(`${expiring.length} 名球员合同到期离队`);
            if (state.lineup) state.lineup = null;

            // AI 俱乐部释放部分球员进自由市场
            const aiClubs = (TEAMS_BY_LEAGUE[state.leagueId] ?? []).filter(
              (item) => item.id !== state!.teamId,
            );
            for (let i = 0; i < 6; i++) {
              const club = aiClubs[Math.floor(Math.random() * aiClubs.length)];
              if (!club) continue;
              const squad = squadById.get(club.id) ?? [];
              if (squad.length <= 18) continue;
              const candidates = squad.filter((player) => player.overall < 82);
              if (candidates.length === 0) continue;
              const player = candidates[Math.floor(Math.random() * candidates.length)];
              (state.worldRemovals[club.id] ??= []).push(player.id);
              state.freeAgents.push({ ...player, teamId: 'free-agent' });
            }
            state.freeAgents = state.freeAgents.slice(-40);

            // 上赛季五大联赛最终排名 + 新赛季欧战资格（各联赛前 6）
            const worldTables: Record<string, string[]> = {};
            for (const league of LEAGUES) {
              let ordered: string[];
              if (league.id === state.leagueId) {
                ordered = table.map((row) => row.teamId);
              } else {
                const entries = (TEAMS_BY_LEAGUE[league.id] ?? []).map((entry) => ({
                  team: entry,
                  players: squadById.get(entry.id) ?? [],
                }));
                const simulated = simulateSeason(
                  entries,
                  1,
                  state.seed + state.season * 31 + league.id.length,
                );
                ordered = sortTable(simulated.table).map((row) => row.teamId);
              }
              worldTables[league.id] = ordered;
            }
            state.worldTables = worldTables;
            const nextOrder = LEAGUES.map((league) => ({
              leagueId: league.id,
              teamIds: worldTables[league.id] ?? [],
            }));
            const uclTeams = europeParticipants(nextOrder, ALL_TEAMS);
            const uelTeams = europeParticipants(
              nextOrder.map((league) => ({
                leagueId: league.leagueId,
                teamIds: league.teamIds.slice(6, 12),
              })),
              ALL_TEAMS,
              uclTeams,
            );
            const conferenceTeams = europeParticipants(
              nextOrder.map((league) => ({
                leagueId: league.leagueId,
                teamIds: league.teamIds.slice(12, 18),
              })),
              ALL_TEAMS,
              [...uclTeams, ...uelTeams],
            );
            state.europe = createEurope(
              state.seed + state.season,
              uclTeams,
              state.teamId,
              'ucl',
            );
            state.europa = createEurope(
              state.seed + state.season + 1,
              uelTeams,
              state.teamId,
              'uel',
            );
            state.conference = createEurope(
              state.seed + state.season + 2,
              conferenceTeams,
              state.teamId,
              'uecl',
            );
            state.pendingEurope = false;
            state.pendingEuropa = false;
            state.pendingConference = false;
            state.youth = generateYouth(team);

            // 赛季奖金与董事会信心重置
            const finalPosition = table.findIndex((row) => row.teamId === state.teamId) + 1;
            const prize = Math.round((21 - finalPosition) * 3 * 10) / 10;
            const goalsScored = state.results.reduce(
              (sum, match) =>
                sum +
                (match.homeId === state.teamId
                  ? match.homeGoals
                  : match.awayId === state.teamId
                    ? match.awayGoals
                    : 0),
              0,
            );
            const sponsorPaid = sponsorBonus(finalPosition, goalsScored);
            state.budget = Math.round((state.budget + prize + sponsorPaid) * 10) / 10;
            state.finances = { gate: 0, prize, sponsor: sponsorPaid, installments: 0 };
            state.sponsor = null;

            // 转会分期：新赛季扣本赛季应付部分
            let installmentPaid = 0;
            state.installments = state.installments.filter((item) => {
              state.budget = Math.round((state.budget - item.perSeason) * 10) / 10;
              installmentPaid = Math.round((installmentPaid + item.perSeason) * 10) / 10;
              item.seasonsLeft -= 1;
              return item.seasonsLeft > 0;
            });
            if (installmentPaid > 0) {
              state.finances.installments = installmentPaid;
              toast(`本赛季分期付款支出 ${formatMoney(installmentPaid)}`);
            }
            state.boardConfidence = Math.max(
              30,
              Math.min(85, 50 + (11 - finalPosition) * 2),
            );

            // 赛季末声望结算
            const repBonus =
              finalPosition === 1
                ? 12
                : finalPosition <= 4
                  ? 6
                  : finalPosition <= 6
                    ? 3
                    : finalPosition >= 18
                      ? -6
                      : 0;
            state.managerReputation = Math.max(
              0,
              Math.min(100, state.managerReputation + repBonus),
            );
            if (repBonus !== 0) {
              toast(`赛季声望 ${repBonus > 0 ? '+' : ''}${repBonus}`);
            }
            state.sacked = false;

            // 队史记录与成就
            state.history.push({
              season: state.season,
              position: finalPosition,
              points: table[finalPosition - 1]?.points ?? 0,
              champion: teamName(table[0].teamId),
            });
            if (finalPosition === 1) unlockAchievement('champion');
            const topEntry = Object.entries(state.seasonGoals).sort((a, b) => b[1] - a[1])[0];
            if (topEntry && topEntry[1] > (state.records.topScorer?.goals ?? 0)) {
              state.records.topScorer = {
                name: playerById.get(topEntry[0])?.name ?? '未知',
                goals: topEntry[1],
                season: state.season,
              };
            }
            const inEurope = [state.europe, state.europa, state.conference].some((comp) =>
              comp?.rounds[0]?.some(
                (match) => match.homeId === state!.teamId || match.awayId === state!.teamId,
              ),
            );
            if (inEurope) unlockAchievement('europe');
            state.seasonGoals = {};

            state.season += 1;
            state.round = 0;
            state.seed = Math.floor(Math.random() * 1_000_000_000);
            state.results = [];
            // 夏训：体能回满、伤停清空、士气重置
            state.condition = {};
            state.injuries = {};
            state.injuryTypes = {};
            state.matchLoad = {};
            state.suspensions = {};
            state.yellows = {};
            state.morale = 60;
            state.negotiations = {};
            state.plan = null;
            state.budget = Math.round(
              (state.budget + 30 + evaluation.reward + rewardBudget) * 10,
            ) / 10;
            state.wageBudget = Math.round((state.wageBudget + rewardWage) * 10) / 10;
            state.budget = Math.round((state.budget - sponsorPenalty) * 10) / 10;
            state.sponsorDeal = null;
            state.pendingEvent = null;
            state.scoutMissions = [];
            state.unhappy = [];
            state.fans = Math.round((state.fans + 60) / 2);
            if (team) {
              state.missions = generateMissions(
                state.seed,
                state.season,
                team,
                TEAMS_BY_LEAGUE[state.leagueId] ?? [],
                scheduleOf(state.leagueId).length,
              );
              state.cup = createCup(
                state.seed,
                TEAMS_BY_LEAGUE[state.leagueId] ?? [],
                state.teamId,
              );
              state.pendingCup = false;
            }
            rebuildWorld();
            persist();
            renderHub('table');
          },
        },
      }),
      h('button', {
        class: 'btn',
        text: '换一支球队',
        on: {
          click: () => {
            clearActiveSave();
            state = null;
            renderSetup();
          },
        },
      }),
    ]),
  );
}

/* ------------------------------------------------------------------ */
/* 启动                                                                */
/* ------------------------------------------------------------------ */

// 调试入口：?team=real-madrid 直接开局；再加 &match=1 直接进第一场
const params = new URLSearchParams(location.search);
const demoTeam = params.get('team');

const rogueTeamParam = params.get('rogue');
const scenarioParam = params.get('scenario');

if (scenarioParam) {
  rebuildWorld();
  playScenario(scenarioParam);
} else if (params.get('scenarios') === '1') {
  renderScenarioList();
} else if (rogueTeamParam && teamById.has(rogueTeamParam)) {
  rebuildWorld();
  startRogue(rogueTeamParam);
  if (params.get('play') === '1') playRogueMatch();
} else if (demoTeam && teamById.has(demoTeam)) {
  const tab = params.get('tab');
  const initialTab =
    tab === 'fixtures' ||
    tab === 'squad' ||
    tab === 'scorers' ||
    tab === 'table' ||
    tab === 'mission' ||
    tab === 'cup' ||
    tab === 'europe' ||
    tab === 'history' ||
    tab === 'schedule' ||
    tab === 'tactics' ||
    tab === 'lineup' ||
    tab === 'prep' ||
    tab === 'training' ||
    tab === 'transfers'
      ? tab
      : 'table';
  startNewGame(demoTeam, initialTab);
  applyTacticsParams();
  maybeShowOnboarding();

  if (params.get('buy') === '1' && state) {
    const team = teamById.get(state.teamId);
    const candidates = marketList().filter(
      (player) => askingFor(player).price <= (state?.budget ?? 0) * 0.5 && transferInterest(player, clubAppeal()) !== 'refuse',
    );
    const target = candidates[candidates.length - 1];
    if (target) completeSign(target, askingFor(target).price, playerWage(target));
  }
  if (params.get('sell') === '1' && state) {
    const squad = [...mySquad()].sort((a, b) => playerValue(a) - playerValue(b));
    if (squad.length > 16) sellPlayer(squad[0]);
  }
  const roundsParam = params.get('rounds');
  if (roundsParam) {
    fastForward(Number(roundsParam));
    if (params.get('cupdebug') === '1' && state?.cup) {
      state.round = CUP_CHECKPOINTS[state.cup.stage];
      advanceCup(false);
    }
    if (params.get('europedebug') === '1' && state?.europe) {
      state.round = EUROPE_CHECKPOINTS[state.europe.stage];
      advanceCompetition(state.europe, 'pendingEurope', false);
      advanceCompetition(state.europa, 'pendingEuropa', false);
      advanceCompetition(state.conference, 'pendingConference', false);
    }
  }

  if (params.get('dump') === '1' && state) {
    const additions = Object.fromEntries(
      Object.entries(state.worldAdditions)
        .filter(([, list]) => list.length > 0)
        .map(([id, list]) => {
          const present = squadById.get(id) ?? [];
          return [
            teamById.get(id)?.short ?? id,
            list.map((player) => ({ name: player.name, inSquad: present.some((item) => item.id === player.id) })),
          ];
        }),
    );
    clear();
    app.append(
      h('pre', {
        class: 'mono small',
        text: JSON.stringify(
          {
            team: state.teamId,
            budget: state.budget,
            squadSize: mySquad().length,
            transfersIn: state.transfersIn.map((player) => player.name),
            worldAdditions: additions,
            aiTransfers: Object.fromEntries(
              Object.entries(state.worldRemovals)
                .filter(([, ids]) => ids.length > 0)
                .map(([id, ids]) => [teamById.get(id)?.short ?? id, ids.length]),
            ),
            leagueSizes: Object.fromEntries(
              (TEAMS_BY_LEAGUE[state.leagueId] ?? []).map((team) => [team.short, squadById.get(team.id)?.length ?? 0]),
            ),
            minCondition: Math.min(
              100,
              ...Object.values(state.condition),
            ),
          },
          null,
          2,
        ),
      }),
    );
  } else if (roundsParam) {
    if (params.get('playeurope') === '1' && state?.pendingEurope) {
      playCompetition(state.europe, 'pendingEurope');
    } else if (params.get('playeuropa') === '1' && state?.pendingEuropa) {
      playCompetition(state.europa, 'pendingEuropa');
    } else if (params.get('playconference') === '1' && state?.pendingConference) {
      playCompetition(state.conference, 'pendingConference');
    } else if (params.get('playcup') === '1' && state?.pendingCup) {
      playCupMatch();
    } else {
      renderHub(initialTab);
    }
  } else if (params.get('match') === '1') {
    const fixture = scheduleOf(demoTeam ? (teamById.get(demoTeam)?.leagueId ?? 'laliga') : 'laliga')[0].find(
      (pair) => pair[0] === demoTeam || pair[1] === demoTeam,
    );
    if (fixture) startMatch(fixture[0], fixture[1]);
  } else {
    renderHub(initialTab);
  }
} else {
  const leagueParam = params.get('league');
  if (leagueParam && LEAGUE_BY_ID.has(leagueParam)) setupLeague = leagueParam;
  state = loadSave();
  if (state) {
    rebuildWorld();
    renderHub('table');
  } else {
    renderSetup();
  }
}

// 调试：&menu=1 / &help=1 直接打开对应弹窗
if (params.get('menu') === '1') {
  setTimeout(() => openGameMenu(), 300);
}
if (params.get('help') === '1') {
  setTimeout(() => openHelp(), 300);
}

// 调试：&onboard=1 / &settings=1 直接打开对应弹窗
if (params.get('onboard') === '1') {
  setTimeout(() => openOnboarding(), 300);
}
if (params.get('settings') === '1') {
  setTimeout(() => openSettings(), 300);
}

