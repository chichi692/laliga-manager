import { LEAGUES, TEAMS_BY_LEAGUE } from '../data/leagues.ts';
import { buildSquad } from '../data/build.ts';
import { pickBestXI, rateXI } from '../engine/match.ts';
import { FORMATIONS } from '../domain/tactics.ts';
import { SQUADS } from '../data/squads.ts';

/**
 * 世界规模检查：
 *   node src/cli/world.ts
 *
 * 打印五大联赛各队的首发评分，确认：
 * 1. 96 队都能生成球员（真实名单 + 生成名单）
 * 2. 强弱顺序符合直觉
 * 3. 生成名单的位置结构完整
 */

const slots = FORMATIONS['4-3-3'].slots;
let totalTeams = 0;
let totalPlayers = 0;
let realSquads = 0;

for (const league of LEAGUES) {
  const teams = TEAMS_BY_LEAGUE[league.id] ?? [];
  const rows = teams.map((team) => {
    const players = buildSquad(team);
    const xi = pickBestXI(players, slots);
    const rating = rateXI(xi, undefined);
    const real = Boolean(SQUADS[team.id]);
    if (real) realSquads += 1;
    totalTeams += 1;
    totalPlayers += players.length;
    return {
      team,
      rating: rating.attack + rating.defense,
      attack: rating.attack,
      defense: rating.defense,
      real,
      size: players.length,
    };
  });

  rows.sort((a, b) => b.rating - a.rating);
  console.log(`\n${league.short}（${league.country}） ${teams.length} 队`);
  for (const row of rows) {
    const tag = row.real ? '真实' : '生成';
    console.log(
      `  ${row.team.short.padEnd(8, ' ')} 强度 ${String(row.team.strength).padStart(2)}  进攻 ${row.attack.toFixed(1).padStart(5)}  防守 ${row.defense.toFixed(1).padStart(5)}  ${tag} ${row.size} 人`,
    );
  }
}

console.log(`\n合计 ${totalTeams} 队 / ${totalPlayers} 名球员，其中真实名单 ${realSquads} 队`);
