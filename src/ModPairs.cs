using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using GHPC.Weapons;
using HarmonyLib;
using MelonLoader;
using MelonLoader.Utils;

namespace CommunityCompatibility
{
    // All optional mods are discovered from the loader. No references to their
    // assemblies, no edits to community files, no changes to per-frame priorities.
    internal static class ModPairs
    {
        const string FuldaHash = "C5A592F6A14F1C2F6D2A9FD799023348928901328A4CD4FEE78A9D94891B838E";
        const string ChallengerHash = "5756A4D0BC86FFDF807142CC51FCAAA52329B0EE9BD43725D53EEC8E5F6D7D49";
        internal const string PumaHash = "239E06B5F9F49095723D80C88953685DE799B28CF7AB9042872D7681E582DF59";
        const string Prefix = "[Community] ";
        static string order = "等待加载 / pending";
        static string pumaState = "未同时加载，无需调整 / pair not present";
        static bool issue;
        static bool oldB3A;
        internal static void Register(HarmonyLib.Harmony harmony)
        {
            var b = Find("T72B3A", "B3AMod.ArenaMod");
            oldB3A = b?.GetType().Assembly.GetType("B3AMod.B3AModCompatibility", false) != null;
            if (oldB3A)
            {
                order = pumaState = "已检测到旧 B3A，沿用其内置协调，跳过重复注册";
                Audit.Note(order);
            }
            else
            {
                Prepare();
                PreparePuma(harmony);
            }
        }

        static MelonMod Find(string assembly, string type)
        {
            // Other Modmaker vehicles can use the same class name as Challenger.
            return MelonMod.RegisteredMelons.SingleOrDefault(m => m.GetType().FullName == type && m.GetType().Assembly.GetName().Name == assembly);
        }

        static void Prepare()
        {
            try
            {
                var fulda = Find("FuldaExpansion1989", "Fulda1989.Mod");
                var challenger = Find("Challenger2TES", "ModmakerVehicle.VehicleMod");
                if (fulda == null || challenger == null)
                {
                    order = "未同时加载，无需调整 / pair not present";
                    return;
                }

                order = Order(fulda, challenger);
                MelonLogger.Msg(Prefix + order);
            }
            catch (Exception e)
            {
                issue = true;
                order = "未能验证加载顺序 / order unavailable. " + e.Message;
                MelonLogger.Warning(Prefix + order);
            }
        }

        static void PreparePuma(HarmonyLib.Harmony harmony)
        {
            try
            {
                var c = Find("Challenger2TES", "ModmakerVehicle.VehicleMod");
                var p = Find("PumaVJTF", "PumaVJTF.Mod");
                if (c == null || p == null)
                    return;
                if (p.Info.Version != "0.6.111" || c.Info.Version != "0.1.31" || !string.Equals(c.MelonAssembly.Hash, ChallengerHash, StringComparison.OrdinalIgnoreCase) || !string.Equals(p.MelonAssembly.Hash, PumaHash, StringComparison.OrdinalIgnoreCase))
                {
                    pumaState = Skip("挑战者 2 与 Puma 文件未经验证 / unverified Challenger and Puma versions");
                    return;
                }

                // Keep the bridge available until either peer unregisters. This
                // plugin loads (and unregisters) before regular MelonMods.
                var bridge = new HarmonyLib.Harmony("KARE.GHPC.Community.ChallengerPuma");
                bridge.Patch(AccessTools.Method(typeof(LiveRound), "penCheck"), transpiler: ChallengerPuma.Handler(c.HarmonyInstance.Id, p.HarmonyInstance.Id));
                bool pending = true;
                void RemoveBridge()
                {
                    if (!pending)
                        return;
                    pending = false;
                    bridge.UnpatchSelf();
                }

                p.OnUnregister.Subscribe(RemoveBridge, 0, true);
                c.OnUnregister.Subscribe(RemoveBridge, 0, true);
                pumaState = "已为挑战者 2 和 Puma 注册兼容补丁 / bridge registered";
                MelonLogger.Msg(Prefix + pumaState);
            }
            catch (Exception e)
            {
                pumaState = Skip("挑战者 2 与 Puma 兼容检查出错 / bridge error. " + e.Message);
            }
        }

