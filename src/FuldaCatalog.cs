using System;
using GHPC.Weaponry;
using UnityEngine;

namespace CommunityCompatibility
{
    // Fulda 1.5.5 calls FindObjectsOfTypeAll in the menu and again after
    // loading a mission. The game's menu-only DM63 can disappear in between.
    // Keep the exact catalog entry, not an alternate round, through that load.
    public static class FuldaCatalog
    {
        const string Name = "ammo_20mm_DM63";
        static AmmoCodexScriptable dm63;
        static bool Valid(AmmoCodexScriptable item) => item && item.name == Name && item.AmmoType != null && item.AmmoType.Name == "20mm APDS-T DM63";
        public static AmmoCodexScriptable[] FromMenu()
        {
            var all = Resources.FindObjectsOfTypeAll<AmmoCodexScriptable>();
            if (!dm63)
            {
                dm63 = Array.Find(all, Valid);
                if (dm63)
                    Audit.Repair("Fulda 保留菜单中的原版 DM63 数据供换场景时使用");
            }

            return all;
        }

        public static AmmoCodexScriptable[] InScene()
        {
            var all = Resources.FindObjectsOfTypeAll<AmmoCodexScriptable>();
            if (!Valid(dm63) || Array.Exists(all, Valid))
                return all;
            Array.Resize(ref all, all.Length + 1);
            all[all.Length - 1] = dm63;
            Audit.Repair("Fulda 在关卡内复用已加载的原版 DM63 数据");
            return all;
        }

        internal static void Clear()
        {
            dm63 = null;
        }
    }
}
