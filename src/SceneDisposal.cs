using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using MelonLoader;
using UnityEngine;

namespace CommunityCompatibility
{
    // During normal gameplay Restore must be able to put everything back.
    // During scene disposal Unity rejects SetParent even on live references.
    // Guard only known Restore methods. Leave all other cleanup
    // (mesh disposal, renderer state etc.) in the original code path.
    internal static class SceneDisposal
    {
        const string M1Hash = "F1D06BDD6F6840912A4C7E2763BAEC37129BBC6860105262A55D5EEA50348029";
        static bool exiting;
        internal static void Install(HarmonyLib.Harmony h)
        {
            if (!LegacyInterfaces.SupportedGame || MelonMod.RegisteredMelons.Count == 0)
                return;
            h.Patch(AccessTools.DeclaredMethod(typeof(GHPC.SceneController), "SceneCleanup", new[] { typeof(string) }), prefix: new HarmonyMethod(typeof(SceneDisposal), nameof(Begin)));
            h.Patch(AccessTools.DeclaredMethod(typeof(GHPC.Audio.DynamicAmbientSFXManager), "UpdateAltitude", new[] { typeof(bool) }), prefix: new HarmonyMethod(typeof(SceneDisposal), nameof(HasListener)));
            h.Patch(AccessTools.DeclaredMethod(typeof(GHPC.Weapons.WeaponAudio), "GetSoundDelay", Type.EmptyTypes), prefix: new HarmonyMethod(typeof(SceneDisposal), nameof(CanMeasure)));
            h.Patch(AccessTools.DeclaredMethod(typeof(NWH.NWHManager), "FixedUpdate", Type.EmptyTypes), prefix: new HarmonyMethod(typeof(SceneDisposal), nameof(BeforeJobs)));
            if (handles != null)
                h.Patch(AccessTools.DeclaredMethod(typeof(GHPC.AarController), "OnDestroy", Type.EmptyTypes), transpiler: new HarmonyMethod(typeof(SceneDisposal), nameof(GuardTempFile)));
            foreach (var mod in MelonMod.RegisteredMelons)
            {
                string api = mod.GetType().FullName;
                bool m = api == "M1TrophyVisual.Mod";
                if (!m && api != "LeopardHU.Mod")
                    continue;
                if (!string.Equals(mod.MelonAssembly.Hash, m ? M1Hash : MeshAccess.HuHash, StringComparison.OrdinalIgnoreCase))
                    continue;
                var type = mod.GetType().Assembly.GetType(m ? "M1TrophyCrowsPort.ExistingStation" : "LeopardHU.HuWeaponAlignment", true);
                GuardRestore(h, type);
            }
        }

        static void GuardRestore(HarmonyLib.Harmony h, Type type)
        {
            var restore = AccessTools.DeclaredMethod(type, "Restore", Type.EmptyTypes);
            if (restore?.ReturnType != typeof(void))
                throw new MissingMethodException(type.FullName, "Restore");
            h.Patch(restore, transpiler: new HarmonyMethod(typeof(SceneDisposal), nameof(GuardParent)));
        }

        // HU loads its own copy of the station in Initialize. Only use
        // the assembly it already loaded. Never call its factory here.
        internal static void AfterModInit(HarmonyLib.Harmony h)
        {
            if (!LegacyInterfaces.SupportedGame)
                return;
            var hu = MelonMod.RegisteredMelons.FirstOrDefault(m => m.GetType().FullName == "LeopardHU.Mod" && string.Equals(m.MelonAssembly.Hash, MeshAccess.HuHash, StringComparison.OrdinalIgnoreCase));
            if (hu == null)
                return;
            var owner = hu.GetType().Assembly.GetType("LeopardHURelease.StandaloneStation", true);
            var module = AccessTools.DeclaredField(owner, "station")?.GetValue(null) as Assembly;
            if (module == null || module.ManifestModule.ModuleVersionId != new Guid("21308f90-3eb7-4c00-8915-6c6eaa2d839a"))
                return;
            GuardRestore(h, module.GetType("LeopardHUStandalone.M1TrophyCrowsPort.ExistingStation", true));
            Audit.Note("Leopard 2A7HU 已接入内置机枪座的卸载保护");
        }

