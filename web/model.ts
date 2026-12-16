import type { Player } from '../src/domain/types.ts';
import type { TrainingFocus } from '../src/engine/training.ts';
import type { NegotiationState } from '../src/domain/negotiation.ts';
import type { Mission } from '../src/domain/missions.ts';
import type { CupState } from '../src/domain/cup.ts';
import type { EuropeState } from '../src/domain/europe.ts';
import type { ClubEvent, SponsorClause } from '../src/domain/events.ts';

/** 比赛日采用的分析师方案 */
export interface MatchPlan {
  round: number;
  picks: string[];
  /** 是否采用了分析师建议 */
  trusted?: boolean;
  /** 分析师判断是否错误 */
  wrong?: boolean;
  /** 预测首发 id，用于赛后复盘 */
  predictedIds?: string[];
  /** 预测打法 */
  predictedStyle?: string;
  /** 采用的分析师 */
  analystId?: string;
}

/** 提前派出的分析师任务 */
export interface ScoutMission {
  analystId: string;
  /** 目标轮次（0 基） */
  round: number;
  opponentId: string;
}

export interface SponsorContract {
  id: string;
  name: string;
  fixed: number;
  bonusType: 'none' | 'position' | 'goals';
  /** 签约赛季 */
  season: number;
}

/** 完整存档结构 */
export interface SaveState {
  version: number;
  leagueId: string;
  teamId: string;
  season: number;
  seed: number;
  round: number;
  results: {
    round: number;
    homeId: string;
    awayId: string;
    homeGoals: number;
    awayGoals: number;
  }[];
  tactics: import('../src/domain/tactics.ts').Tactics;
  lineup: string[] | null;
  budget: number;
  wageBudget: number;
  negotiations: Record<string, NegotiationState>;
  /** 本轮针对性备战（只对下一场有效） */
  plan: MatchPlan | null;
  /** 本赛季的董事会任务 */
  missions: Mission[];
  /** 国内杯赛 */
  cup: CupState | null;
  /** 欧战（欧冠） */
  europe: EuropeState | null;
  /** 欧联杯 */
  europa: EuropeState | null;
  /** 欧协联 */
  conference: EuropeState | null;
  /** 是否有一场欧战在等玩家 */
  pendingEurope: boolean;
  /** 是否有一场欧联在等玩家 */
  pendingEuropa: boolean;
  /** 是否有一场欧协联在等玩家 */
  pendingConference: boolean;
  /** 上赛季五大联赛最终排名（队 id 顺序） */
  worldTables: Record<string, string[]>;
  /** 是否有一场杯赛在等玩家 */
  pendingCup: boolean;
  training: TrainingFocus;
  /** 球员体能 0-100 */
  condition: Record<string, number>;
  /** 训练带来的属性变化（整体覆盖） */
  playerEdits: Record<string, Player['attributes']>;
  /** 已经离开原队的球员 id */
  transfersOut: string[];
  /** 买进来的球员（完整对象） */
  transfersIn: Player[];
  /** 其他俱乐部收到的球员（用户卖出或 AI 交易） */
  worldAdditions: Record<string, Player[]>;
  /** 其他俱乐部被拿走的球员 id（AI 交易） */
  worldRemovals: Record<string, string[]>;
  /** 转会记录：和哪家俱乐部做的交易 */
  transferLog: {
    season: number;
    round: number;
    incoming: boolean;
    player: string;
    club: string;
    fee: number;
  }[];
  /** 提前派出的分析师任务 */
  scoutMissions: ScoutMission[];
  /** 雇佣中的分析师 id */
  analysts: string[];
  /** 最近几轮的针对指令，用于 AI 反制 */
  planHistory: { round: number; picks: string[] }[];
  /** 分析师战绩 */
  analystRep: Record<string, { correct: number; wrong: number; streak: number }>;
  /** 球员合同到期赛季 */
  contracts: Record<string, number>;
  /** 自由球员 */
  freeAgents: Player[];
  /** 青训营球员 */
  youth: Player[];
  /** 年轻球员潜力上限（能力评分） */
  potential: Record<string, number>;
  /** 上一场球员评分 */
  lastRatings: Record<string, number>;
  /** 上一场最佳球员 */
  lastMotm: string | null;
  /** 伤病剩余周数 */
  injuries: Record<string, number>;
  /** 伤病类型 */
  injuryTypes: Record<string, string>;
  /** 连续首发场次（负荷） */
  matchLoad: Record<string, number>;
  /** 黄牌累计 */
  yellows: Record<string, number>;
  /** 停赛剩余场次 */
  suspensions: Record<string, number>;
  /** 球队士气 0-100 */
  morale: number;
  /** 球迷支持度 0-100 */
  fans: number;
  /** 等待处理的俱乐部事件 */
  pendingEvent: ClubEvent | null;
  /** 赞助合同里的惩罚条款 */
  sponsorDeal: SponsorClause | null;
  /** 想离队的球员 */
  unhappy: string[];
  /** 董事会信心 0-100 */
  boardConfidence: number;
  /** 本赛季收入明细（百万欧元） */
  finances: { gate: number; prize: number; sponsor: number; installments: number };
  /** 尚未付清的转会分期 */
  installments: {
    player: string;
    club: string;
    perSeason: number;
    seasonsLeft: number;
  }[];
  /** 本赛季赞助合同 */
  sponsor: SponsorContract | null;
  /** 是否已被中途解雇 */
  sacked: boolean;
  /** 历届赛季记录 */
  history: { season: number; position: number; points: number; champion: string }[];
  /** 队史纪录 */
  records: {
    biggestWin: { margin: number; text: string; season: number } | null;
    longestStreak: number;
    topScorer: { name: string; goals: number; season: number } | null;
  };
  /** 已解锁成就：id → 赛季 */
  achievements: Record<string, number>;
  /** 本赛季球员进球数 */
  seasonGoals: Record<string, number>;
  /** 伤病历史（最近 50 条） */
  injuryHistory: {
    playerId: string;
    name: string;
    type: string;
    weeks: number;
    season: number;
    round: number;
  }[];
  /** 设施等级：训练场 / 医疗中心 / 球场 / 青训营 */
  facilities: { training: number; medical: number; stadium: number; youth: number };
  /** 本赛季租借来的球员 */
  loans: { playerId: string; name: string; parentId: string; untilSeason: number }[];
  /** 主教练声望 0-100，影响球员是否愿意加盟 */
  managerReputation: number;
}

/** 情报分析师：等级越高，报告越准，周薪也越贵 */
export const ANALYSTS = [
  { id: 'analyst-1', name: '马丁', skill: 1, wage: 0.1 },
  { id: 'analyst-2', name: '罗德里格斯', skill: 2, wage: 0.2 },
  { id: 'analyst-3', name: '陈', skill: 3, wage: 0.35 },
];
