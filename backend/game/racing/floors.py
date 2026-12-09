"""Fastest believable three-lap totals for each served Drift Circuit layout.

Each figure is the shortest route at the fastest kart's boost speed, less 10% for corner cutting,
in whole seconds. A total below it cannot have been driven. It does not catch a believable time
that was made up. The game's `LeaderboardFloorTests` fails, and prints these figures, when a
layout changes. A layout with no entry (an earlier revision) has no floor.
"""

MIN_TOTAL_SECONDS = {
    'trial_little_tokyo_skyport_r2': 91,
    'trial_concrete_wards_viaduct_r2': 95,
    'trial_stratos_docks_r2': 91,
    'trial_rustrail_junction_r2': 91,
    'trial_foundry_forge_r2': 96,
    'trial_cyber_grave_circuit_r3': 94,
    'trial_spire_outer_hull_r2': 88,
    'trial_apex_bastion_descent_r3': 79,
}
