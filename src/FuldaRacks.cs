using System;
using System.Collections.Generic;
using System.Linq;
using GHPC.Weapons;
using HarmonyLib;

namespace CommunityCompatibility
{
    // Fulda 1.5.5 assigns the same two fixed choices to racks #0 and #3.
    // The 20261222 automatic allocator can return negative loose counts and
    // then address slots past the end. Keep the two requested inventories and
    // all valid fixed positions. Only adjust the resulting initial fill plan.
    internal static class FuldaRacks
    {
        static readonly int[] sizes55 =
        {
            18,
            4,
            2,
            12,
            7
        }, sizes62 =
        {
            16,
            1,
            1,
            20,
            2
        };
        static readonly int[] total55 =
        {
            16,
            18,
            6,
            3
        }, total62 =
        {
            20,
            10,
            6,
            4
        };
        internal static void Install(HarmonyLib.Harmony h)
        {
            if (!LegacyInterfaces.FuldaSupported)
                return;
            var spawn = AccessTools.DeclaredMethod(typeof(LoadoutManager), "SpawnRackLoadout", new[] { typeof(int), typeof(LoadoutManager.RackLoadout), typeof(bool), typeof(bool) });
            if (spawn == null)
                throw new MissingMethodException("SpawnRackLoadout");
            h.Patch(spawn, prefix: new HarmonyMethod(typeof(FuldaRacks), nameof(Prepare)));
        }

        static void Prepare(LoadoutManager __instance, int __0, bool __3, List<int[]> ____nonFixedAmmoClipCountsByRack)
        {
            if (__0 != 0 || !__3 || !__instance)
                return;
            string key = __instance.name;
            bool f = key == "T55AMV" || key == "T55AMV_1";
            if (!f && key != "T62MV" && key != "T62MV_1")
                return;
            var loose = ____nonFixedAmmoClipCountsByRack;
            var racks = __instance.RackLoadouts;
            var total = f ? total55 : total62;
            var sizes = f ? sizes55 : sizes62;
            if (racks?.Length != 5 || loose?.Count != 5 || __instance.TotalAmmoCounts == null || !total.SequenceEqual(__instance.TotalAmmoCounts) || racks[3]?.Rack?.Name != "rear hull rack")
                return;
            for (int i = 0; i < 5; i++)
            {
                var r = racks[i];
                if (r == null || !r.Rack || r.Rack.ClipCapacity != sizes[i] || r.Rack.VisualSlots?.Count != sizes[i] || r.AmmoCounts?.Length > 0 || r.ForbiddenAmmoIndices?.Length > 0 || r.OverrideInitialClips?.Length > 0 || loose[i]?.Length != 4 || r.FixedChoices == null)
                    return;
                int n = r.FixedChoices.Length;
                if (i == 0 ? n != 2 : i == 3 ? (n != 2 && (!f || n != 1)) : n != 0)
                    return;
                for (int j = 0; j < n; j++)
                    if (r.FixedChoices[j]?.RackSlotIndex != j || r.FixedChoices[j].AmmoClipIndex != 3)
                        return;
            }

            if (loose[0][3] >= 0 || loose[3][3] >= 0)
                return;
            // Neither of these allocations has another free round of type #3.
            // Transfer only the single excess loose clip from the rear to #0.
            int[] wet = (int[])loose[0].Clone(), rear = (int[])loose[3].Clone();
            wet[3] = rear[3] = 0;
            wet[0]++;
            rear[0]--;
            for (int t = 0; t < 4; t++)
            {
                int sum = wet[t] + rear[t] + loose[1][t] + loose[2][t] + loose[4][t] + (t == 3 ? total[3] : 0);
                if (sum != total[t])
                    return;
            }

            for (int i = 0; i < 5; i++)
            {
                var row = i == 0 ? wet : i == 3 ? rear : loose[i];
                int reserved = i == 0 ? 2 : i == 3 ? total[3] - 2 : 0;
                if (row.Any(v => v < 0) || row.Sum() + reserved != sizes[i])
                    return;
            }

            if (f && racks[3].FixedChoices.Length == 2)
                racks[3].FixedChoices = racks[3].FixedChoices.Take(1).ToArray();
            loose[0] = wet;
            loose[3] = rear;
            Audit.Repair("Fulda 修正 " + key + " 的初始槽位分配，保留原配弹总数 " + total.Sum());
        }
    }
}
