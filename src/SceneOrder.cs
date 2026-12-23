using System;
using System.Collections.Generic;
using System.Reflection;
using GHPC;
using GHPC.Mission;
using HarmonyLib;

namespace CommunityCompatibility
{
    // Some scenes create the mirrored collider before the scene layer provider
    // has registered. Wait only for that operation. The rest of Awake, including
    // mesh creation and ID allocation, must still run exactly once.
    internal static class SceneOrder
    {
        static readonly HashSet<VariableArmor> pending = new HashSet<VariableArmor>();
        static MethodInfo setup;
        internal static void Install(HarmonyLib.Harmony h)
        {
            if (!LegacyInterfaces.SupportedGame || MelonLoader.MelonMod.RegisteredMelons.Count == 0)
                return;
            setup = AccessTools.DeclaredMethod(typeof(VariableArmor), "setupCollider", Type.EmptyTypes);
            var awake = AccessTools.DeclaredMethod(typeof(ConstantsAndInfoManager), "Awake", Type.EmptyTypes);
            if (setup == null || awake == null || setup.ReturnType != typeof(void))
                throw new MissingMethodException("scene layer provider");
            h.Patch(awake, postfix: new HarmonyMethod(typeof(SceneOrder), nameof(Flush)));
            h.Patch(setup, prefix: new HarmonyMethod(typeof(SceneOrder), nameof(Ready)));
        }

        // The Type 59 and HJ-9 menu hooks add metadata even before a live spawner exists.
        // Each only needs to invalidate an existing lookup. Calling Instance
        // would consume the game's one-shot fallback search on the menu.
        static readonly FieldInfo current = AccessTools.DeclaredField(typeof(UnitSpawner), "_instance");
        static UnitSpawner ActiveSpawner()
        {
            return (UnitSpawner)current.GetValue(null);
        }

        internal static void InstallMenu(HarmonyLib.Harmony h)
        {
            if (!LegacyInterfaces.SupportedGame || current == null || !current.IsStatic || current.FieldType != typeof(UnitSpawner))
                return;
            foreach (var mod in MelonLoader.MelonMod.RegisteredMelons)
            {
                var type = mod.GetType();
                bool hj = type.FullName == "HJ9.HJ9Mod";
                if (!hj && type.FullName != "Type59Mod.Type59Melon")
                    continue;
                string expected = hj ? "9E87AC2C8D4648930E9A0DA21422743677FEAC2CAAAAA9D40346D4B56D750420" : "C4C0C57070B04E1A26E5E417F3EC4DBFB47EFD161D13C1516B06D62417435938";
                if (!string.Equals(mod.MelonAssembly.Hash, expected, StringComparison.OrdinalIgnoreCase))
                    continue;
                var owner = type.Assembly.GetType(hj ? "HJ9.Common.UnitRegistry" : "Type59Mod.Common.UnitRegistry", true);
                string entry = hj ? "EnsureRegistered" : "Ensure";
                var method = AccessTools.DeclaredMethod(owner, entry, new[] { typeof(UnitPrefabLookupScriptable) });
                if (method?.ReturnType != typeof(bool))
                    throw new MissingMethodException(owner.FullName, entry);
                h.Patch(method, transpiler: new HarmonyMethod(typeof(SceneOrder), nameof(UseCurrent)));
                Audit.Note((hj ? "HJ-9" : "Type 59") + " 已适配任务菜单的生成器缓存刷新");
            }
        }

        static IEnumerable<CodeInstruction> UseCurrent(IEnumerable<CodeInstruction> code)
        {
            var get = AccessTools.PropertyGetter(typeof(UnitSpawner), "Instance");
            int found = 0;
            foreach (var op in code)
            {
                if (op.Calls(get))
                {
                    op.operand = AccessTools.DeclaredMethod(typeof(SceneOrder), nameof(ActiveSpawner));
                    found++;
                }

                yield return op;
            }

            if (found != 1)
                throw new InvalidOperationException("UnitRegistry lookup changed");
        }

        static bool Ready(VariableArmor __instance)
        {
            if (ConstantsAndInfoManager.Instance)
            {
                if (pending.Count > 0)
                    pending.Remove(__instance);
                return true;
            }

            pending.Add(__instance);
            return false;
        }

        internal static void Flush()
        {
            if (pending.Count > 0 && ConstantsAndInfoManager.Instance)
            {
                var items = new List<VariableArmor>(pending);
                pending.Clear();
                foreach (var part in items)
                {
                    if (!part)
                        continue;
                    try
                    {
                        setup.Invoke(part, null);
                        Audit.Repair("场景图层就绪后完成原生碰撞体初始化");
                    }
                    catch (Exception e)
                    {
                        Audit.Note("延迟初始化失败 " + part.name + " " + e.GetBaseException().Message, true);
                    }
                }
            }
        }

        internal static void EndScene()
        {
            pending.RemoveWhere(p => !p);
            if (pending.Count != 0)
                Audit.Note("场景中仍有 " + pending.Count + " 个部件在等待图层初始化", true);
        }
    }
}
