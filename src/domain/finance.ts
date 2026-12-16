/**
 * 转会分期：首付 1/3，剩余分 2 个赛季付清。
 * 返回的 perSeason 是之后每个赛季的支出。
 */
export interface InstallmentPlan {
  down: number;
  perSeason: number;
  seasonsLeft: number;
}

export function installmentPlan(fee: number): InstallmentPlan {
  const down = Math.round((fee / 3) * 10) / 10;
  const remaining = Math.round((fee - down) * 10) / 10;
  const seasonsLeft = 2;
  const perSeason = Math.round((remaining / seasonsLeft) * 10) / 10;
  return { down, perSeason, seasonsLeft };
}
