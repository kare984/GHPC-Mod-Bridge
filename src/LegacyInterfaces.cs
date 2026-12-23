using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using System.Security.Cryptography;
using HarmonyLib;
using MelonLoader;
using MelonLoader.Utils;
using Mono.Cecil;
using Mono.Cecil.Cil;
using UnityEngine;
using TMPro;
using GHPC.Weapons;
using GHPC.Mission.Data;

namespace CommunityCompatibility
{
    // Old mods contain field references that Mono cannot resolve even when the
    // relevant UI is closed. Adapt their metadata at the loader's byte-array
    // boundary. No DLLs, save files or loader configuration are replaced.
    internal static class LegacyInterfaces
    {
        static readonly Dictionary<string, string> Supported = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["XM8"] = "168897340FD2127D9129999B908EF34AD8CBB954F760F9A0762E0C7159D80F1D",
            ["FuldaExpansion1989"] = "BAB82640030F6E2F7888729C608DA780E1291C270F14574EB03D76B9589B3781",
            ["GHPCCombatOverhaul"] = "49DA418E36559E8445D85FB929529D5D8348DF032BF7C58D3EA38841AB91128C",
            ["M1A1Abrams"] = "5E132123F93CACD17735E1C1A0A8AB7A52A86E6825CE01EF719789089A26E7CB",
            ["MinHud"] = "9EF3F7A654E83151E9E58ED5D685A4B3844533598CB117DA7AF46CD999BF784E",
            ["T90MMod"] = "10C425C137FFE69C2D4BA78BE17CA756588FF8112675C05A332DDEDDF4A8019A"
        };
        static readonly HashSet<string> Loaded = new HashSet<string>();
        internal static bool FuldaSupported => Loaded.Contains("FuldaExpansion1989");

