import { writeFileSync, mkdirSync } from 'node:fs';
import { ALL_TEAMS, LEAGUES } from '../src/data/leagues.ts';
import { buildSquad } from '../src/data/build.ts';

/**
 * 把网页版的 96 队/球员数据固化成一个 JSON，供 native/ 下的 WinForms 应用内嵌。
 * 生成物：native/data/world.json
 */
const world = {
  GeneratedAt: new Date().toISOString(),
  Leagues: LEAGUES,
  Teams: ALL_TEAMS.map((team) => ({
    Id: team.id,
    LeagueId: team.leagueId,
    Name: team.name,
    Short: team.short,
    City: team.city,
    Stadium: team.stadium,
    Strength: team.strength,
    Color1: team.colors[0],
    Color2: team.colors[1],
    Players: buildSquad(team).map((player) => ({
      Id: player.id,
      Name: player.name,
      Position: player.position,
      Age: player.age,
      Overall: player.overall,
      Attributes: player.attributes,
    })),
  })),
};

mkdirSync(new URL('../native/data/', import.meta.url), { recursive: true });
const target = new URL('../native/data/world.json', import.meta.url);
writeFileSync(target, JSON.stringify(world));

const players = world.Teams.reduce((sum, team) => sum + team.Players.length, 0);
console.log(`导出 ${world.Teams.length} 队 / ${players} 名球员 -> native/data/world.json`);
