/**
 * 文字解说。
 *
 * 原则：
 * - 同一个判定要有多种说法，否则一场比赛里重复两次就出戏
 * - 模板按“进攻类型”分，直塞和头球说出来的话应该不一样
 * - 全部为纯函数，好测也好改
 */

export type AttackKind = 'counter' | 'through' | 'cross' | 'longshot' | 'setpiece' | 'penalty';

export interface ShotContext {
  minute: number;
  teamName: string;
  opponentName: string;
  scorer: string;
  assist?: string;
  keeper: string;
  kind: AttackKind;
}

function pick<T>(rand: () => number, items: T[]): T {
  return items[Math.min(items.length - 1, Math.floor(rand() * items.length))];
}

function scoreLine(ctx: ShotContext, home: number, away: number): string {
  return `${ctx.teamName} ${home}-${away} ${ctx.opponentName}`;
}

export function goalText(ctx: ShotContext, rand: () => number, home: number, away: number): string {
  const { scorer, keeper, teamName } = ctx;
  const assistName = ctx.assist ?? '队友';
  const openers: Record<AttackKind, string[]> = {
    counter: [
      `${scorer}断球后一路推进，单刀面对${keeper}冷静推射破门！`,
      `反击！${scorer}甩开回追的后卫，低射入网！`,
      `${scorer}在快速反击中抢点得手，皮球应声入网！`,
    ],
    through: [
      `${assistName}送出直塞打穿防线，${scorer}反越位成功，推射远角得手！`,
      `${assistName}的手术刀直传，${scorer}插上单刀破门！`,
      `${scorer}接到${assistName}的穿透性传球，冷静挑过${keeper}！`,
    ],
    cross: [
      `${assistName}右路弧线传中，${scorer}高高跃起头球破门！`,
      `${assistName}下底传中，${scorer}前点一蹭，球进了！`,
      `${assistName}左路起球，${scorer}力压后卫头槌入网！`,
    ],
    longshot: [
      `${scorer}在禁区外突然起脚，皮球直挂死角！`,
      `${scorer}远射！球打在门柱内侧弹进网窝！`,
      `${scorer}扣过防守球员后一脚世界波，${keeper}毫无办法！`,
    ],
    setpiece: [
      `角球开出，${scorer}在门前混战中捅射破门！`,
      `${assistName}开出任意球，${scorer}抢点头球得手！`,
      `战术角球配合，${scorer}近距离推射入网！`,
    ],
    penalty: [
      `${scorer}站在点球点前，骗过${keeper}，稳稳罚进！`,
      `${scorer}主罚点球，大力抽射中路得手！`,
      `点球！${scorer}冷静推射死角，球进了！`,
    ],
  };
  const body = pick(rand, openers[ctx.kind]);
  return `${body}${scoreLine(ctx, home, away)}`;
}

export function saveText(ctx: ShotContext, rand: () => number): string {
  const { scorer, keeper, teamName } = ctx;
  return pick(rand, [
    `${scorer}的射门被${keeper}飞身扑出！`,
    `${keeper}反应神速，用指尖把${scorer}的射门托出横梁。`,
    `${scorer}近距离打门，${keeper}封住角度！`,
    `${keeper}出击果断，化解了${teamName}这次进攻。`,
  ]);
}

export function missText(ctx: ShotContext, rand: () => number): string {
  const { scorer, teamName } = ctx;
  return pick(rand, [
    `${scorer}的射门高出横梁。`,
    `${scorer}打门偏出立柱，${teamName}错失良机。`,
    `${scorer}面对空当却把球打飞了！`,
    `${scorer}的射门擦着门柱飞出底线。`,
  ]);
}

export function cornerText(ctx: ShotContext, rand: () => number): string {
  const { teamName, assist } = ctx;
  return pick(rand, [
    `${teamName}获得角球。`,
    `${assist ?? teamName}的传中被挡出底线，角球。`,
    `球出了底线，${teamName}赢得一个角球。`,
  ]);
}

export function cardText(player: string, rand: () => number): string {
  return pick(rand, [
    `${player}铲球动作过大，吃到一张黄牌。`,
    `${player}战术犯规，主裁判出示黄牌。`,
    `${player}与对手发生争执，被警告。`,
  ]);
}

export function halftimeText(homeName: string, awayName: string, home: number, away: number): string {
  return `半场结束，${homeName} ${home}-${away} ${awayName}。`;
}

export function fulltimeText(homeName: string, awayName: string, home: number, away: number): string {
  return `终场哨响，${homeName} ${home}-${away} ${awayName}。`;
}

export function kickoffText(homeName: string, awayName: string): string {
  return `${homeName} 对阵 ${awayName}，比赛开始！`;
}