        internal static string Hash(byte[] bytes)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
        }

        internal static bool SupportedGame => typeof(GHPC.Vehicle.Vehicle).Module.ModuleVersionId.ToString("D") == "a49eb6cb-0f43-4b96-9fd0-0f330dc0eb82";

        internal static void Install(HarmonyLib.Harmony harmony)
        {
            if (!SupportedGame)
            {
                Audit.Note("游戏接口版本未验证，跳过旧版界面与任务适配", true);
                return;
            }

            foreach (var entry in Supported)
            {
                string name = entry.Key;
                string path = Path.Combine(MelonEnvironment.ModsDirectory, name + ".dll");
                if (!File.Exists(path))
                    continue;
                try
                {
                    if (AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == name))
                        continue;
                    var bytes = File.ReadAllBytes(path);
                    if (Hash(bytes) != entry.Value)
                        continue;
                    var result = Convert(name, bytes, out var count);
                    // Preload through the public API, deferring registration to the normal
                    // scan. The loader uses the assembly's full identity for deduplication.
                    var loaded = MelonAssembly.LoadRawMelonAssembly(path, result, null, false);
                    if (loaded == null)
                        throw new InvalidOperationException("loader declined adapter");
                    Loaded.Add(name);
                    Audit.Note(name + " 已适配新版游戏接口，替换 " + count + " 处旧版调用或字段引用");
                }
                catch (Exception e)
                {
                    Audit.Note(name + " 沿用原文件，适配未完成 " + e.GetType().Name + " " + e.Message, true);
                }
            }
        }

        internal static void Done(HarmonyLib.Harmony harmony)
        {
            foreach (var mod in MelonMod.RegisteredMelons)
            {
                string key = mod.GetType().Assembly.GetName().Name;
                if (SupportedGame && Supported.ContainsKey(key) && !Loaded.Contains(key))
                    Audit.Note(key + " 使用原文件，未应用旧版接口适配，请核对该模组版本", true);
            }
        }

        static IEnumerable<TypeDefinition> All(IEnumerable<TypeDefinition> types)
        {
            foreach (var t in types)
            {
                yield return t;
                foreach (var n in All(t.NestedTypes))
                    yield return n;
            }
        }

        internal static byte[] Convert(string name, byte[] bytes, out int changes)
        {
            changes = 0;
            using (var input = new MemoryStream(bytes, false))
            using (var module = ModuleDefinition.ReadModule(input))
            using (var output = new MemoryStream())
            {
                if (module.Assembly.Name.Name != name || module.Assembly.Name.HasPublicKey)
                    throw new InvalidDataException("Unexpected assembly");
                foreach (var type in All(module.Types))
                    foreach (var method in type.Methods)
                    {
                        if (!method.HasBody)
                            continue;
                        var il = method.Body.Instructions;
                        bool hasOldText = false;
                        for (int j = 0; j < il.Count; j++)
                        {
                            var op = il[j];
                            if (name == "GHPCCombatOverhaul" && type.FullName == "B.Bf" && method.Name == "aL" && op.Offset == 6 && op.Operand is MethodReference spawner && spawner.FullName == "GHPC.Mission.UnitSpawner GHPC.Mission.UnitSpawner::get_Instance()")
                            {
                                op.Operand = module.ImportReference(typeof(ComponentOrder).GetMethod(nameof(ComponentOrder.ExistingSpawner)));
                                changes++;
                                continue;
                            }

                            if (name == "FuldaExpansion1989" && op.OpCode == OpCodes.Call && op.Operand is GenericInstanceMethod search && search.Name == "FindObjectsOfTypeAll" && search.DeclaringType.FullName == "UnityEngine.Resources" && search.GenericArguments.Count == 1 && search.GenericArguments[0].FullName == "GHPC.Weaponry.AmmoCodexScriptable")
                            {
                                bool menu = type.FullName == "Fulda1989.Bundeswehr_20mm_Assets" && method.Name == "LoadStaticAssets";
                                if (menu || (type.FullName == "Fulda1989.LEO2K_Assets" && method.Name == "LoadDynamicAssets") || (type.FullName == "Fulda1989.RH202" && method.Name == "Setup"))
                                {
                                    op.Operand = module.ImportReference(typeof(FuldaCatalog).GetMethod(menu ? nameof(FuldaCatalog.FromMenu) : nameof(FuldaCatalog.InScene)));
                                    changes++;
                                    continue;
                                }
                            }

                            if (name == "FuldaExpansion1989" && ComponentOrder.Installed && op.Operand is GenericInstanceMethod attach && attach.Name == "AddComponent" && attach.DeclaringType.FullName == "UnityEngine.GameObject" && attach.GenericArguments.Count == 1)
                            {
                                var kind = attach.GenericArguments[0].FullName;
                                if (kind == "GHPC.Utility.Reparent" && (type.FullName == "Fulda1989.PactLrfSight" && method.Name == "LoadDynamicAssets" || type.FullName == "Fulda1989.PactBastion" && method.Name == "Apply"))
                                {
                                    var fn = method.Name == "Apply" ? nameof(ComponentOrder.CreateLink) : nameof(ComponentOrder.CreateTemplate);
                                    op.OpCode = OpCodes.Call;
                                    op.Operand = module.ImportReference(typeof(ComponentOrder).GetMethod(fn));
                                    changes++;
                                    continue;
                                }

                                if (kind == "GHPC.Utility.LateFollow" && type.FullName == "Fulda1989.RH202" && method.Name == "Setup")
                                {
                                    var from = il[j + 3];
                                    if (from.OpCode != OpCodes.Ldloc_S || !(from.Operand is VariableDefinition local) || local.VariableType.FullName != "UnityEngine.Transform" || !(il[j + 4].Operand is FieldReference slot) || slot.Name != "FollowTarget")
                                        throw new InvalidDataException("RH202 target");
                                    var p = method.Body.GetILProcessor();
                                    p.InsertBefore(op, p.Create(OpCodes.Ldloc_S, local));
                                    op.OpCode = OpCodes.Call;
                                    op.Operand = module.ImportReference(typeof(ComponentOrder).GetMethod(nameof(ComponentOrder.CreateFollower)));
                                    changes++;
                                    j++;
                                    continue;
                                }
                            }

                            if (name == "M1A1Abrams" && type.FullName == "M1A1Abrams.M1A1" && method.Name == "HandleConversion" && op.OpCode == OpCodes.Callvirt && op.Operand is MethodReference fill && fill.FullName == "System.Void GHPC.Weapons.LoadoutManager::SpawnCurrentLoadout(System.Boolean)")
                            {
                                var empty = module.GetType("ModUtil.Util").Methods.Single(m => m.IsStatic && m.IsPublic && m.FullName == "System.Void ModUtil.Util::EmptyRack(GHPC.Weapons.AmmoRack)");
                                var p = method.Body.GetILProcessor();
                                var ctor = typeof(Action<GHPC.Weapons.AmmoRack>).GetConstructor(new[] { typeof(object), typeof(IntPtr) });
                                if (ctor == null)
                                    throw new MissingMethodException("EmptyRack delegate");
                                p.InsertBefore(op, p.Create(OpCodes.Ldnull));
                                p.InsertBefore(op, p.Create(OpCodes.Ldftn, empty));
                                p.InsertBefore(op, p.Create(OpCodes.Newobj, module.ImportReference(ctor)));
                                method.Body.MaxStackSize = Math.Max(4, method.Body.MaxStackSize);
                                op.OpCode = OpCodes.Call;
                                op.Operand = module.ImportReference(typeof(AbramsStorage).GetMethod(nameof(AbramsStorage.Spawn)));
                                changes++;
                                j += 3;
                                continue;
                            }

                            if (name == "MinHud" && method.Name == "MoveNext" && type.Name == "<Execute>d__2" && op.Operand is GenericInstanceMethod get && get.Name == "GetComponent" && get.GenericArguments.Count == 1 && get.GenericArguments[0].FullName == "UnityEngine.UI.Text")
                            {
                                if (j < 2 || !Equals(il[j - 2].Operand, "tooltip toggle text") || il[j + 1].OpCode != OpCodes.Ldc_I4_0 || !(il[j + 2].Operand is MethodReference call) || call.FullName != "System.Void UnityEngine.Behaviour::set_enabled(System.Boolean)")
                                    throw new InvalidDataException("HUD tooltip");
                                op.OpCode = OpCodes.Nop;
                                op.Operand = null;
                                il[j + 2].OpCode = OpCodes.Call;
                                il[j + 2].Operand = module.ImportReference(typeof(HudBridge).GetMethod(nameof(HudBridge.SetTooltip)));
                                changes++;
                                continue;
                            }

                            if (!(op.Operand is FieldReference field))
                                continue;
                            // AddCluster supplies the back-reference and calls DoAwake.
                            // XM8 1.0.8 adds the instance to the list without either step.
                            if (name == "XM8" && type.FullName == "XM8.InteriorDamage" && method.Name == "AddFuelTanks" && field.DeclaringType.FullName == "GHPC.Effects.Compartment" && field.Name == "Clusters")
                            {
                                if (op.OpCode != OpCodes.Ldfld || j + 2 >= il.Count || il[j + 1].OpCode != OpCodes.Ldloc_S || il[j + 2].OpCode != OpCodes.Callvirt || !(il[j + 2].Operand is MethodReference insert) || insert.Name != "Add" || insert.DeclaringType.FullName != field.FieldType.FullName)
                                    throw new InvalidDataException("XM8 cluster registration");
                                var register = typeof(GHPC.Effects.Compartment).GetMethod("AddCluster", new[] { typeof(GHPC.Effects.FlammablesCluster) });
                                op.OpCode = OpCodes.Nop;
                                op.Operand = null;
                                il[j + 2].Operand = module.ImportReference(register);
                                changes++;
                                continue;
                            }

                            if (field.FullName == "System.Single GHPC.Mission.Data.MissionMetaData::CloudBias" && name == "FuldaExpansion1989")
                            {
                                // Only the removed cloud-bias copy is obsolete. The source
                                // mission, time choices, registration and weather stay native.
                                if (method.Name != "CloneMissionMeta" || op.OpCode != OpCodes.Ldfld || j < 2 || j + 1 >= il.Count || il[j - 2].OpCode != OpCodes.Dup || il[j - 1].OpCode != OpCodes.Ldarg_0 || il[j + 1].OpCode != OpCodes.Stfld || !Equals(il[j + 1].Operand, field) || typeof(MissionMetaData).GetField("CloudBias", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public) != null)
                                    throw new InvalidDataException("CloudBias copy");
                                for (int k = j - 2; k <= j + 1; k++)
                                {
                                    il[k].OpCode = OpCodes.Nop;
                                    il[k].Operand = null;
                                }

                                changes += 2;
                                continue;
                            }

                            if (field.FullName == "UnityEngine.GameObject[] GHPC.Weapons.WeaponSystem::MuzzleEffectPrefabs" && name == "GHPCCombatOverhaul")
                            {
                                if (op.OpCode != OpCodes.Ldfld || type.FullName != "B.Bb")
                                    throw new InvalidDataException("effect list");
                                op.OpCode = OpCodes.Call;
                                op.Operand = module.ImportReference(typeof(Effects).GetMethod(nameof(Effects.Objects)));
                                changes++;
                                continue;
                            }

                            if (field.FieldType.FullName != "UnityEngine.UI.Text")
                                continue;
                            Type host = null;
                            if (field.DeclaringType.FullName == "GHPC.AarController" && (field.Name == "ShotStoryTextBox" || field.Name == "ShotInfoTextBox"))
                                host = typeof(GHPC.AarController);
                            if (field.DeclaringType.FullName == "GHPC.UI.Hud.WeaponHud" && field.Name == "_hudText" && name == "M1A1Abrams")
                                host = typeof(GHPC.UI.Hud.WeaponHud);
                            if (host == null)
                                continue;
                            var current = AccessTools.DeclaredField(host, field.Name);
                            if (op.OpCode != OpCodes.Ldfld || current == null || !typeof(TMP_Text).IsAssignableFrom(current.FieldType))
                                throw new InvalidDataException("text binding " + field.Name);
                            op.Operand = module.ImportReference(current);
                            hasOldText = true;
                            changes++;
                        }

                        if (!hasOldText)
                            continue;
                        if (name == "GHPCCombatOverhaul" && type.FullName == "A.l" && method.Name == "Update")
                            continue; // separate legacy menu text search, both fields passed as Component
                        foreach (var op in il)
                        {
                            if (op.OpCode == OpCodes.Newarr && op.Operand is TypeReference tr && tr.FullName == "UnityEngine.UI.Text")
                                op.Operand = module.ImportReference(typeof(TMP_Text));
                            if (!(op.Operand is MethodReference mr) || mr.DeclaringType.FullName != "UnityEngine.UI.Text")
                                continue;
                            if (mr.Name != "get_text" && mr.Name != "set_text")
                                throw new InvalidDataException(mr.FullName);
                            op.Operand = module.ImportReference(typeof(TMP_Text).GetMethod(mr.Name));
                        }

                        foreach (var local in method.Body.Variables)
                        {
                            if (local.VariableType.FullName == "UnityEngine.UI.Text[]")
                                local.VariableType = new ArrayType(module.ImportReference(typeof(TMP_Text)));
                            if (local.VariableType.FullName == "UnityEngine.UI.Text")
                                local.VariableType = module.ImportReference(typeof(TMP_Text));
                        }
                    }

                int expected = name == "FuldaExpansion1989" ? (ComponentOrder.Installed ? 9 : 5) : name == "M1A1Abrams" ? 2 : (name == "MinHud" || name == "XM8") ? 1 : name == "GHPCCombatOverhaul" ? 11 : 6;
                if (changes != expected)
                    throw new InvalidDataException("field count " + changes + " expected " + expected);
                module.Write(output);
                return output.ToArray();
            }
        }
    }

    public static class Effects
    {
        // Combat Overhaul enumerates the VFX objects for its camera. Do not
        // instantiate, enable or disable any particles while enumerating them.
        public static GameObject[] Objects(WeaponSystem system)
        {
            if (!system)
                return Array.Empty<GameObject>();
            var list = new List<GameObject>();
            void Add(ParticleSystem[] items)
            {
                if (items == null)
                    return;
                foreach (var p in items)
                    if (p && !list.Contains(p.gameObject))
                        list.Add(p.gameObject);
            }

            Add(system.MuzzleEffects);
            Add(system.MuzzleEffectsSnow);
            return list.ToArray();
        }
    }
}
