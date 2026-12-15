import type { Player } from '../domain/types.ts';

/**
 * 球员身价（单位：百万欧元）。
 * 指数曲线近似现实市场：80 分约 €40M，90 分约 €130M，95 分约 €220M。
 * 年龄只做修正，不改评分。
 */
export function playerValue(player: Player): number {
  const base = Math.pow(2, (player.overall - 60) / 6.2) * 3.8;
  const age = player.age;
  const factor = age <= 21 ? 1.25 : age <= 27 ? 1.2 : age <= 30 ? 0.9 : age <= 33 ? 0.55 : 0.3;
  return Math.max(0.3, Math.round(base * factor * 10) / 10);
}

export function formatMoney(millions: number): string {
  if (millions >= 1000) return `€${(millions / 1000).toFixed(2)}B`;
  if (millions >= 100) return `€${Math.round(millions)}M`;
  if (millions < 1) return `€${Math.round(millions * 1000)}K`;
  return `€${millions.toFixed(1)}M`;
}

/** 买断价：身价上浮 20%；出售价：身价八折。 */
export function askingPrice(player: Player): number {
  return Math.round(playerValue(player) * 1.2 * 10) / 10;
}

export function sellingPrice(player: Player): number {
  return Math.round(playerValue(player) * 0.8 * 10) / 10;
}

/** 俱乐部初始转会预算。 */
export function startingBudget(strength: number): number {
  return Math.round(60 + (strength - 65) * 7);
}

/** 球员年薪（百万欧元），约为身价的 9%。 */
export function playerWage(player: Player): number {
  return Math.max(0.6, Math.round(playerValue(player) * 0.09 * 10) / 10);
}

/** 俱乐部每年可新增的工资空间（百万欧元）。 */
export function wageAllowance(strength: number): number {
  return Math.round((18 + (strength - 60) * 2.5) * 10) / 10;
}

/**
 * 球员加盟意愿：
 * 比球队强太多看不上，强一档会要求加薪，其余正常。
 */
export type TransferInterest = 'willing' | 'hesitant' | 'refuse';

export function transferInterest(player: Player, clubStrength: number): TransferInterest {
  const delta = player.overall - clubStrength;
  if (delta > 8) return 'refuse';
  if (delta > 4) return 'hesitant';
  return 'willing';
}

/** 犹豫的球员会要求更高的工资。 */
export function demandedWage(player: Player, interest: TransferInterest): number {
  const base = playerWage(player);
  return interest === 'hesitant' ? Math.round(base * 1.35 * 10) / 10 : base;
}
