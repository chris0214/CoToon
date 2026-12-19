using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Op = Cotoon.Editor.CotoonConversion.Action;

namespace Cotoon.Editor
{
    internal sealed class CotoonConversionWindow : EditorWindow
    {
        [SerializeField] private GameObject avatar;
        [SerializeField] private bool tune;
        private CotoonConversion.Scan scan;
        private bool dirty = true;
        private string message, blocked, gate;
        private MessageType severity;
        private Vector2 scroll;

        [MenuItem("Cotoon/从 NonToon 转换", false, 10)]
        private static void Open()
        {
            var window = GetWindow<CotoonConversionWindow>("CoToon 材质转换");
            if (Selection.activeGameObject) window.SetAvatar(Selection.activeGameObject);
            window.Show();
            window.Focus();
        }

        private void OnEnable()
        {
            minSize = new Vector2(370, 360);
            Undo.undoRedoPerformed += HistoryChanged;
            Refresh();
        }

        private void OnDisable() => Undo.undoRedoPerformed -= HistoryChanged;
        private void OnFocus() => Refresh();
        private void OnHierarchyChange() => Refresh();
        private void OnProjectChange() => Refresh();
        private void HistoryChanged() { message = null; Refresh(); }
        private void Refresh() { dirty = true; Repaint(); }

        private void SetAvatar(GameObject value)
        {
            avatar = value;
            scroll = Vector2.zero;
            message = null;
            Refresh();
        }

        private void Run(Op action)
        {
            try
            {
                int count = CotoonConversion.Execute(avatar, action, tune);
                string verb = action switch {
                    Op.Original => "已还原", Op.Converted => "已切回 CoToon",
                    Op.AddedOnly => "已转换新增部件", _ => "已转换"
                };
                message = count == 0 ? "没有需要切换的材质槽。" : $"{verb}，共 {count} 个材质槽。保存场景可保留当前状态。";
                severity = MessageType.Info;
            }
            catch (Exception e)
            {
                message = e.Message;
                severity = MessageType.Error;
            }
            Refresh();
        }

        private void Command(string title, Op action, int height)
        {
            using (new EditorGUI.DisabledScope(scan.Count(action) == 0))
            {
                if (!GUILayout.Button(title, GUILayout.Height(height))) return;
                Run(action);
                GUIUtility.ExitGUI();
            }
        }

