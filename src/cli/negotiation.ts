import { createNegotiation, evaluateOffer } from '../domain/negotiation.ts';

/**
 * 砍价验证：
 *   node src/cli/negotiation.ts
 *
 * 用同一个要价跑几组谈判，确认：
 * 1. 底价确实低于要价，存在砍价空间
 * 2. 每轮还价会往下走
 * 3. 报到还价就能成交，成交价低于要价
 * 4. 报太低会直接谈崩
 */

const ask = 100;

console.log(`要价 ${ask}\n`);

for (const seed of ['deal-a', 'deal-b', 'deal-c']) {
  let state = createNegotiation(ask, seed, false);
  console.log(`【谈判 ${seed}】隐藏底价 ${state.floor}`);
  for (const offer of [86, 90, 93]) {
    const result = evaluateOffer(state, ask, offer);
    state = result.state;
    if (result.kind === 'accept') {
      console.log(`  报价 ${offer} → 成交 ${result.price}（比要价省 ${Math.round((ask - result.price) * 10) / 10}）`);
      break;
    }
    if (result.kind === 'counter') {
      console.log(`  报价 ${offer} → 对方还价 ${result.price}`);
      continue;
    }
    console.log(`  报价 ${offer} → ${result.reason === 'lowball' ? '谈崩（报价太低）' : '对方关闭谈判（三轮未果）'}`);
    break;
  }
}

// 报到对方还价，应该立刻成交
{
  let state = createNegotiation(ask, 'deal-accept', false);
  const first = evaluateOffer(state, ask, 85);
  state = first.state;
  const counter = first.kind === 'counter' ? first.price : 0;
  const second = evaluateOffer(state, ask, counter);
  console.log(`\n【接受还价】报价 85 → 还价 ${counter} → 接受 → ${second.kind === 'accept' ? `成交 ${second.price}` : '未成交'}`);
}

// 低球应该谈崩
{
  const state = createNegotiation(ask, 'deal-low', false);
  const result = evaluateOffer(state, ask, 50);
  console.log(`【低球】报价 50 → ${result.kind === 'reject' ? (result.reason === 'lowball' ? '谈崩' : '关闭') : '意外成交'}`);
}
