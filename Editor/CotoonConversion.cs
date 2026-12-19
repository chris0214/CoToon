using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using static Cotoon.Editor.CotoonStylePresets;
using static Cotoon.Editor.NonToonMaterialConverter;
using Binding = Cotoon.Editor.CotoonConversionRecord.Binding;
using Object = UnityEngine.Object;

namespace Cotoon.Editor
{
    internal static class CotoonConversion
    {
        internal enum Action { Convert, AddedOnly, Original, Converted }

        internal sealed class Slot
        {
            internal Renderer renderer;
            internal string id;
            internal int index;
            internal Material current, source, copy;
            internal bool known;
            internal bool IsOriginal => source && current == source;
            internal bool IsConverted => copy && current == copy;
            internal bool CanRestore => IsConverted && source && source.shader && source.shader.name != "Hidden/InternalErrorShader";
            internal bool CanShow => IsOriginal && known && IsCotoon(copy);
            internal bool IsNew => IsOriginal && !known;
            internal bool Matches(Action action) => action switch
            {
                Action.Original => CanRestore,
                Action.Converted => CanShow,
                Action.AddedOnly => IsNew,
                _ => CanShow || IsNew
            };
        }

        internal sealed class Scan
        {
            internal string owner;
            internal CotoonConversionRecord record;
            internal readonly List<Slot> slots = new();
            internal readonly Dictionary<Material, CotoonMaterialRole> roles = new();
            internal int ignored, invalid;
            internal int Count(Action action) => slots.Count(s => s.Matches(action));
        }