        static string Order(MelonMod fulda, MelonMod challenger)
        {
            if (fulda.Info.Version != "1.5.5" || challenger.Info.Version != "0.1.31" || !string.Equals(challenger.MelonAssembly.Hash, ChallengerHash, StringComparison.OrdinalIgnoreCase))
                return Skip("版本未验证 / unverified versions");
            var field = typeof(MelonEvents).GetField("MelonHarmonyInit", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);
            var queue = field?.GetValue(null) as MelonEvent;
            if (queue == null || queue.Disposed)
                return Skip("加载器队列不可用 / loader queue unavailable");
            var list = queue.GetSubscribers();
            int f = Array.FindIndex(list, s => ReferenceEquals(s.del.Target, fulda) && s.del.Method.Name == "HarmonyInit");
            int c = Array.FindIndex(list, s => ReferenceEquals(s.del.Target, challenger) && s.del.Method.Name == "HarmonyInit");
            if (f < 0 || c < 0)
                return Skip("没有找到初始化回调 / callbacks missing");
            if (f < c)
                return list[f].priority < list[c].priority ? "已优先加载富尔达，兼容旧补丁 / Fulda already prioritized" : "顺序已正确 / Fulda already first";
            if ((!string.Equals(fulda.MelonAssembly.Hash, FuldaHash, StringComparison.OrdinalIgnoreCase) && !string.Equals(fulda.MelonAssembly.Hash, "BAB82640030F6E2F7888729C608DA780E1291C270F14574EB03D76B9589B3781", StringComparison.OrdinalIgnoreCase)) || list[c].priority != 0 || list[f].priority != 0)
                return Skip("文件或优先级已更改 / unverified files or priorities");
            // Move only Fulda's one-time HarmonyInit ahead of Challenger's.
            // Do not reorder OnUpdate, scene callbacks or preferences.
            var entry = list[f];
            queue.Unsubscribe(entry.del);
            try
            {
                queue.Subscribe(entry.del, -1, entry.unsubscribeOnFirstInvocation);
                var sorted = queue.GetSubscribers();
                int moved = Array.FindIndex(sorted, s => s.del == entry.del);
                if (moved < 0 || moved >= Array.FindIndex(sorted, s => s.del == list[c].del))
                    throw new InvalidOperationException("Cannot confirm callback order");
            }
            catch
            {
                if (!queue.CheckIfSubscribed(entry.del.Method, entry.del.Target))
                    queue.Subscribe(entry.del, entry.priority, entry.unsubscribeOnFirstInvocation);
                throw;
            }

            return "已自动调整，富尔达先于挑战者 2 / Fulda first (in memory)";
        }

        static string Skip(string message)
        {
            issue = true;
            MelonLogger.Warning(Prefix + message);
            return message;
        }

        static bool HasPatch(MethodInfo method, string type, string name)
        {
            return method != null && HarmonyLib.Harmony.GetPatchInfo(method)?.Transpilers.Any(p => p.PatchMethod?.DeclaringType?.FullName == type && p.PatchMethod.Name == name) == true;
        }

