using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using MelonLoader;
using UnityEngine;
using UnityEngine.Rendering;
using U = UnityEngine.Object;

namespace CommunityCompatibility
{
    // Copy the streams of these three non-readable, static meshes once.
    // Never change the source, a global mesh getter or a prefab on disk.
    internal static class MeshAccess
    {
        internal const string HuHash = "D197B5EDEE81C4260000B654EFD643652F2965F73AD07DC9377F5B91AC34012F";
        static readonly Dictionary<Mesh, Mesh> copies = new Dictionary<Mesh, Mesh>();
        internal static void Install(HarmonyLib.Harmony h)
        {
            if (!LegacyInterfaces.SupportedGame || SystemInfo.graphicsDeviceType != GraphicsDeviceType.Direct3D11)
                return;
            if (LegacyInterfaces.FuldaSupported)
            {
                var fulda = MelonMod.RegisteredMelons.FirstOrDefault(m => m.GetType().Assembly.GetName().Name == "FuldaExpansion1989");
                if (fulda != null)
                    foreach (var n in new[]
                    {
                        "T55AMV+<Convert>d__6",
                        "T62MV+<Convert>d__24"
                    }

                    )
                    {
                        var type = fulda.GetType().Assembly.GetType("Fulda1989." + n, true);
                        h.Patch(AccessTools.DeclaredMethod(type, "MoveNext"), transpiler: new HarmonyMethod(typeof(MeshAccess), nameof(CheckClone)));
                    }
            }

            var hu = MelonMod.RegisteredMelons.FirstOrDefault(m => m.GetType().FullName == "LeopardHU.Mod");
            if (hu != null && string.Equals(hu.MelonAssembly.Hash, HuHash, StringComparison.OrdinalIgnoreCase))
            {
                var type = hu.GetType().Assembly.GetType("LeopardHU.HuArmorSet", true);
                h.Patch(AccessTools.DeclaredMethod(type, "InstallFrontMantlet", new[] { typeof(Transform), typeof(Transform) }), transpiler: new HarmonyMethod(typeof(MeshAccess), nameof(CheckReplay)));
            }
        }

        static IEnumerable<CodeInstruction> CheckReplay(IEnumerable<CodeInstruction> src)
        {
            // Only change the mesh selected as the source for the AAR cutaway.
            // The mod owns the cutaway. Its full barrel reference remains intact.
            var a = src.ToList();
            int substituted = 0;
            for (int i = 0; i < a.Count; i++)
            {
                var op = a[i];
                yield return op;
                if (op.opcode != OpCodes.Ldfld || !(op.operand is FieldInfo f) || f.Name != "frontFullBarrel")
                    continue;
                if (i + 1 >= a.Count)
                    continue;
                // The first 3 reads are Instantiate, vertices and GetTriangles.
                // The fourth reads the original's unmodified submesh count.
                if (++substituted <= 3)
                    yield return new CodeInstruction(OpCodes.Call, AccessTools.DeclaredMethod(typeof(MeshAccess), nameof(Replay)));
            }

            if (substituted != 4)
                throw new InvalidOperationException("HU AAR layout");
        }

        static IEnumerable<CodeInstruction> CheckClone(IEnumerable<CodeInstruction> src)
        {
            int count = 0;
            CodeInstruction previous = null;
            foreach (var op in src)
            {
                yield return op;
                if (op.opcode == OpCodes.Call && op.operand is MethodInfo m && m.DeclaringType == typeof(U) && m.Name == "Instantiate" && m.ReturnType == typeof(GameObject) && m.GetParameters().Length == 1 && previous?.operand is FieldInfo f && (f.Name == "t55amv_full" || f.Name == "t62mv_full"))
                {
                    count++;
                    yield return new CodeInstruction(OpCodes.Call, AccessTools.DeclaredMethod(typeof(MeshAccess), nameof(ForReparent)));
                }

                previous = op;
            }

            if (count != 1)
                throw new InvalidOperationException("Fulda clone layout");
        }

        static Mesh Replay(Mesh original)
        {
            if (!original || original.isReadable || original.name != "mesh_84")
                return original;
            return Get(original);
        }

        static GameObject ForReparent(GameObject instance)
        {
            if (!instance)
                return instance;
            foreach (var collider in instance.GetComponentsInChildren<MeshCollider>(true))
            {
                var source = collider.sharedMesh;
                if (!source || source.isReadable || !(source.name == "LRF" || source.name == "skirts.001"))
                    continue;
                var mesh = Get(source);
                if (mesh != source)
                    collider.sharedMesh = mesh;
            }

            return instance;
        }

