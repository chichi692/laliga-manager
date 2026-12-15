import { buildLeague } from '../data/build.ts';
import { SCENARIOS, gradeScenario } from '../domain/scenarios.ts';
import { createMatch, finishMatch, playMinutes } from '../engine/match-sim.ts';
import { seededRandom } from '../domain/rng.ts';

/**
 * 情景挑战验证：
 *   node src/cli/scenarios.ts
 *
 * 每个残局跑 100 次，看星级分布是否既有难度又不至于完全打不过。
 */

const league = buildLeague();
const teamById = new Map(league.map((entry) => [entry.team.id, entry]));

for (const scenario of SCENARIOS) {
  const homeId = scenario.home ? scenario.teamId : scenario.opponentId;
  const awayId = scenario.home ? scenario.opponentId : scenario.teamId;
  const counts = [0, 0, 0, 0];

  for (let i = 0; i < 100; i++) {
    const rand = seededRandom(`scenario-test:${scenario.id}:${i}`);
    const engine = createMatch(
      {
        teamId: homeId,
        teamName: teamById.get(homeId)?.team.name ?? homeId,
        players: teamById.get(homeId)?.players ?? [],
      },
      {
        teamId: awayId,
        teamName: teamById.get(awayId)?.team.name ?? awayId,
        players: teamById.get(awayId)?.players ?? [],
      },
      rand,
      true,
      undefined,
      0,
      {
        minute: scenario.minute,
        homeGoals: scenario.homeGoals,
        awayGoals: scenario.awayGoals,
        sentOffTeamId: scenario.sentOffTeamId,
      },
    );

    playMinutes(engine, engine.lastMinute);
    const match = finishMatch(engine);
    const scored = scenario.home ? match.homeGoals : match.awayGoals;
    const conceded = scenario.home ? match.awayGoals : match.homeGoals;
    counts[gradeScenario(scenario, scored, conceded)] += 1;
  }

  console.log(`\n${scenario.name}（${scenario.objectiveText}）`);
  console.log(
    `  0 星 ${counts[0]}% · 1 星 ${counts[1]}% · 2 星 ${counts[2]}% · 3 星 ${counts[3]}%`,
  );
}