        // AAR generates a random name on Awake. A file handle is only
        // registered on first write. Deleting a name that was never opened
        // aborts cleanup of the remaining shot queues on this build.
        static readonly FieldInfo handles = AccessTools.DeclaredField(typeof(GHPC.Utility.ThinFileUtility), "_fileHandles");
        static IEnumerable<CodeInstruction> GuardTempFile(IEnumerable<CodeInstruction> code)
        {
            var remove = AccessTools.DeclaredMethod(typeof(GHPC.Utility.ThinFileUtility), "DeleteFile", new[] { typeof(string) });
            int found = 0;
            foreach (var op in code)
            {
                if (op.Calls(remove))
                {
                    op.operand = AccessTools.DeclaredMethod(typeof(SceneDisposal), nameof(CloseReplay));
                    found++;
                }

                yield return op;
            }

            if (found != 1)
                throw new InvalidOperationException("AAR cleanup changed");
        }

        static void CloseReplay(string key)
        {
            var table = handles?.GetValue(null) as System.Collections.IDictionary;
            if (table != null && !string.IsNullOrEmpty(key) && !table.Contains(key))
            {
                Audit.Repair("回放未创建临时文件，仅清理记录");
                return;
            }

            GHPC.Utility.ThinFileUtility.DeleteFile(key);
        }

        static bool retiring;
        // SceneCleanup explicitly destroys the cameras before the rest of
        // the outgoing scene. There is no listener to query in this gap.
        static void Begin()
        {
            retiring = true;
        }

        internal static void Loaded()
        {
            retiring = false;
        }

        static bool HasListener() => !retiring || GHPC.Camera.CameraManager.MainCam;
        static bool CanMeasure(Transform ____camTransform, ref float __result)
        {
            if (!retiring || ____camTransform || GHPC.Camera.CameraManager.MainCam)
                return true;
            __result = 0f; // Native fallback for a missing listener.
            return false;
        }

        static void BeforeJobs(List<NWH.VehiclePhysics.VehicleController> ___vehicleList)
        {
            if (!retiring || ___vehicleList == null)
                return;
            // LateUpdate normally removes destroyed or disabled controllers.
            // During unload several physics ticks can precede that pass.
            int n = ___vehicleList.RemoveAll(v => !v || (!v.isActiveAndEnabled && !v.vehicleRigidbody));
            if (n != 0)
                Audit.Repair("退出场景时提前清理失效的车体引用", n);
        }

        internal static void Quit()
        {
            exiting = true;
        }

        static IEnumerable<CodeInstruction> GuardParent(IEnumerable<CodeInstruction> code, MethodBase __originalMethod)
        {
            var expected = __originalMethod.DeclaringType.Name == "ExistingStation" ? 2 : 1;
            var move = AccessTools.DeclaredMethod(typeof(Transform), "SetParent", new[] { typeof(Transform), typeof(bool) });
            int count = 0;
            foreach (var op in code)
            {
                if (op.Calls(move))
                {
                    op.opcode = OpCodes.Call;
                    op.operand = AccessTools.DeclaredMethod(typeof(SceneDisposal), nameof(RestoreIfLoaded));
                    count++;
                }

                yield return op;
            }

            if (count != expected)
                throw new InvalidOperationException("unexpected Restore shape");
        }

        static void RestoreIfLoaded(Transform child, Transform parent, bool world)
        {
            if (exiting || retiring || !child || !child.gameObject.scene.isLoaded || (parent && !parent.gameObject.scene.isLoaded))
                return;
            child.SetParent(parent, world);
        }
    }
}
