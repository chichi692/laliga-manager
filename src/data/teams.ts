import { TEAMS_BY_LEAGUE } from './leagues.ts';

/**
 * 兼容入口：默认联赛（西甲）的 20 队。
 * 五大联赛的完整数据在 leagues.ts，多联赛逻辑接入后这里会逐步退场。
 */
export const TEAMS = TEAMS_BY_LEAGUE.laliga;

export const TEAM_BY_ID = new Map(TEAMS.map((team) => [team.id, team]));
