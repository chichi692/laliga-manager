import { eventForStreak, lockerEvent } from '../domain/events.ts';

/**
 * 俱乐部事件触发验证：
 *   node src/cli/events.ts
 */

const cases: { label: string; params: Parameters<typeof eventForStreak> }[] = [
  { label: '两连胜（不该触发）', params: ['win', 2, 42, 10, 80, false] },
  { label: '三连胜（应触发赞助，约 60%）', params: ['win', 3, 42, 10, 80, false] },
  { label: '三连败（应触发抗议）', params: ['loss', 3, 42, 10, 80, false] },
  { label: '已有赞助合同（不再触发）', params: ['win', 3, 42, 10, 80, true] },
  { label: '三连平（不触发）', params: ['draw', 3, 42, 10, 80, false] },
];

for (const item of cases) {
  const event = eventForStreak(...item.params);
  console.log(`${item.label} → ${event ? event.kind : '无事件'}`);
}

// 统计赞助触发率
let sponsorCount = 0;
let protestCount = 0;
for (let seed = 0; seed < 1000; seed++) {
  if (eventForStreak('win', 3, seed, 10, 80, false)) sponsorCount += 1;
  if (eventForStreak('loss', 3, seed, 10, 80, false)) protestCount += 1;
}
console.log(`\n1000 次三连胜中触发赞助：${sponsorCount} 次（约 ${(sponsorCount / 10).toFixed(0)}%）`);
console.log(`1000 次三连败中触发抗议：${protestCount} 次`);

// 更衣室三种模板
console.log('\n更衣室事件模板：');
for (const seed of [0, 1, 2]) {
  const event = lockerEvent(10, 'player-x', '某球员', seed);
  console.log(`  ${event.title} → ${event.options.map((option) => option.label).join(' / ')}`);
}
