/**
 * 情景挑战：复刻残局，按结果给 1–3 星。
 *
 * 比分和分钟都是从真实局面里截出来的，玩家要做的是“剩下这点时间怎么翻”。
 */

export interface Scenario {
  id: string;
  name: string;
  description: string;
  teamId: string;
  opponentId: string;
  home: boolean;
  minute: number;
  homeGoals: number;
  awayGoals: number;
  sentOffTeamId?: string;
  objective: 'win' | 'draw';
  objectiveText: string;
}

export const SCENARIOS: Scenario[] = [
  {
    id: 'miracle',
    name: '半场落后',
    description: '客场对巴萨，半场 1-2 落后。剩下的 45 分钟，至少要扳平。',
    teamId: 'real-madrid',
    opponentId: 'barcelona',
    home: false,
    minute: 45,
    homeGoals: 2,
    awayGoals: 1,
    objective: 'draw',
    objectiveText: '至少扳平',
  },
  {
    id: 'ten-men',
    name: '10 人应战',
    description: '开场 30 分钟就被罚下一名中卫，还一球落后，剩下的时间要扛住。',
    teamId: 'atletico',
    opponentId: 'barcelona',
    home: true,
    minute: 30,
    homeGoals: 0,
    awayGoals: 1,
    sentOffTeamId: 'atletico',
    objective: 'draw',
    objectiveText: '不输球',
  },
  {
    id: 'hold-on',
    name: '最后 10 分钟',
    description: '主场 1-0 领先皇马，比赛还剩 10 分钟，守住这三分。',
    teamId: 'athletic',
    opponentId: 'real-madrid',
    home: true,
    minute: 80,
    homeGoals: 1,
    awayGoals: 0,
    objective: 'win',
    objectiveText: '赢下比赛',
  },
  {
    id: 'upset',
    name: '以弱抗强',
    description: '主场对皇马，半场 0-1 落后。没人看好你，但至少拿一分。',
    teamId: 'espanyol',
    opponentId: 'real-madrid',
    home: true,
    minute: 45,
    homeGoals: 0,
    awayGoals: 1,
    objective: 'draw',
    objectiveText: '至少扳平',
  },
];

export function gradeScenario(scenario: Scenario, scored: number, conceded: number): number {
  const diff = scored - conceded;

  if (scenario.objective === 'draw') {
    if (diff > 0) return 3;
    if (diff === 0) return 2;
    return diff === -1 ? 1 : 0;
  }

  // 目标是赢球：赢 2 球以上 3 星，赢 1 球 2 星，平局 1 星
  if (diff >= 2) return 3;
  if (diff === 1) return 2;
  return diff === 0 ? 1 : 0;
}

export function starsText(stars: number): string {
  return '★'.repeat(stars) + '☆'.repeat(Math.max(0, 3 - stars));
}
