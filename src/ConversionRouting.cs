using System;
using System.Linq;
using GHPC.Vehicle;
using GHPC.Utility;
using HarmonyLib;
using MelonLoader;

namespace CommunityCompatibility
{
    // CanadianLeopards 2.1.2 selects everything named LEO2*, which can
    // include community replacements with different hierarchies. Check
    // ownership before the first visual or loadout mutation on each unit.
    internal static class ConversionRouting
    {
        const string Canada = "DB905DDC0233419B37D5ABE3D18C3F62D71295AC8C7E7617A444048C1E02B420";
        internal static void Install(HarmonyLib.Harmony h)
        {
            if (!LegacyInterfaces.SupportedGame)
                return;
            var mod = MelonMod.RegisteredMelons.FirstOrDefault(m => m.GetType().FullName == "CanadianLeopards.CanadianLeopardsClass");
            if (mod == null)
                return;
            if (!string.Equals(mod.MelonAssembly.Hash, Canada, StringComparison.OrdinalIgnoreCase))
            {
                Audit.Note("CanadianLeopards 版本未验证，沿用其自带选择规则", true);
                return;
            }

            var type = mod.GetType().Assembly.GetType("CanadianLeopards.Leo2", true);
            var convert = AccessTools.DeclaredMethod(type, "Convert", new[] { typeof(Vehicle) });
            if (convert == null || convert.ReturnType != typeof(void))
                throw new MissingMethodException();
            h.Patch(convert, prefix: new HarmonyMethod(typeof(ConversionRouting), nameof(Compatible)));
            var start = AccessTools.DeclaredMethod(typeof(GHPC.Effects.Voices.CrewVoiceHandler), "Initialize", new[] { typeof(GHPC.State.GameState) });
            if (start?.ReturnType == typeof(System.Collections.IEnumerator))
                h.Patch(start, postfix: new HarmonyMethod(typeof(ConversionRouting), nameof(ReadyVoice)));
            Audit.Note("CanadianLeopards 已按车辆实例检查重复替换和模型结构");
        }

        // CanadianLeopards spawns two Leopard 1 clones during the mission
        // event. Their crew is created between the voice callback and the
        // next frame. Keep the original enumerator and its cleanup intact.
        static void ReadyVoice(GHPC.Effects.Voices.CrewVoiceHandler __instance, ref System.Collections.IEnumerator __result)
        {
            if (!__instance || __result == null)
                return;
            var v = __instance.GetComponentInParent<Vehicle>(true);
            if (!v || (v.name != "LEO1A3(Clone)" && v.name != "LEO1A3A3(Clone)"))
                return;
            if (!v.CrewManager || v.CrewManager.GetCrewBrain(GHPC.Crew.CrewPosition.Gunner) != null)
                return;
            __result = WaitVoice(__instance, v, __result);
        }

        static System.Collections.IEnumerator WaitVoice(GHPC.Effects.Voices.CrewVoiceHandler handler, Vehicle v, System.Collections.IEnumerator original)
        {
            try
            {
                for (int i = 0; i < 3 && handler && v && v.CrewManager && v.CrewManager.GetCrewBrain(GHPC.Crew.CrewPosition.Gunner) == null; i++)
                    yield return null;
                if (!handler || !v)
                    yield break;
                if (v.CrewManager && v.CrewManager.GetCrewBrain(GHPC.Crew.CrewPosition.Gunner) != null)
                    Audit.Repair("CanadianLeopards 在炮手就绪后初始化语音 " + v.FriendlyName);
                while (original.MoveNext())
                    yield return original.Current;
            }
            finally
            {
                (original as IDisposable)?.Dispose();
            }
        }

        static bool Compatible(Vehicle __0)
        {
            if (!__0)
                return false;
            var root = __0.transform;
            if (root.Find("HU2_VISUAL_ROOT"))
            {
                Audit.Repair("CanadianLeopards 保留已完成 HU2 替换的车辆");
                return false;
            }

            if (LegacyInterfaces.FuldaSupported)
            {
                switch (__0.UniqueName)
                {
                    case "LEO2A4":
                    case "LEO2A4_86":
                    case "LEO2A4_140":
                    case "LEO2K":
                        Audit.Repair("CanadianLeopards 保留已由 Fulda 改装的 " + __0.UniqueName);
                        return false;
                }
            }

            var barrel = root.Find("leo2_rig/hull/turret/mantlet");
            var mount = barrel ? barrel.GetComponent<LateFollowTarget>() : null;
            var follow = mount ? mount.LateFollowers : null;
            if (!root.Find("LEO2_mesh/hull 2A0") || !root.Find("LEO2_mesh/turret A0") || follow == null || follow.Count == 0 || !follow[0] || !follow[0].transform.Find("mantlet armour/mantlet")?.GetComponent<GHPC.VariableArmor>())
            {
                Audit.Repair("CanadianLeopards 保留不同模型结构的 " + __0.UniqueName);
                return false;
            }

            Audit.Repair("CanadianLeopards 匹配原车 " + __0.UniqueName);
            return true;
        }
    }
}
