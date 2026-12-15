import { h } from './dom.ts';
import { SCENARIOS, gradeScenario, starsText } from '../src/domain/scenarios.ts';
import type { Scenario } from '../src/domain/scenarios.ts';
import { createMatch, finishMatch, playMinutes } from '../src/engine/match-sim.ts';
import type { DetailedMatch } from '../src/engine/match-sim.ts';
import { seededRandom } from '../src/domain/rng.ts';
import type { Player, Team } from '../src/domain/types.ts';

/**
 * 情景挑战：复刻残局，按结果给 1–3 星。
 * 通过 configureScenarios 注入球队/阵容与返回入口。
 */
interface ScenarioContext {
  teamById: Map<string, Team>;
  squad: (teamId: string) => Player[];
  ensureWorld: () => void;
  renderSetup: () => void;
}

let ctx: ScenarioContext;

export function configureScenarios(next: ScenarioContext): void {
  ctx = next;
}

const app = document.getElementById('app');
if (!app) throw new Error('缺少 #app');

const SCENARIO_KEY = 'laliga-manager-scenarios-v1';

function clear(): void {
  app!.replaceChildren();
}

function loadScenarioStars(): Record<string, number> {
  try {
    const raw = localStorage.getItem(SCENARIO_KEY);
    return raw ? (JSON.parse(raw) as Record<string, number>) : {};
  } catch {
    return {};
  }
}

function saveScenarioStars(stars: Record<string, number>): void {
  localStorage.setItem(SCENARIO_KEY, JSON.stringify(stars));
}

export function renderScenarioList(): void {
  clear();
  app!.append(
    h('div', { class: 'hero' }, [
      h('h1', { text: '情景挑战' }),
      h('p', { text: '截取真实残局，看你剩下这点时间能翻出什么' }),
    ]),
  );

  const stars = loadScenarioStars();
  const grid = h('div', { class: 'scenario-grid' });

  for (const scenario of SCENARIOS) {
    const card = h('div', { class: 'card scenario-card' }, [
      h('div', { class: 'card-title', text: scenario.name }),
      h('div', { class: 'muted', text: scenario.description }),
      h('div', { class: 'scenario-meta' }, [
        h('span', { class: 'muted small', text: `目标：${scenario.objectiveText}` }),
        h('span', { class: 'stars', text: starsText(stars[scenario.id] ?? 0) }),
      ]),
      h('button', {
        class: 'btn btn-primary',
        text: '开始挑战',
        on: { click: () => playScenario(scenario.id) },
      }),
    ]);
    grid.append(card);
  }
  app!.append(grid);

  app!.append(
    h('div', { class: 'controls' }, [
      h('button', { class: 'btn', text: '返回', on: { click: () => ctx.renderSetup() } }),
    ]),
  );
}

export function playScenario(id: string): void {
  const scenario = SCENARIOS.find((item) => item.id === id);
  if (!scenario) return;
  ctx.ensureWorld();

  const homeTeamId = scenario.home ? scenario.teamId : scenario.opponentId;
  const awayTeamId = scenario.home ? scenario.opponentId : scenario.teamId;
  const rand = seededRandom(`scenario:${scenario.id}:${Date.now() % 1000000}`);

  const engine = createMatch(
    {
      teamId: homeTeamId,
      teamName: ctx.teamById.get(homeTeamId)?.name ?? homeTeamId,
      players: ctx.squad(homeTeamId),
    },
    {
      teamId: awayTeamId,
      teamName: ctx.teamById.get(awayTeamId)?.name ?? awayTeamId,
      players: ctx.squad(awayTeamId),
    },
    rand,
    true,
    undefined,
    0,
    {
      minute: scenario.minute,
      homeGoals: scenario.homeGoals,
      awayGoals: scenario.awayGoals,
      sentOffTeamId: scenario.sentOffTeamId,
    },
  );

  playMinutes(engine, engine.lastMinute);
  const detail = finishMatch(engine);

  const userIsHome = scenario.home;
  const scored = userIsHome ? detail.homeGoals : detail.awayGoals;
  const conceded = userIsHome ? detail.awayGoals : detail.homeGoals;
  const stars = gradeScenario(scenario, scored, conceded);

  const stored = loadScenarioStars();
  stored[scenario.id] = Math.max(stored[scenario.id] ?? 0, stars);
  saveScenarioStars(stored);

  renderScenarioResult(scenario, detail, stars, stored[scenario.id]);
}

function renderScenarioResult(
  scenario: Scenario,
  detail: DetailedMatch,
  stars: number,
  best: number,
): void {
  clear();
  const homeName = ctx.teamById.get(detail.homeId)?.name ?? detail.homeId;
  const awayName = ctx.teamById.get(detail.awayId)?.name ?? detail.awayId;

  app!.append(
    h('div', { class: 'final-banner' }, [
      h('div', { class: 'muted', text: scenario.name }),
      h('div', { class: 'big', text: `${homeName} ${detail.homeGoals} - ${detail.awayGoals} ${awayName}` }),
      h('div', { class: 'stars', text: starsText(stars) }),
      h('div', { class: 'muted', text: `目标：${scenario.objectiveText} · 最佳成绩 ${starsText(best)}` }),
    ]),
  );

  const goalEvents = detail.events.filter((event) => event.type === 'goal' && event.text);
  if (goalEvents.length > 0) {
    const list = h('div', { class: 'card' }, [h('div', { class: 'card-title', text: '进球' })]);
    for (const event of goalEvents) {
      list.append(
        h('div', { class: 'event goal' }, [
          h('div', { class: 'min', text: `${event.minute}'` }),
          h('div', { text: event.text }),
        ]),
      );
    }
    app!.append(list);
  }

  app!.append(
    h('div', { class: 'controls', style: { justifyContent: 'center' } }, [
      h('button', { class: 'btn btn-primary', text: '再试一次', on: { click: () => playScenario(scenario.id) } }),
      h('button', { class: 'btn', text: '返回列表', on: { click: () => renderScenarioList() } }),
    ]),
  );
}
