import { h, toast } from './dom.ts';
import { formatMoney, playerValue, playerWage } from '../src/data/value.ts';
import { seededRandom } from '../src/domain/rng.ts';
import type { Player, Team } from '../src/domain/types.ts';
import type { SaveState } from './model.ts';

/**
 * 合同与自由球员：续约、签自由身、相关界面区块。
 * 通过 configureContracts 注入主存档与刷新入口。
 */
interface ContractsContext {
  getState: () => SaveState | null;
  teamById: Map<string, Team>;
  mySquad: () => Player[];
  wageBill: () => number;
  wageBudget: () => number;
  contractEnd: (player: Player) => number;
  persist: () => void;
  rebuildWorld: () => void;
  renderHub: (tab: 'transfers' | 'squad') => void;
}

let ctx: ContractsContext;

export function configureContracts(next: ContractsContext): void {
  ctx = next;
}

/** 签下自由球员：只付工资，没有转会费 */
export function signFreeAgent(player: Player): void {
  const state = ctx.getState();
  if (!state) return;
  if (ctx.mySquad().length >= 26) {
    toast('阵容已满（26 人）');
    return;
  }
  const wage = playerWage(player);
  if (ctx.wageBill() + wage > ctx.wageBudget()) {
    toast('工资空间不足');
    return;
  }
  const index = state.freeAgents.findIndex((item) => item.id === player.id);
  if (index < 0) return;
  state.freeAgents.splice(index, 1);
  state.transfersIn.push({ ...player, teamId: state.teamId });
  state.contracts[player.id] = state.season + 3;
  state.transferLog.unshift({
    season: state.season,
    round: state.round,
    incoming: true,
    player: player.name,
    club: '自由身',
    fee: 0,
  });
  ctx.rebuildWorld();
  ctx.persist();
  toast(`签下自由球员 ${player.name}，年薪 ${formatMoney(wage)}`);
  ctx.renderHub('transfers');
}

/** 续约：付一笔签字费，合同延长 3 年 */
export function renewContract(player: Player): void {
  const state = ctx.getState();
  if (!state) return;
  const fee = Math.round(playerValue(player) * 0.15 * 10) / 10;
  if (state.budget < fee) {
    toast(`预算不足，签字费需要 ${formatMoney(fee)}`);
    return;
  }
  const team = ctx.teamById.get(state.teamId);
  const rand = seededRandom(`renew:${player.id}:${state.season}`);
  const chance = Math.max(
    0.25,
    Math.min(0.95, 0.45 + ((team?.strength ?? 70) - player.overall) * 0.04 + state.morale / 300),
  );
  if (rand() > chance) {
    toast(`${player.name} 拒绝了续约`);
    return;
  }
  state.budget = Math.round((state.budget - fee) * 10) / 10;
  state.contracts[player.id] = state.season + 3;
  ctx.persist();
  toast(`${player.name} 续约 3 年，签字费 ${formatMoney(fee)}`);
  ctx.renderHub('squad');
}

/** 转会页里的「合同即将到期」和「自由球员」两个区块 */
export function renderContractSections(panel: HTMLElement): void {
  const state = ctx.getState();
  if (!state) return;

  const expiring = ctx
    .mySquad()
    .filter((player) => ctx.contractEnd(player) <= state.season + 1)
    .sort((a, b) => b.overall - a.overall);

  if (expiring.length > 0) {
    const box = h('div', { class: 'contract-box' }, [
      h('div', { class: 'card-title', text: '合同即将到期' }),
      h('div', { class: 'muted small', text: '到期前不续约，赛季结束后会自由离队。' }),
    ]);
    for (const player of expiring) {
      const end = ctx.contractEnd(player);
      const fee = Math.round(playerValue(player) * 0.15 * 10) / 10;
      box.append(
        h('div', { class: 'contract-row' }, [
          h('span', { class: 'contract-name', text: player.name }),
          h('span', {
            class: 'muted small',
            text: `${player.position} ${Math.round(player.overall)} · ${end - state.season} 年后到期`,
          }),
          h('span', { class: 'contract-fee', text: `签字费 ${formatMoney(fee)}` }),
          h('button', {
            class: 'btn btn-sm',
            text: '续约 3 年',
            on: { click: () => renewContract(player) },
          }),
        ]),
      );
    }
    panel.append(box);
  }

  if (state.freeAgents.length > 0) {
    const box = h('div', { class: 'contract-box' }, [
      h('div', { class: 'card-title', text: '自由球员' }),
      h('div', { class: 'muted small', text: '免转会费，只占工资空间。' }),
    ]);
    for (const player of [...state.freeAgents].sort((a, b) => b.overall - a.overall).slice(0, 8)) {
      box.append(
        h('div', { class: 'contract-row' }, [
          h('span', { class: 'contract-name', text: player.name }),
          h('span', {
            class: 'muted small',
            text: `${player.position} ${Math.round(player.overall)} · ${player.age} 岁`,
          }),
          h('span', { class: 'contract-fee', text: `年薪 ${formatMoney(playerWage(player))}` }),
          h('button', {
            class: 'btn btn-sm',
            text: '签下',
            on: { click: () => signFreeAgent(player) },
          }),
        ]),
      );
    }
    panel.append(box);
  }
}
