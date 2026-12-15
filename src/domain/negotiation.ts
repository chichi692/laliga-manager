import { seededRandom } from './rng.ts';

/**
 * 转会谈判。
 *
 * 卖家有一个隐藏底价（约为要价的 80%–94%），谈判过程：
 * - 报到要价：成交
 * - 报到上次还价或更高：成交
 * - 高于底价：对方还价，每谈一轮让步一次
 * - 低于底价但接近：给一个保底还价
 * - 差太远：谈崩
 * - 谈满三轮还没成：对方关闭谈判
 *
 * 所以砍价是真的能让价格往下走，但砍太狠会直接失去目标。
 */

export interface NegotiationState {
  /** 隐藏底价 */
  floor: number;
  /** 对方最近一次还价，0 表示还没有 */
  counter: number;
  /** 已经谈了几轮 */
  rounds: number;
  /** 是否已谈崩 */
  dead: boolean;
}

export type OfferResult =
  | { kind: 'accept'; price: number; state: NegotiationState }
  | { kind: 'counter'; price: number; state: NegotiationState }
  | { kind: 'reject'; reason: 'closed' | 'lowball'; state: NegotiationState };

function round1(value: number): number {
  return Math.round(value * 10) / 10;
}

export function createNegotiation(ask: number, seed: string, stubborn: boolean): NegotiationState {
  const noise = seededRandom(seed)();
  const factor = Math.min(0.97, 0.8 + noise * 0.14 + (stubborn ? 0.04 : 0));
  return { floor: round1(ask * factor), counter: 0, rounds: 0, dead: false };
}

export function evaluateOffer(state: NegotiationState, ask: number, offer: number): OfferResult {
  if (state.dead) return { kind: 'reject', reason: 'closed', state };

  const next: NegotiationState = { ...state };

  // 满足要价，或满足对方上一轮还价
  if (offer >= ask || (next.counter > 0 && offer >= next.counter)) {
    return { kind: 'accept', price: round1(Math.min(offer, ask)), state: next };
  }

  // 已经非常接近要价，对方不再磨
  if (offer >= ask * 0.97) {
    return { kind: 'accept', price: round1(offer), state: next };
  }

  // 高于底价：先算这一轮还价；只要你的报价不低于它，立刻成交
  if (offer >= next.floor) {
    next.rounds += 1;
    const ratio = Math.max(0.12, 0.6 - next.rounds * 0.18);
    const proposed = Math.max(next.floor, round1(next.floor + (ask - next.floor) * ratio));
    next.counter = next.counter > 0 ? Math.min(next.counter, proposed) : proposed;
    if (offer >= next.counter) {
      return { kind: 'accept', price: round1(offer), state: next };
    }
    if (next.rounds >= 3) {
      next.dead = true;
      return { kind: 'reject', reason: 'closed', state: next };
    }
    return { kind: 'counter', price: next.counter, state: next };
  }

  // 低于底价但不算离谱：给一个保底还价
  if (offer >= next.floor * 0.92) {
    next.rounds += 1;
    next.counter = round1(next.floor * 1.02);
    return { kind: 'counter', price: next.counter, state: next };
  }

  next.dead = true;
  return { kind: 'reject', reason: 'lowball', state: next };
}
