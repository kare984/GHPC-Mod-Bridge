using System;
using System.Linq;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using GHPC;
using GHPC.Effects;
using GHPC.Equipment;
using GHPC.Equipment.Lamps;
using GHPC.Utility;
using TheVisualEngine;
using MelonLoader;

namespace CommunityCompatibility
{
    // Replacing an exterior mesh often leaves serialized references to Unity
    // objects that have already been destroyed. Prune only those references.
    // No catch-all finalizers, changes to log levels or disabling other mods.
    internal static class VisualReferences
    {
        internal static void Install(HarmonyLib.Harmony h)
        {
            if (!LegacyInterfaces.SupportedGame || MelonMod.RegisteredMelons.Count == 0)
                return;
            Patch<FlutterController>(h, "FixedUpdate", nameof(Flutter));
            Patch<AarVisual>(h, "InitialiseRenderers", nameof(Aar));
            Patch<CompartmentFirewall>(h, "Awake", nameof(Doors));
            Patch<EquipmentManager>(h, "Awake", nameof(Lamps));
            if (typeof(TVEElement).Module.ModuleVersionId.ToString("N") == "6400423fb5354caf96490d9b5ead8da1")
            {
                Patch<TVEElement>(h, "OnEnable", nameof(GrassRenderer));
                Patch<VegInteractLod>(h, "Start", nameof(Vegetation));
            }
        }

        static void Patch<T>(HarmonyLib.Harmony h, string name, string prefix)
        {
            try
            {
                var m = AccessTools.DeclaredMethod(typeof(T), name, Type.EmptyTypes);
                if (m == null || m.ReturnType != typeof(void))
                    throw new MissingMethodException();
                h.Patch(m, prefix: new HarmonyMethod(typeof(VisualReferences), prefix));
            }
            catch (Exception e)
            {
                Audit.Note(typeof(T).Name + "." + name + " 适配失败 " + e.GetType().Name, true);
            }
        }

        static void Flutter(List<RendererMaterial> ____flutterRendererMaterials)
        {
            var items = ____flutterRendererMaterials;
            if (items == null)
                return;
            for (int i = items.Count - 1; i >= 0; i--)
            {
                if (items[i].Renderer)
                    continue;
                items.RemoveAt(i);
                Audit.Repair("移除已销毁的摆动材质引用");
            }
        }

        static void Aar(List<Renderer> ____renderers)
        {
            if (____renderers != null)
                Audit.Repair("清理回放中已销毁的渲染器", ____renderers.RemoveAll(r => !r));
        }

        static T[] Valid<T>(T[] source, Predicate<T> invalid, string part)
        {
            if (source == null)
            {
                Audit.Repair(part);
                return Array.Empty<T>();
            }

            if (!Array.Exists(source, invalid))
                return source;
            var safe = Array.FindAll(source, x => !invalid(x));
            Audit.Repair(part, source.Length - safe.Length);
            return safe;
        }

        static void Doors(CompartmentFirewall __instance)
        {
            const string label = "清理隔舱事件列表中的空引用";
            __instance.AnimatedDoors = Valid(__instance.AnimatedDoors, d => !d, label);
            __instance.ArmoredShields1 = Valid(__instance.ArmoredShields1, d => !d, label);
            __instance.ArmoredShields2 = Valid(__instance.ArmoredShields2, d => !d, label);
        }

        static void Lamps(EquipmentManager __instance)
        {
            __instance.AllLamps = Valid(__instance.AllLamps, EmptyGroup, "清理空灯组");
        }

        static bool EmptyGroup(LampInfo group)
        {
            if (group == null)
                return true;
            group.Lamps = Valid(group.Lamps, l => !l, "清理缺失灯体");
            return group.Lamps.Length == 0;
        }

        static bool GrassRenderer(TVEElement __instance)
        {
            if (__instance.customMaterial || __instance.GetComponent<Renderer>())
                return true;
            // Without a renderer both OnEnable and Update dereference null.
            // Leave the rest of this GameObject, including particles, alone.
            __instance.enabled = false;
            Audit.Repair("植被互动缺失渲染器且无备用材质");
            return false;
        }

        static void Vegetation(VegInteractLod __instance)
        {
            __instance.tveElements = Valid(__instance.tveElements, t => !t || (t.GetComponent<ParticleSystem>() && !t.GetComponent<ParticleSystemRenderer>()), "清理缺失粒子渲染器的植被互动引用");
        }
    }

    public static class HudBridge
    {
        public static void SetTooltip(Component c, bool enabled)
        {
            if (c)
            {
                Behaviour text = c.GetComponent<UnityEngine.UI.Text>();
                if (!text)
                    text = c.GetComponent<TMPro.TMP_Text>();
                if (text)
                {
                    text.enabled = enabled;
                    return;
                }
            }

            Audit.Repair("MinHud 找不到可隐藏的操作提示");
        }
    }
}
