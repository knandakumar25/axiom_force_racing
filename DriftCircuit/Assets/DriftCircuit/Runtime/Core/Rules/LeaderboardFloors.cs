using System;
using System.Collections.Generic;

namespace DriftCircuit
{
    /// <summary>
    /// The name of each circuit layout's record and leaderboard, and the fastest believable
    /// three-lap total for it. Each figure is the shortest route at the fastest kart's boost speed,
    /// less 10% for corner cutting, in whole seconds. It does not catch a believable made-up time.
    /// `LeaderboardFloorTests` fails, and prints new figures, when a layout changes.
    /// </summary>
    internal static class LeaderboardFloors
    {
        private static readonly Dictionary<string, int> Seconds = new()
        {
            { "trial_little_tokyo_skyport_r2", 91 },
            { "trial_concrete_wards_viaduct_r2", 95 },
            { "trial_stratos_docks_r2", 91 },
            { "trial_rustrail_junction_r2", 91 },
            { "trial_foundry_forge_r2", 96 },
            { "trial_cyber_grave_circuit_r3", 94 },
            { "trial_spire_outer_hull_r2", 88 },
            { "trial_apex_bastion_descent_r3", 79 },
            { "trial_monaco_harbour_hairpins_r1", 93 },
            { "trial_amalfi_coast_road_r1", 98 },
            { "trial_eifel_forest_ring_r1", 100 },
            { "trial_lisbon_tram_hills_r1", 103 },
            { "trial_edinburgh_old_town_run_r1", 85 },
            { "trial_new_york_avenue_grid_r1", 100 },
            { "trial_pacific_coast_highway_r1", 84 },
            { "trial_mexico_city_zocalo_r1", 85 },
            { "trial_vancouver_seawall_r1", 93 },
            { "trial_chicago_riverwalk_r1", 90 },
            { "trial_rio_corcovado_descent_r1", 91 },
            { "trial_buenos_aires_costanera_r1", 95 },
            { "trial_cartagena_walled_city_r1", 94 },
            { "trial_lima_cliff_road_r1", 99 },
            { "trial_santiago_andes_pass_r1", 104 },
            { "trial_cairo_pyramid_road_r1", 104 },
            { "trial_cape_town_chapmans_drive_r1", 100 },
            { "trial_marrakech_medina_loop_r1", 89 },
            { "trial_lagos_lagoon_bridges_r1", 87 },
            { "trial_nairobi_savanna_run_r1", 88 },
            { "trial_dubai_marina_night_r1", 86 },
            { "trial_istanbul_bosphorus_dash_r1", 95 },
            { "trial_doha_corniche_r1", 93 },
            { "trial_petra_canyon_run_r1", 98 },
            { "trial_tashkent_silk_road_r1", 100 },
            { "trial_mumbai_marine_drive_r1", 100 },
            { "trial_delhi_lutyens_circuit_r1", 101 },
            { "trial_colombo_galle_face_r1", 104 },
            { "trial_kathmandu_valley_climb_r1", 84 },
            { "trial_dhaka_river_ghats_r1", 87 },
            { "trial_singapore_marina_bay_r1", 83 },
            { "trial_seoul_han_river_r1", 86 },
            { "trial_shanghai_bund_night_r1", 92 },
            { "trial_bangkok_canal_rush_r1", 96 },
            { "trial_hanoi_lake_loop_r1", 88 },
            { "trial_sydney_harbour_bridge_r1", 95 },
            { "trial_auckland_volcano_rim_r1", 102 },
            { "trial_reykjavik_lava_fields_r1", 99 },
            { "trial_honolulu_diamond_head_r1", 106 },
            { "trial_hobart_mount_wellington_r1", 84 },
        };

        /// <summary>The layout's name, e.g. <c>trial_stratos_docks_r2</c>.</summary>
        internal static string Key(CourseDefinition circuit) =>
            FormattableString.Invariant($"trial_{circuit.Id.Replace('-', '_')}_r{circuit.Revision}");

        /// <summary>The fastest believable total in seconds; 0 for a layout without a figure.</summary>
        internal static int For(string key) => Seconds.TryGetValue(key, out int seconds) ? seconds : 0;

        /// <summary>The number of layouts with a figure.</summary>
        internal static int Count => Seconds.Count;
    }
}
