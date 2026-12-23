using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;

[assembly: AssemblyVersion("0.1.0.0")]
[assembly: MelonInfo(typeof(CommunityCompatibility.CommunityPlugin), "GHPC Mod Bridge", "0.1.0", "KARE")]
[assembly: MelonGame("Radian Simulations LLC", "GHPC")]
[assembly: HarmonyDontPatchAll]
namespace CommunityCompatibility
{
    public sealed class CommunityPlugin : MelonPlugin
    {
        public override void OnPreModsLoaded()
        {
            Audit.Start();
            if (File.Exists(Path.Combine(MelonEnvironment.ModsDirectory, "FuldaExpansion1989.dll")))
                Run("组件顺序", () => ComponentOrder.Install(HarmonyInstance));
            Run("旧版接口", () => LegacyInterfaces.Install(HarmonyInstance));
            MelonEvents.OnPreSupportModule.Subscribe(Prepare, -1, true);
            MelonEvents.OnApplicationStart.Subscribe(Report, int.MaxValue, true);
            MelonEvents.OnSceneWasInitialized.Subscribe(OnSceneWasInitialized);
        }

        static void Run(string part, Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                Audit.Note(part + " 适配失败 " + e.GetType().Name + " " + e.Message, true);
            }
        }

        void Prepare()
        {
            Run("接口检查", () => LegacyInterfaces.Done(HarmonyInstance));
            Run("旧版装填分配", () => FuldaRacks.Install(HarmonyInstance));
            Run("同车重复替换", () => ConversionRouting.Install(HarmonyInstance));
            Run("加载顺序", () => ModPairs.Register(HarmonyInstance));
            Run("翻译插件", () => Translation(HarmonyInstance));
            Run("场景顺序", () => SceneOrder.Install(HarmonyInstance));
            Run("任务菜单", () => SceneOrder.InstallMenu(HarmonyInstance));
            Run("场景退出", () => SceneDisposal.Install(HarmonyInstance));
            Run("社区模型读取", () => MeshAccess.Install(HarmonyInstance));
            Run("Puma 外观", () => PumaVisuals.Install(HarmonyInstance));
            Run("外观引用", () => VisualReferences.Install(HarmonyInstance));
            Run("缺失贴花", () => DecalCache.Install(HarmonyInstance));
        }

        static void Translation(HarmonyLib.Harmony harmony)
        {
            var plug = MelonMod.RegisteredMelons.FirstOrDefault(m => m.GetType().Assembly.GetName().Name == "XUnity.AutoTranslator.Plugin.MelonMod");
            if (plug == null)
                return;
            var core = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "XUnity.AutoTranslator.Plugin.Core");
            if (core == null || string.IsNullOrEmpty(core.Location) || core.ManifestModule.ModuleVersionId.ToString("N") != "ddb00b56fcfd4726a2f8d81c913b2696" || typeof(HarmonyLib.Harmony).Assembly.GetName().Version.ToString() != "2.10.2.0" || LegacyInterfaces.Hash(File.ReadAllBytes(core.Location)) != "38439539EE93FAC24660BE41DD3AC6235E04FD550DB48BE071918EABBDF909AB")
                return;
            var helper = core.GetType("XUnity.AutoTranslator.Plugin.Core.Fonts.FontHelper");
            var lookup = helper == null ? null : AccessTools.DeclaredMethod(helper, "GetTextMeshProFont", new[] { typeof(string) });
            if (lookup?.ReturnType == typeof(UnityEngine.Object) && lookup.IsStatic)
            {
                harmony.Patch(lookup, prefix: new HarmonyMethod(typeof(CommunityPlugin), nameof(FindFont)), postfix: new HarmonyMethod(typeof(CommunityPlugin), nameof(KeepFont)));
            }