        static Mesh Get(Mesh source)
        {
            if (copies.TryGetValue(source, out var cached))
                return cached ? cached : source;
            Mesh dest = null;
            try
            {
                int n = source.vertexCount, ns = source.subMeshCount;
                if (n <= 0 || n > 250000 || ns < 1 || ns > 32 || source.blendShapeCount != 0 || source.HasVertexAttribute(VertexAttribute.BlendWeight) || !source.HasVertexAttribute(VertexAttribute.Position))
                    throw new InvalidOperationException("non-static mesh");
                dest = new Mesh
                {
                    name = source.name,
                    hideFlags = HideFlags.DontSave
                };
                var layout = source.GetVertexAttributes();
                dest.SetVertexBufferParams(n, layout);
                if (source.vertexBufferCount != dest.vertexBufferCount || !dest.GetVertexAttributes().SequenceEqual(layout))
                    throw new InvalidOperationException("stream layout");
                for (int i = 0; i < source.vertexBufferCount; i++)
                {
                    int stride = source.GetVertexBufferStride(i);
                    if (stride != dest.GetVertexBufferStride(i) || stride < 4 || stride > 256)
                        throw new InvalidOperationException("stream stride");
                    var data = new byte[checked(n * stride)];
                    using (var vb = source.GetVertexBuffer(i))
                    {
                        if (vb == null || vb.count * vb.stride < data.Length)
                            throw new InvalidOperationException("vertex buffer");
                        vb.GetData(data);
                    }

                    dest.SetVertexBufferData(data, 0, 0, data.Length, i);
                }

                var parts = new SubMeshDescriptor[ns];
                int size = 0;
                for (int j = 0; j < ns; j++)
                {
                    var q = parts[j] = source.GetSubMesh(j);
                    if (q.topology != MeshTopology.Triangles || q.indexCount % 3 != 0 || q.indexStart < 0)
                        throw new InvalidOperationException("submesh range");
                    size = Math.Max(size, checked(q.indexStart + q.indexCount));
                }

                int width = source.indexFormat == IndexFormat.UInt32 ? 4 : 2;
                if (size < 3 || size > 1500000)
                    throw new InvalidOperationException("index range");
                var indices = new byte[size * width];
                using (var ib = source.GetIndexBuffer())
                {
                    if (ib == null || ib.count * ib.stride < indices.Length)
                        throw new InvalidOperationException("index buffer");
                    ib.GetData(indices);
                }

                dest.SetIndexBufferParams(size, source.indexFormat);
                dest.SetIndexBufferData(indices, 0, 0, indices.Length);
                dest.subMeshCount = ns;
                for (int j = 0; j < ns; j++)
                {
                    var q = parts[j];
                    dest.SetSubMesh(j, q, MeshUpdateFlags.DontRecalculateBounds);
                    var test = dest.GetIndices(j, false);
                    if (test.Length != q.indexCount)
                        throw new InvalidOperationException("index count");
                    for (int t = 0; t < test.Length; t++)
                    {
                        int ofs = (t + q.indexStart) * width;
                        int expected = width == 2 ? BitConverter.ToUInt16(indices, ofs) : BitConverter.ToInt32(indices, ofs);
                        if (test[t] != expected || test[t] + q.baseVertex < 0 || test[t] + q.baseVertex >= n)
                            throw new InvalidOperationException("index mismatch");
                    }
                }

                var b = source.bounds;
                dest.RecalculateBounds();
                if (dest.vertexCount != n || !(Vector3.Distance(dest.bounds.center, b.center) < .02f) || !(Vector3.Distance(dest.bounds.extents, b.extents) < .02f))
                    throw new InvalidOperationException("vertex bounds");
                dest.bounds = b;
                copies[source] = dest;
                Audit.Repair("读取模型 " + source.name + " 的原始网面，顶点 " + n + "，索引 " + size);
                return dest;
            }
            catch (Exception e)
            {
                if (dest)
                    U.Destroy(dest);
                copies[source] = null;
                Audit.Note("沿用原始模型 " + source.name + "，未能恢复可读网面 " + e.Message, true);
                return source;
            }
        }

        internal static void Clear()
        {
            foreach (var mesh in copies.Values)
                if (mesh)
                    U.Destroy(mesh);
            copies.Clear();
        }
    }
}