        private void OnGUI()
        {
            var evt = Event.current;
            if (evt.type == EventType.KeyDown && (Application.platform == RuntimePlatform.OSXEditor ? evt.command : evt.control) && !evt.alt &&
                (evt.keyCode == KeyCode.Z || (evt.keyCode == KeyCode.Y && !evt.shift)))
            {
                bool redo = evt.keyCode == KeyCode.Y || evt.shift;
                evt.Use();
                Undo.FlushUndoRecordObjects();
                if (redo) Undo.PerformRedo();
                else Undo.PerformUndo();
                GUIUtility.ExitGUI();
            }
            string reason = evt.type == EventType.Layout ? CotoonConversion.Blocked(avatar) : gate;
            if (evt.type == EventType.Layout && (dirty || reason != gate))
            {
                dirty = false;
                scan = null;
                gate = blocked = reason;
                if (blocked == null)
                {
                    try { scan = CotoonConversion.Inspect(avatar); }
                    catch (Exception e) { blocked = e.Message; }
                }
            }

            using var body = new EditorGUILayout.VerticalScope(EditorStyles.inspectorDefaultMargins);
            GUILayout.Space(6);
            EditorGUILayout.LabelField("NonToon   →   CoToon", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                var selected = (GameObject)EditorGUILayout.ObjectField(avatar, typeof(GameObject), true);
                if (selected != avatar) SetAvatar(selected);
                using (new EditorGUI.DisabledScope(!Selection.activeGameObject))
                    if (GUILayout.Button("使用所选角色", GUILayout.Width(92))) SetAvatar(Selection.activeGameObject);
                if (GUILayout.Button("刷新", GUILayout.Width(46))) Refresh();
            }
            if (scan == null)
            {
                EditorGUILayout.HelpBox(blocked ?? "请选中场景里的角色根物体。", MessageType.Info);
                return;
            }
            int fresh = scan.Count(Op.AddedOnly);
            int old = scan.Count(Op.Converted);
            int active = scan.Count(Op.Original);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField($"材质槽     待转换 {fresh}      使用原版 {old}      使用 CoToon {active}");
                tune = EditorGUILayout.ToggleLeft("对新副本应用「按部位精调」", tune);
                EditorGUILayout.LabelField(tune ? "按识别的部位调整光影。已生成的副本不会重调。"
                    : "保留原材质参数，按名称识别部位。包含隐藏的衣服和头发。", EditorStyles.wordWrappedMiniLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    Command("一键转换", Op.Convert, 30);
                    Command("只转换新增", Op.AddedOnly, 30);
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    Command("一键还原 · NonToon", Op.Original, 25);
                    Command("切回 CoToon", Op.Converted, 25);
                }
            }
            if (message != null) EditorGUILayout.HelpBox(message, severity);
            if (scan.invalid > 0)
                EditorGUILayout.HelpBox($"{scan.invalid} 个槽位缺少原材质或着色器，已跳过。请先恢复原资源和 NonToon。", MessageType.Warning);
            if (scan.slots.Count == 0)
                EditorGUILayout.HelpBox("没有找到 NonToon、NonToonFur 材质资源或这个角色的已转换副本。", MessageType.Info);

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField($"材质明细   ·   跳过 {scan.ignored} 项", EditorStyles.boldLabel);
                if (scan.record && GUILayout.Button("定位副本目录", GUILayout.Width(100)))
                    EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<DefaultAsset>(scan.record.Folder));
            }
            using (var view = new EditorGUILayout.ScrollViewScope(scroll))
            {
                scroll = view.scrollPosition;
                foreach (var group in scan.slots.GroupBy(s => (s.source, s.copy)))
                {
                    using var box = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
                    string role = group.Key.source && scan.roles.TryGetValue(group.Key.source, out var value) ? RoleName(value) : "原件丢失";
                    int added = group.Count(s => s.IsNew);
                    string status = added > 0 ? $"待转换 {added}" : $"原版 {group.Count(s => s.IsOriginal)}   CoToon {group.Count(s => s.IsConverted)}";
                    EditorGUILayout.LabelField($"{role}    ·    {group.Count()} 个槽位    ·    {status}", EditorStyles.miniBoldLabel);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        AssetButton(group.Key.source, "缺少原材质");
                        GUILayout.Label("→", GUILayout.Width(18));
                        AssetButton(group.Key.copy, "将新建副本");
                    }
                }
            }
            EditorGUILayout.HelpBox("只切换所选层级的材质引用，不修改动画或原材质。请保留原材质和 Assets/CotoonConversions 下的记录。撤销或还原会保留调好的副本。", MessageType.None);
        }

        private static void AssetButton(Material material, string missing)
        {
            using var scope = new EditorGUI.DisabledScope(!material);
            var content = material ? new GUIContent(material.name, AssetDatabase.GetAssetPath(material)) : new GUIContent(missing);
            if (GUILayout.Button(content, EditorStyles.miniButton, GUILayout.ExpandWidth(true), GUILayout.MinWidth(0)) && material)
            {
                Selection.activeObject = material;
                EditorGUIUtility.PingObject(material);
            }
        }

        private static string RoleName(CotoonMaterialRole role) => role switch
        {
            CotoonMaterialRole.Face => "脸部", CotoonMaterialRole.Hair => "头发", CotoonMaterialRole.Skin => "皮肤",
            CotoonMaterialRole.Eye => "眼睛", CotoonMaterialRole.Cloth => "服装", CotoonMaterialRole.Fur => "毛发",
            CotoonMaterialRole.Effect => "特效", CotoonMaterialRole.MetalHard => "硬质饰品", _ => "未识别部位"
        };
    }
}