            // HarmonyX already uses RuntimeDetour. The optional bridge for the
            // older Harmony implementation fails on this exact pair of versions.
            var type = core.GetType("XUnity.AutoTranslator.Plugin.Core.AutoTranslationPlugin", true);
            var method = AccessTools.DeclaredMethod(type, "InitializeHarmonyDetourBridgeSafe", Type.EmptyTypes);
            if (method == null || method.ReturnType != typeof(void))
                return;
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(CommunityPlugin), nameof(UseNativeHarmonyX)));
            Audit.Note("XUnity 使用加载器自带的 HarmonyX，跳过重复初始化旧桥接");
        }

        // Override and fallback may be set to the very same bundle. XUnity
        // uses separate caches and otherwise attempts to load the file twice.
        static readonly Dictionary<string, UnityEngine.Object> fonts = new Dictionary<string, UnityEngine.Object>(StringComparer.Ordinal);
        static bool FindFont(string __0, ref UnityEngine.Object __result)
        {
            if (string.IsNullOrEmpty(__0) || !fonts.TryGetValue(__0, out var font) || !font)
                return true;
            Audit.Repair("XUnity 主字体与备用字体共用已加载的资源");
            __result = font;
            return false;
        }

        static void KeepFont(string __0, UnityEngine.Object __result)
        {
            if (!string.IsNullOrEmpty(__0) && __result && fonts.Count < 8)
                fonts[__0] = __result;
        }

        static bool UseNativeHarmonyX() => false;
        void Report()
        {
            Run("内置机枪座", () => SceneDisposal.AfterModInit(HarmonyInstance));
            Run("组合检查", ModPairs.Report);
            Audit.ListMods();
            Audit.Save("启动后");
        }

        void OnSceneWasInitialized(int index, string name)
        {
            SceneDisposal.Loaded();
            SceneOrder.Flush();
            if (Audit.Active)
                Audit.Save("场景 " + name);
        }

        public override void OnApplicationQuit()
        {
            SceneDisposal.Quit();
            SceneOrder.EndScene();
            Audit.Save("退出");
        }

        public override void OnDeinitializeMelon()
        {
            MeshAccess.Clear();
            FuldaCatalog.Clear();
            fonts.Clear();
            Audit.Stop();
        }
    }

    internal static class DecalCache
    {
        internal static void Install(HarmonyLib.Harmony harmony)
        {
            if (!LegacyInterfaces.SupportedGame)
                return;
            var m = AccessTools.DeclaredMethod(typeof(GHPC.Effects.ImpactDecalsDatabaseScriptable), "TryGetCachedImpactDecalData");
            if (m == null || m.ReturnType != typeof(bool) || m.GetParameters().Length != 6)
                return;
            harmony.Patch(m, prefix: new HarmonyMethod(typeof(DecalCache), nameof(TryFind)));
        }

        static bool TryFind(GHPC.Effects.ImpactDecalsDatabaseScriptable __instance, AmmoType __0, ref GHPC.Effects.ImpactDecalDataScriptable __3, ref bool __result)
        {
            if (__instance.CachedData == null || __0 == null || __instance.CachedData.ContainsKey(__0.CachedIndex))
                return true;
            // Custom round with no entry in the current game cache. Same
            // behaviour as an existing null entry. No changes to hit logic.
            __3 = null;
            __result = false;
            Audit.MissingDecal(__0.Name);
            return false;
        }
    }

    internal static class Audit
    {
        static readonly object gate = new object ();
        static readonly List<string> notes = new List<string>();
        static readonly Dictionary<string, int> problems = new Dictionary<string, int>();
        static readonly HashSet<string> decals = new HashSet<string>();
        static string[] installed = Array.Empty<string>();
        static readonly Dictionary<string, int> repairs = new Dictionary<string, int>();
        static bool attention;
        internal static void Repair(string part, int count = 1)
        {
            if (count <= 0)
                return;
            lock (gate)
            {
                repairs.TryGetValue(part, out var old);
                if (old > 0 || repairs.Count < 40)
                    repairs[part] = old + count;
            }
        }

        internal static bool Active { get; private set; }

        static string Line(string text)
        {
            var s = (text ?? "").Split('\r', '\n')[0].Trim();
            return s.Length > 196 ? s.Substring(0, 196) : s;
        }

        internal static void Start()
        {
            Active = true;
            MelonLogger.ErrorCallbackHandler += Record;
            Application.logMessageReceivedThreaded += UnityLog;
        }

        internal static void Note(string message, bool check = false)
        {
            lock (gate)
            {
                notes.Add(message);
                attention |= check;
            }

            if (check)
                MelonLogger.Warning("[Community] " + message);
            else
                MelonLogger.Msg("[Community] " + message);
        }

        internal static void MissingDecal(string round)
        {
            lock (gate)
                if (decals.Count < 32)
                    decals.Add(Line(round));
        }

        static void UnityLog(string text, string stack, LogType type)
        {
            if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert)
                Record("Unity", Line(text) + " " + Line(stack));
        }

        static void Record(string source, string message)
        {
            var item = Line(source) + "  " + Line(message);
            lock (gate)
            {
                if (problems.TryGetValue(item, out int c))
                    problems[item] = c + 1;
                else if (problems.Count < 60)
                    problems[item] = 1;
            }
        }

        internal static void ListMods()
        {
            installed = MelonMod.RegisteredMelons.Select(m => m.Info.Name + " " + m.Info.Version + "  [" + m.GetType().Assembly.GetName().Name + "]").OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();
            MelonLogger.Msg("[Community] Registered " + installed.Length + " mods. See UserData/GHPCModBridge.txt");
        }

        internal static void Stop()
        {
            MelonLogger.ErrorCallbackHandler -= Record;
            Application.logMessageReceivedThreaded -= UnityLog;
            Active = false;
        }

        internal static void Save(string stage)
        {
            if (!Active)
                return;
            try
            {
                var lines = new List<string>
                {
                    "GHPC Mod Bridge 0.1.0     " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "   " + stage,
                    "独立插件，仅显示本次运行。未安装的可选模组无需补装。",
                    ""
                };
                lock (gate)
                {
                    lines.Add(attention ? "有适配需要核对" : "当前已选适配未报告失败");
                    lines.AddRange(notes);
                    if (repairs.Count > 0)
                    {
                        lines.Add("");
                        lines.Add("本轮兼容处理");
                        lines.AddRange(repairs.OrderByDescending(p => p.Value).Select(p => p.Value + " × " + p.Key));
                    }

                    if (decals.Count > 0)
                        lines.Add("缺少对应贴花时略过该贴花   " + string.Join(" / ", decals));
                    lines.Add("");
                    lines.Add("运行时错误摘要，按来源合并，最多列出 60 项");
                    if (problems.Count == 0)
                        lines.Add("截至本次记录未收到错误事件");
                    else
                        lines.AddRange(problems.OrderByDescending(p => p.Value).Select(p => p.Value + " × " + p.Key));
                }

                lines.Add("");
                lines.Add("加载器已注册的模组   " + installed.Length);
                lines.AddRange(installed);
                lines.Add("");
                lines.Add("已注册不代表所有功能均经过验证。完整信息见 MelonLoader/Latest.log 和 Player.log。");
                File.WriteAllLines(Path.Combine(MelonEnvironment.UserDataDirectory, "GHPCModBridge.txt"), lines, new UTF8Encoding(true));
            }
            catch (IOException e)
            {
                MelonLogger.Warning("Compatibility report: " + e.Message);
            }
            catch (UnauthorizedAccessException e)
            {
                MelonLogger.Warning("Compatibility report: " + e.Message);
            }
        }
    }
}
