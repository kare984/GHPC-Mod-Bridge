using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using MelonLoader;
using UnityEngine;
using GHPC.Vehicle;

namespace CommunityCompatibility
{
    // Only Puma's temporary, inactive source frame. Do not change a donor or
    // Unity's global DestroyImmediate. The optic scripts require a renderer.
    internal static class PumaVisuals
    {
        internal static void Install(HarmonyLib.Harmony harmony)
        {
            if (!LegacyInterfaces.SupportedGame)
                return;
            var p = MelonMod.RegisteredMelons.FirstOrDefault(m => m.GetType().FullName == "PumaVJTF.Mod");
            if (p == null || !string.Equals(p.MelonAssembly.Hash, ModPairs.PumaHash, StringComparison.OrdinalIgnoreCase))
                return;
            var factory = p.GetType().Assembly.GetType("PumaVJTF.PumaPrefabFactory", true);
            var create = AccessTools.DeclaredMethod(factory, "Create", new[] { typeof(GameObject), typeof(Transform) });
            if (create == null || create.ReturnType != typeof(GameObject))
                throw new MissingMethodException("Puma prefab");
            harmony.Patch(create, transpiler: new HarmonyMethod(typeof(PumaVisuals), nameof(CheckRemovals)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(MergedVehicleNumberControl), "Awake"), prefix: new HarmonyMethod(typeof(PumaVisuals), nameof(PruneMissing)));
        }

        static IEnumerable<CodeInstruction> CheckRemovals(IEnumerable<CodeInstruction> source)
        {
            int changed = 0;
            foreach (var i in source)
            {
                if (i.opcode == OpCodes.Call && i.operand is MethodInfo m && m.Name == "DestroyImmediate" && m.DeclaringType == typeof(UnityEngine.Object) && m.GetParameters().Length == 1)
                {
                    if (changed == 0)
                        i.operand = AccessTools.Method(typeof(PumaVisuals), nameof(StripRenderer));
                    changed++;
                }

                yield return i;
            }

            if (changed != 3)
                throw new InvalidOperationException("Puma source frame changed");
        }

        static void StripRenderer(UnityEngine.Object item)
        {
            if (item is Renderer r && r && (r.GetComponent("ReticleMesh") || r.GetComponent("PostMeshComp")))
            {
                r.enabled = false;
                Audit.Repair("Puma 保留仪表脚本必需的原渲染器并关闭重复显示");
                return;
            }

            UnityEngine.Object.DestroyImmediate(item);
        }

        static void PruneMissing(MergedVehicleNumberControl __instance)
        {
            var meshes = __instance.Meshes;
            if (meshes == null || !meshes.Any(m => !m))
                return;
            var unit = __instance.GetComponentInParent<GHPC.Unit>();
            if (!unit || unit.FriendlyName != "Puma VJTF (Prototype)")
                return;
            __instance.Meshes = meshes.Where(m => m).ToArray();
            Audit.Repair("Puma 跳过已移除的旧车号牌网格", meshes.Length - __instance.Meshes.Length);
        }
    }
}
