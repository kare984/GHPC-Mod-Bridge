using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;

namespace CommunityCompatibility
{
    // Challenger consumes both vanilla property calls. Puma runs at Priority.Last
    // and needs those calls to attach its own vehicle-specific checks.
    internal static class ChallengerPuma
    {
        internal static bool Combined { get; private set; }

        internal static HarmonyMethod Handler(string challengerOwner, string pumaOwner)
        {
            return new HarmonyMethod(typeof(ChallengerPuma), nameof(Combine))
            {
                priority = Priority.Low,
                after = new[]
                {
                    challengerOwner
                },
                before = new[]
                {
                    pumaOwner
                }
            };
        }

        static IEnumerable<CodeInstruction> Combine(IEnumerable<CodeInstruction> instructions)
        {
            Combined = false;
            var code = new List<CodeInstruction>(instructions);
            var property = AccessTools.PropertyGetter(typeof(GHPC.IArmor), "IsEra");
            var sites = new List<int>(2);
            for (int i = 2; i < code.Count; i++)
            {
                // On initial registration or removal of Challenger the unmodified
                // game calls can already be present. Leave these alone.
                if (code[i].Calls(property))
                    return code;
                if (code[i].opcode != OpCodes.Call || !(code[i].operand is System.Reflection.MethodInfo check) || check.DeclaringType?.FullName != "ModmakerVehicle.VehicleEraLimit" || check.DeclaringType.Assembly.GetName().Name != "Challenger2TES" || check.Name != "CanTrigger")
                    continue;
                if (code[i - 1].opcode != OpCodes.Ldarg_0 || !code[i - 2].IsLdloc() || code[i].blocks.Count != 0)
                    return code;
                sites.Add(i);
            }

            if (sites.Count != 2)
                return code;
            // Preserve the original branch and all its labels. Reload its local
            // without copying labels or exception boundaries. After Puma's pass
            // the stack holds Challenger's bool and Puma's bool, then one bool.
            for (int n = sites.Count - 1; n >= 0; n--)
            {
                int i = sites[n];
                var load = code[i - 2];
                code.InsertRange(i + 1, new[] { new CodeInstruction(load.opcode, load.operand), new CodeInstruction(OpCodes.Callvirt, property), new CodeInstruction(OpCodes.And) });
            }

            Combined = true;
            return code;
        }
    }
}