        internal static string Blocked(GameObject root)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || AnimationMode.InAnimationMode())
                return "请先退出播放或动画预览，并等待编译结束。";
            if (!root || EditorUtility.IsPersistent(root) || !root.scene.isLoaded ||
                EditorSceneManager.IsPreviewScene(root.scene) || PrefabStageUtility.GetPrefabStage(root) != null)
                return "请在普通场景的层级窗口中选择角色根物体。预制体请先拖入场景。";
            if (string.IsNullOrEmpty(root.scene.path) || string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(root.scene.path)))
                return "请先保存一次新场景（Ctrl+S），方便以后找回这个角色的转换记录。";
            return null;
        }

        internal static Scan Inspect(GameObject root)
        {
            string reason = Blocked(root);
            if (reason != null) throw new InvalidOperationException(reason);
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            var objects = new Object[renderers.Length + 1];
            objects[0] = root;
            Array.Copy(renderers, 0, objects, 1, renderers.Length);
            var ids = new GlobalObjectId[objects.Length];
            GlobalObjectId.GetGlobalObjectIdsSlow(objects, ids);
            if (ids[0].targetObjectId == 0) throw new InvalidOperationException("无法识别角色，请保存场景后重试。");
            var scan = new Scan { owner = ids[0].ToString() };
            scan.record = CotoonConversionRecord.Find(scan.owner);
            var history = scan.record ? scan.record.bindings : new List<Binding>();
            var slots = history.ToLookup(b => (b.rendererId, b.index));
            var copies = history.Where(b => b.source && IsCotoon(b.copy)).ToLookup(b => b.source, b => b.copy);
            for (int r = 0; r < renderers.Length; r++)
            {
                var renderer = renderers[r];
                if ((renderer.hideFlags & (HideFlags.NotEditable | HideFlags.DontSaveInEditor)) != 0 ||
                    (renderer.gameObject.hideFlags & HideFlags.DontSaveInEditor) != 0 || ids[r + 1].targetObjectId == 0)
                {
                    scan.ignored++;
                    continue;
                }

                var materials = renderer.sharedMaterials;
                var id = ids[r + 1].ToString();
                for (int i = 0; i < materials.Length; i++)
                {
                    var current = materials[i];
                    if (!current) continue;
                    // The recorded slot AND the live reference must match. A manual
                    // replacement, removed slot or renamed object never triggers a blind reset.
                    var match = slots[(id, i)].LastOrDefault(b => b.copy == current || b.source == current);
                    var slot = new Slot { renderer = renderer, current = current, index = i, id = id };
                    if (match != null && match.copy == current)
                    {
                        slot.source = match.source;
                        slot.copy = current;
                        slot.known = true;
                        if (!slot.CanRestore) scan.invalid++;
                    }
                    else if (Target(current) != null && EditorUtility.IsPersistent(current))
                    {
                        slot.source = current;
                        slot.copy = copies[current].LastOrDefault();
                        slot.known = match != null && IsCotoon(match.copy);
                        if (slot.known) slot.copy = match.copy;
                    }
                    else { scan.ignored++; continue; }
                    scan.slots.Add(slot);
                }
            }
            foreach (var group in scan.slots.Where(s => s.source).GroupBy(s => s.source))
            {
                var source = group.Key;
                var role = Target(source) == "CotoonFur" ? CotoonMaterialRole.Fur : DetectRole(source);
                if (role == CotoonMaterialRole.Auto)
                {
                    var guesses = group.Select(s => DetectNamedRole(s.renderer.name))
                        .Where(v => v != CotoonMaterialRole.Auto).Distinct().ToArray();
                    if (guesses.Length == 1) role = guesses[0];
                }
                scan.roles[source] = role;
            }
            return scan;
        }

        internal static int Execute(GameObject root, Action action, bool tune = false)
        {
            // Always resolve from the current hierarchy, never from stale UI rows.
            var scan = Inspect(root);
            var plan = scan.slots.Where(s => s.Matches(action)).ToList();
            if (plan.Count == 0) return 0;
            var pending = plan.Where(s => s.IsNew).ToArray();
            if (pending.Length > 0) Prepare(root, scan, pending, tune);

            // Asset imports can run project callbacks. Validate every slot before the first write.
            var swaps = new Dictionary<Renderer, Material[]>();
            foreach (var slot in plan)
            {
                if (!slot.renderer || !slot.renderer.transform.IsChildOf(root.transform))
                    throw new InvalidOperationException("角色层级已变化，请重新扫描。");
                if (!swaps.TryGetValue(slot.renderer, out var materials))
                    swaps.Add(slot.renderer, materials = slot.renderer.sharedMaterials);
                var next = action == Action.Original ? slot.source : slot.copy;
                if (!next || slot.index >= materials.Length || materials[slot.index] != slot.current)
                    throw new InvalidOperationException("材质槽已变化，请重新扫描。");
                materials[slot.index] = next;
            }
            var title = action == Action.Original ? "CoToon 还原原材质" : "CoToon 切换材质";
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(title);
            try
            {
                // Keep the copies and their provenance across Undo. Redo, A/B and
                // later conversions must refer to the exact same tuned materials.
                Undo.RegisterCompleteObjectUndo(swaps.Keys.Cast<Object>().ToArray(), title);
                foreach (var swap in swaps)
                {
                    swap.Key.sharedMaterials = swap.Value;
                    if (PrefabUtility.IsPartOfPrefabInstance(swap.Key))
                        PrefabUtility.RecordPrefabInstancePropertyModifications(swap.Key);
                }
                Undo.CollapseUndoOperations(group);
            }
            catch
            {
                Undo.RevertAllDownToGroup(group);
                throw;
            }
            finally { Undo.IncrementCurrentGroup(); }
            SceneView.RepaintAll();
            return plan.Count;
        }

        private static void Prepare(GameObject root, Scan scan, Slot[] pending, bool tune)
        {
            var created = new Dictionary<Material, Material>();
            try
            {
                foreach (var slot in pending)
                {
                    if (slot.copy) continue;
                    if (!created.TryGetValue(slot.source, out var copy))
                    {
                        copy = Create(slot.source, scan.roles[slot.source], tune);
                        created.Add(slot.source, copy);
                    }
                    slot.copy = copy;
                }
                if (!scan.record) scan.record = CotoonConversionRecord.Create(root, scan.owner);
                if (!AssetDatabase.IsOpenForEdit(scan.record)) throw new InvalidOperationException("转换记录不可写。");
                foreach (var item in created)
                {
                    string file = CotoonConversionRecord.FileStem(item.Key.name) + "_CoToon.mat";
                    var path = AssetDatabase.GenerateUniqueAssetPath(scan.record.Folder + "/" + file);
                    AssetDatabase.CreateAsset(item.Value, path);
                    if (!AssetDatabase.Contains(item.Value)) throw new InvalidOperationException($"未能保存 {file}。");
                    AssetDatabase.SaveAssetIfDirty(item.Value);
                }
                scan.record.Save(pending.Select(s => new Binding {
                    rendererId = s.id, index = s.index, source = s.source, copy = s.copy
                }).ToList());
            }
            finally
            {
                foreach (var copy in created.Values)
                    if (copy && !AssetDatabase.Contains(copy)) Object.DestroyImmediate(copy);
            }
        }
    }
}
