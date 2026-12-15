import type { PlayerSeed, Position, Team } from '../domain/types.ts';
import { seededRandom } from '../domain/rng.ts';
import type { SquadSeed } from './squads.ts';

/**
 * 生成名单：给没有真实名单的球队用。
 *
 * 目标不是“以假乱真”，而是让 96 队的世界能跑起来：
 * - 每个联赛用对应语言的姓名池
 * - 位置结构保证能排出正常阵型（2 门将、8 后卫、7 中场、5 前锋）
 * - 同一支球队每次生成的名单完全一致（按队名做种子）
 */

const FIRST_NAMES: Record<string, string[]> = {
  en: ['James', 'Harry', 'Jack', 'Oliver', 'Charlie', 'George', 'Thomas', 'Lewis', 'Joseph', 'Samuel', 'Daniel', 'Callum', 'Ryan', 'Connor', 'Liam', 'Mason', 'Kyle', 'Aaron', 'Ethan', 'Reece'],
  es: ['Alejandro', 'Daniel', 'Pablo', 'Sergio', 'Carlos', 'Javier', 'Adrián', 'Diego', 'Mario', 'Rubén', 'Iván', 'Álvaro', 'Jorge', 'Raúl', 'Marcos', 'Hugo', 'Martín', 'Lucas', 'Bruno', 'Aitor'],
  it: ['Marco', 'Alessandro', 'Lorenzo', 'Matteo', 'Andrea', 'Francesco', 'Luca', 'Davide', 'Simone', 'Federico', 'Riccardo', 'Nicolò', 'Pietro', 'Tommaso', 'Gabriele', 'Stefano', 'Michele', 'Emanuele', 'Fabio', 'Daniele'],
  de: ['Lukas', 'Jonas', 'Leon', 'Finn', 'Max', 'Felix', 'Tim', 'Niklas', 'Julian', 'Moritz', 'Philipp', 'David', 'Marco', 'Tobias', 'Fabian', 'Simon', 'Jan', 'Erik', 'Florian', 'Nils'],
  fr: ['Antoine', 'Lucas', 'Hugo', 'Théo', 'Mathis', 'Enzo', 'Nathan', 'Louis', 'Gabriel', 'Raphaël', 'Arthur', 'Jules', 'Adam', 'Maxime', 'Quentin', 'Clément', 'Romain', 'Killian', 'Bastien', 'Florian'],
};

const LAST_NAMES: Record<string, string[]> = {
  en: ['Smith', 'Johnson', 'Williams', 'Brown', 'Taylor', 'Davies', 'Wilson', 'Evans', 'Roberts', 'Walker', 'Wright', 'Robinson', 'Thompson', 'White', 'Hughes', 'Clarke', 'Hall', 'Green', 'Baker', 'Cooper'],
  es: ['García', 'Martínez', 'López', 'Sánchez', 'Pérez', 'Gómez', 'Fernández', 'Ruiz', 'Díaz', 'Moreno', 'Álvarez', 'Romero', 'Navarro', 'Torres', 'Domínguez', 'Vázquez', 'Ramos', 'Gil', 'Serrano', 'Molina'],
  it: ['Rossi', 'Russo', 'Ferrari', 'Esposito', 'Bianchi', 'Romano', 'Colombo', 'Ricci', 'Marino', 'Greco', 'Bruno', 'Gallo', 'Conti', 'De Luca', 'Costa', 'Giordano', 'Mancini', 'Rizzo', 'Lombardi', 'Moretti'],
  de: ['Müller', 'Schmidt', 'Schneider', 'Fischer', 'Weber', 'Meyer', 'Wagner', 'Becker', 'Schulz', 'Hoffmann', 'Koch', 'Richter', 'Klein', 'Wolf', 'Neumann', 'Schwarz', 'Zimmermann', 'Braun', 'Krüger', 'Hartmann'],
  fr: ['Martin', 'Bernard', 'Dubois', 'Thomas', 'Robert', 'Richard', 'Petit', 'Durand', 'Leroy', 'Moreau', 'Simon', 'Laurent', 'Lefebvre', 'Michel', 'Garcia', 'David', 'Bertrand', 'Roux', 'Vincent', 'Fournier'],
};

const LOCALE_BY_LEAGUE: Record<string, string> = {
  pl: 'en',
  laliga: 'es',
  seriea: 'it',
  bundesliga: 'de',
  ligue1: 'fr',
};

/** 位置结构：保证每个位置都有足够的人 */
const POSITION_PLAN: Position[] = [
  'GK', 'GK',
  'CB', 'CB', 'CB', 'CB',
  'LB', 'LB', 'RB', 'RB',
  'DM', 'DM',
  'CM', 'CM', 'CM',
  'AM', 'AM',
  'LW', 'RW',
  'ST', 'ST', 'ST',
];

function randomAge(rand: () => number): number {
  const roll = rand();
  if (roll < 0.2) return 18 + Math.floor(rand() * 4); // 18-21
  if (roll < 0.6) return 22 + Math.floor(rand() * 5); // 22-26
  if (roll < 0.9) return 27 + Math.floor(rand() * 4); // 27-30
  return 31 + Math.floor(rand() * 4); // 31-34
}

export function generateSquad(team: Team): SquadSeed {
  const rand = seededRandom(`gen:${team.id}`);
  const locale = LOCALE_BY_LEAGUE[team.leagueId] ?? 'en';
  const firsts = FIRST_NAMES[locale];
  const lasts = LAST_NAMES[locale];
  const used = new Set<string>();
  const squad: SquadSeed = [];

  for (const position of POSITION_PLAN) {
    let name = '';
    for (let attempt = 0; attempt < 30; attempt++) {
      const candidate = `${firsts[Math.floor(rand() * firsts.length)]} ${lasts[Math.floor(rand() * lasts.length)]}`;
      if (!used.has(candidate)) {
        name = candidate;
        break;
      }
    }
    if (!name) name = `${firsts[0]} ${lasts[used.size % lasts.length]} ${used.size}`;
    used.add(name);
    squad.push([name, position, randomAge(rand)]);
  }

  return squad;
}

export function hasRealSquad(teamId: string, squads: Record<string, SquadSeed>): boolean {
  return Boolean(squads[teamId]);
}

export type { PlayerSeed };