        static string VersionOf(MelonMod mod) => mod == null ? "未加载 / not loaded" : mod.Info.Version;
        // An absent optional mod is normal. Give an actionable message when its
        // DLL is present but the loader skipped it or a required file is absent.
        static string CheckFiles(MelonMod f, MelonMod c, MelonMod p, MelonMod t)
        {
            var mods = MelonEnvironment.ModsDirectory;
            var notes = new System.Collections.Generic.List<string>();
            void CheckLoad(MelonMod mod, string file)
            {
                if (mod == null && File.Exists(Path.Combine(mods, file)))
                    notes.Add("文件存在但未加载 / not loaded: Mods\\" + file);
            }

            void CheckFile(string relative)
            {
                if (!File.Exists(Path.Combine(mods, relative)))
                    notes.Add("缺少文件 / missing: Mods\\" + relative);
            }

            CheckLoad(f, "FuldaExpansion1989.dll");
            CheckLoad(c, "Challenger2TES.dll");
            CheckLoad(p, "PumaVJTF.dll");
            CheckLoad(t, "T90MMod.dll");
            if (f?.Info.Version == "1.5.5" || (f == null && File.Exists(Path.Combine(mods, "FuldaExpansion1989.dll"))))
            {
                if (!AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "VanillaAssetUtil"))
                    notes.Add("富尔达需要加载 VanillaAssetUtil.dll / Fulda requires VanillaAssetUtil.dll");
            }

            if (c?.Info.Version == "0.1.31")
                CheckFile("Challenger2TES.m1pack");
            if (p?.Info.Version == "0.6.111")
                CheckFile(Path.Combine("PumaVJTFAssets", "manifest.json"));
            if (t?.Info.Version == "1.1.0")
                CheckFile(Path.Combine("T90MData", "model2.t90pak"));
            if (notes.Count != 0)
                issue = true;
            return string.Join(Environment.NewLine, notes);
        }

        internal static void Report()
        {
            var f = Find("FuldaExpansion1989", "Fulda1989.Mod");
            var c = Find("Challenger2TES", "ModmakerVehicle.VehicleMod");
            var t = Find("T90MMod", "T90MMod.Mod");
            var p = Find("PumaVJTF", "PumaVJTF.Mod");
            var b = Find("T72B3A", "B3AMod.ArenaMod");
            if (f != null || c != null || p != null)
            {
                var pen = AccessTools.Method(typeof(LiveRound), "penCheck");
                var ck = HasPatch(pen, "ModmakerVehicle.VehicleEraLimit", "Transpiler");
                if (f != null && c != null)
                {
                    bool ok = ck && HasPatch(pen, "Fulda1989.InsensitiveERA", "Transpiler");
                    Audit.Note("Fulda + Challenger 2 TES  " + order + "  " + (ok ? "两项均已注册" : "未确认注册"), !ok);
                }

                if (p != null && c != null)
                {
                    bool ok = (oldB3A || ChallengerPuma.Combined) && ck && HasPatch(pen, "PumaVJTF.PumaEra", "Transpiler");
                    Audit.Note("Challenger 2 TES + Puma  " + pumaState + "  " + (ok ? "两项均已注册" : "未确认注册"), !ok);
                }
            }

            if (t != null)
            {
                var method = AccessTools.Method(typeof(LiveRound), "DoUpdateImpl");
                bool theirs = HasPatch(method, "T90MMod.GuidedRoundRotation", "Route");
                Audit.Note("T-90M " + VersionOf(t) + (theirs ? " 已注册" : " 未确认注册"), !theirs);
                if (b != null && File.Exists(Path.Combine(MelonEnvironment.ModsDirectory, "T72B3A", "t72b3a_parts")))
                {
                    var steering = b.GetType().Assembly.GetType("B3AMod.B3AMissileSteering", false);
                    bool ours = steering?.GetProperty("RouteInstalled", BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null, null) as bool? == true && HasPatch(method, steering.FullName, "Transpiler");
                    Audit.Note("T-90M + B3A " + (theirs && ours ? "两车均已注册" : "未确认双方注册"), !theirs || !ours);
                }
            }

            var notes = CheckFiles(f, c, p, t);
            if (notes.Length != 0)
                Audit.Note(notes, true);
            if (issue)
                Audit.Note("有配对未完成，请检查加载日志", true);
        }
    }
}
