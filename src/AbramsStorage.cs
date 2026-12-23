using System;
using System.Linq;
using GHPC.Weapons;

namespace CommunityCompatibility
{
    // Called only from the recognised M1A1 1.3.4 conversion. This mod skips
    // EmptyRack in its "keep vanilla capacity" branch and appends on top of
    // the old 52 clips. Use its own clearing helper, without changing capacity.
    public static class AbramsStorage
    {
        public static void Spawn(LoadoutManager manager, bool visible, Action<GHPC.Weapons.AmmoRack> empty)
        {
            var rows = manager.RackLoadouts;
            if (!visible || manager.TotalAmmoCounts == null || !manager.TotalAmmoCounts.SequenceEqual(new[] { 22, 18 }) || rows?.Length != 3 || rows[1]?.Rack?.Name != "semi-ready rack" || rows.Any(r => r == null || !r.Rack || r.AmmoCounts?.Length > 0 || r.FixedChoices?.Length > 0 || r.ForbiddenAmmoIndices?.Length > 0 || r.OverrideInitialClips?.Length > 0 || r.Rack.VisualSlots == null || r.Rack.VisualSlots.Count < r.Rack.ClipCapacity) || !rows.Select(r => r.Rack.ClipCapacity).SequenceEqual(new[] { 22, 22, 8 }))
            {
                manager.SpawnCurrentLoadout(visible);
                return;
            }

            var old = rows.Select(r => r.AmmoCounts).ToArray();
            try
            {
                foreach (var row in rows)
                    if (row.Rack.StoredClips?.Count > 0)
                        empty(row.Rack);
                // Explicit allocations let the game keep empty slots. The automatic
                // allocator assumes the first two racks can be completely filled.
                rows[0].AmmoCounts = new[]
                {
                    9,
                    8
                };
                rows[1].AmmoCounts = new[]
                {
                    9,
                    8
                };
                rows[2].AmmoCounts = new[]
                {
                    4,
                    2
                };
                manager.SpawnCurrentLoadout(visible);
                Audit.Repair("M1A1 保留原容量，清除重复装填并按原数 22 + 18 分配");
            }
            finally
            {
                for (int i = 0; i < 3; i++)
                    rows[i].AmmoCounts = old[i];
            }
        }
    }
}
