/**
 * 领域模型：只描述“游戏世界是什么”，不含任何规则与计算。
 */

/** 10 个位置。与真实足球的位置分组对应，便于以后做阵型适配。 */
export type Position =
  | 'GK'
  | 'CB'
  | 'LB'
  | 'RB'
  | 'DM'
  | 'CM'
  | 'AM'
  | 'LW'
  | 'RW'
  | 'ST';

/** 10 项能力值，0-99。所有位置共用同一套属性，靠权重表区分重要程度。 */
export type AttributeKey =
  | 'pace'
  | 'strength'
  | 'stamina'
  | 'technique'
  | 'passing'
  | 'finishing'
  | 'defending'
  | 'positioning'
  | 'vision'
  | 'decisions';

export type Attributes = Record<AttributeKey, number>;

export const ATTRIBUTE_KEYS: AttributeKey[] = [
  'pace',
  'strength',
  'stamina',
  'technique',
  'passing',
  'finishing',
  'defending',
  'positioning',
  'vision',
  'decisions',
];

/** 属性的中文名，界面和报告共用。 */
export const ATTRIBUTE_LABELS: Record<AttributeKey, string> = {
  pace: '速度',
  strength: '力量',
  stamina: '体能',
  technique: '技术',
  passing: '传球',
  finishing: '射门',
  defending: '防守',
  positioning: '站位',
  vision: '视野',
  decisions: '决断',
};

/** 位置的短标签。 */
export const POSITION_LABELS: Record<Position, string> = {
  GK: '门将',
  CB: '中卫',
  LB: '左后卫',
  RB: '右后卫',
  DM: '后腰',
  CM: '中场',
  AM: '前腰',
  LW: '左边锋',
  RW: '右边锋',
  ST: '前锋',
};

/** 俱乐部：只有身份信息和“俱乐部强度基准”，不含球员。 */
export interface Team {
  id: string;
  /** 所属联赛 id（pl / laliga / seriea / bundesliga / ligue1） */
  leagueId: string;
  name: string;
  short: string;
  city: string;
  stadium: string;
  colors: [string, string];
  strength: number;
}

/** 名单原始数据：只记录真实信息，属性由生成器推导，方便随时替换名单。 */
export interface PlayerSeed {
  name: string;
  position: Position;
  age: number;
}

export interface Player {
  id: string;
  name: string;
  position: Position;
  age: number;
  teamId: string;
  attributes: Attributes;
  overall: number;
}

export interface TeamWithSquad extends Team {
  players: Player[];
}

/** 一场比赛的比分与进球者（赛季汇总用，轻量）。 */
export interface MatchResult {
  round: number;
  homeId: string;
  awayId: string;
  homeGoals: number;
  awayGoals: number;
  homeXg: number;
  awayXg: number;
  scorers: { playerId: string; teamId: string; minute: number }[];
}

export interface TableRow {
  teamId: string;
  played: number;
  won: number;
  drawn: number;
  lost: number;
  goalsFor: number;
  goalsAgainst: number;
  points: number;
}

export interface SeasonResult {
  season: number;
  matches: MatchResult[];
  table: TableRow[];
  scorers: Map<string, number>;
}

/* ------------------------------------------------------------------ */
/* 事件化比赛模型                                                      */
/* ------------------------------------------------------------------ */

export type MatchEventType =
  | 'kickoff'
  | 'goal'
  | 'save'
  | 'miss'
  | 'corner'
  | 'card'
  | 'injury'
  | 'red'
  | 'var'
  | 'substitution'
  | 'halftime'
  | 'fulltime';

/** 战术板坐标：0-1，进攻方向固定从左到右。 */
export interface PitchPoint {
  x: number;
  y: number;
}

export interface ScenePlayer {
  teamId: string;
  role: 'attacker' | 'defender' | 'keeper' | 'ball';
  x: number;
  y: number;
}

/** 2D 关键镜头的描述：球的轨迹 + 球员点位。 */
export interface MatchScene {
  kind: 'counter' | 'through' | 'cross' | 'longshot' | 'setpiece';
  ballPath: PitchPoint[];
  players: ScenePlayer[];
  shot: PitchPoint;
}

export interface MatchEvent {
  minute: number;
  type: MatchEventType;
  teamId?: string;
  playerId?: string;
  assistId?: string;
  xg?: number;
  /** 文字解说。批量模拟时为省略以提速 */
  text?: string;
  scene?: MatchScene;
}

export interface MatchStats {
  /** 控球率百分比，[主队, 客队]，合计 100 */
  possession: [number, number];
  shots: [number, number];
  onTarget: [number, number];
  xg: [number, number];
  corners: [number, number];
  cards: [number, number];
  saves: [number, number];
}

export interface DetailedMatch {
  homeId: string;
  awayId: string;
  homeGoals: number;
  awayGoals: number;
  events: MatchEvent[];
  stats: MatchStats;
  lineups: { home: string[]; away: string[] };
}
