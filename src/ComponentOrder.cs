using System;
using System.Reflection;
using GHPC.Utility;
using HarmonyLib;
using UnityEngine;

namespace CommunityCompatibility
{
    // Unity invokes Awake inside AddComponent for active objects. Supply the
    // fields at that point only for these specific Fulda factory calls.
    public static class ComponentOrder
    {
        [ThreadStatic]
        static GameObject deferred;
        [ThreadStatic]
        static Transform target;
        internal static bool Installed { get; private set; }

        internal static void Install(HarmonyLib.Harmony harmony)
        {
            if (!LegacyInterfaces.SupportedGame)
                return;
            var parent = AccessTools.DeclaredMethod(typeof(Reparent), "Awake", Type.EmptyTypes);
            var follower = AccessTools.DeclaredMethod(typeof(LateFollow), "Awake", Type.EmptyTypes);
            if (parent == null || follower == null)
                throw new MissingMethodException("Reparent / LateFollow");
            harmony.Patch(parent, prefix: new HarmonyMethod(typeof(ComponentOrder), nameof(ParentReady)));
            harmony.Patch(follower, prefix: new HarmonyMethod(typeof(ComponentOrder), nameof(TargetReady)));
            Installed = true;
        }

        static bool ParentReady(Reparent __instance)
        {
            // PactBastion invokes Awake explicitly once NewParent has been assigned.
            if (!deferred || __instance.gameObject != deferred || __instance.NewParent)
                return true;
            Audit.Repair("Fulda 等待父物体绑定后初始化");
            return false;
        }

        static void TargetReady(LateFollow __instance)
        {
            if (!target || !deferred || __instance.gameObject != deferred || __instance.FollowTarget)
                return;
            __instance.FollowTarget = target;
            __instance.ForceToRoot = false;
            __instance.SuppressWarnings = true;
            Audit.Repair("Fulda 先赋值再初始化视图跟随");
        }

        public static Reparent CreateTemplate(GameObject obj)
        {
            // The very next call in LoadDynamicAssets deactivates this
            // template. Enable the component only on the configured clone.
            obj.SetActive(false);
            return obj.AddComponent<Reparent>();
        }

        public static Reparent CreateLink(GameObject obj)
        {
            var prev = deferred;
            try
            {
                deferred = obj;
                return obj.AddComponent<Reparent>();
            }
            finally
            {
                deferred = prev;
            }
        }

        public static LateFollow CreateFollower(GameObject obj, Transform follow)
        {
            var prev = deferred;
            var old = target;
            try
            {
                deferred = obj;
                target = follow;
                return obj.AddComponent<LateFollow>();
            }
            finally
            {
                deferred = prev;
                target = old;
            }
        }

        static readonly FieldInfo instance = AccessTools.DeclaredField(typeof(GHPC.Mission.UnitSpawner), "_instance");
        public static GHPC.Mission.UnitSpawner ExistingSpawner()
        {
            // This caller already does a second scene search immediately
            // after the null check. Do not consume the global fallback during menu init.
            return instance?.GetValue(null) as GHPC.Mission.UnitSpawner;
        }
    }
}
