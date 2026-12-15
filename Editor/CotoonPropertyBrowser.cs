using System;
using System.Collections.Generic;
using System.Linq;
using jp.lilxyzw.shadercore;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

namespace Cotoon.Editor
{
    // Keep Shader Core's property editors, including their locks, texture pickers,
    // undo and keyword callbacks. Only their surrounding rows are filtered.
    internal sealed class CotoonPropertyBrowser : VisualElement
    {
        enum Page { All, Basic, Lighting, Shadows, Face, Edges, Surface, Effects, Render }
        static readonly string[] Pages = {
            "All parameters", "Base maps", "Lighting", "Shadows", "Face and eyes",
            "Contours", "Surface", "Effects", "Rendering"
        };

        readonly Material[] materials;
        readonly string shaderPath;
        readonly List<Item> items = new();
        readonly Dictionary<VisualElement,StyleEnum<DisplayStyle>> containers = new();
        readonly Dictionary<Foldout,bool> expanded = new();
        readonly ToolbarSearchField search = new() { name = "ct-search" };
        readonly Button[] tabs = new Button[Pages.Length];
        readonly Button changed, ids, expand, collapse, clear, matchCase;
        readonly Label count = new() { name = "ct-count" };
        readonly Label empty = new() { name = "ct-empty" };
        readonly Label notes = new() { name = "ct-internal" };
        readonly Dictionary<Foldout,string> sections;
        readonly IMGUIContainer renderSettings;
        readonly bool fur;
        readonly List<VisualElement> captions = new();
        readonly HashSet<VisualElement> shown = new();
        readonly HashSet<string> matches = new();
        readonly HashSet<string> modified = new();
        readonly bool dark = EditorGUIUtility.isProSkin;
        bool changesOnly, showIds, sensitive;
        Page page;

        sealed class Item
        {
            internal IMaterialPropertyElement field;
            internal string name, group, keywords;
            internal Page page;
            internal bool header, moduleSwitch;
            internal Foldout section;
            internal VisualElement row;
            internal readonly List<VisualElement> path = new();
        }

        static Page Classify(string group, string name)
        {
            if (name.StartsWith("_CTSclera") || name.StartsWith("_Eye") ||
                name.StartsWith("_SkinTransmission") || name.StartsWith("_com_cotoon_shade_SDF"))
                return Page.Face;
            if (name == "_CTShadowBias") return Page.Shadows;
            if (name == "_ScreenRimQuality") return Page.Edges;
            return group switch {
                "Main" => Page.Basic,
                "Baked Volume GI" or "LTCGI" or "Multi Light Limits" or "Lighten" => Page.Lighting,
                "Shade" or "Cast Shadow" or "Rim Shade" => Page.Shadows,
                "Outline" or "Backlight" or "Rim Light" => Page.Edges,
                "Nearer" or "Distance Fade" or "Emission" => Page.Effects,
                "__Stencil" or "__Rendering" or "ForwardAdd" => Page.Render,
                _ => Page.Surface
            };
        }

        // Common art terms also work when Shader Core is set to another language.
        static string Aliases(string group,string name)
        {
            if (name == "_CTShadowBias") return "头发 发影 阴影偏移 偏置 自阴影 hair bias";
            if (name.StartsWith("_CTSclera") || name.StartsWith("_Eye")) return "眼睛 眼白 虹膜 瞳孔 eye iris sclera";
            if (name.StartsWith("_CTScreenRim") || name == "_ScreenRimQuality") return "屏幕空间边缘光 轮廓 深度 screen rim";
            if (name.StartsWith("_SkinTransmission")) return "皮肤 透光 SSS";
            if (name.StartsWith("_com_cotoon_shade_SDF")) return "脸部 面部 阴影 SDF";
            if (name == "_DarkAmbientFloor") return "暗部托底 亮度";
            if (name == "_DarkTintProtection") return "暗部保色";
            if (name == "_NormalScale") return "法线强度 normal scale";
            if (name == "_BaseTexture") return "基础 主贴图 底色 _MainTex main texture albedo";
            if (name == "_UseLTCGI") return "_LTCGI";
            if (name.EndsWith("_Enable")) return "开关 启用 enable";
            return group switch {
                "Main" => "基础 主贴图", "Outline" => "描边 轮廓", "Fur" => "毛发 绒毛",
                "Shade" => "明暗 色阶 阴影渐变 色带 ramp", "Cast Shadow" => "实时投影 阴影 软影",
                "Rim Shade" => "边缘阴影", "Backlight" => "背光 逆光", "Rim Light" => "边缘光",
                "Baked Volume GI" => "烘焙 体积光 探针", "Multi Light Limits" => "多灯 强光 过曝 亮度",
                "Lighten" => "提亮", "Hair Specular" => "头发 发丝高光", "Specular" => "高光",
                "Stockings" => "丝袜", "Fabric Sheen" => "布料 丝绸", "MatCaps" => "材质球",
                "Details" => "细节 贴图", "Environment Reflection" => "环境反射 金属",
                "Emission" => "自发光", "Distance Fade" => "距离淡出", "Nearer" => "拉近",
                "__Stencil" => "模板测试 刘海投影 假影 bangs fringe", "__Rendering" or "ForwardAdd" => "渲染 混合 剔除",
                _ => ""
            };
        }

        internal CotoonPropertyBrowser(Material[] materials,string shaderPath,VisualElement properties,
            Dictionary<Foldout,string> sections)
        {
            name = "cotoon-parameter-browser";
            this.materials = materials;
            this.shaderPath = shaderPath;
            this.sections = sections;
            fur = materials.Any(m => m.shader.name == "CotoonFur");
            renderSettings = properties.parent?.Children().OfType<IMGUIContainer>().LastOrDefault();
            if (renderSettings != null)
            {
                renderSettings.style.flexGrow = 0;
                renderSettings.style.minHeight = 68;
            }
            style.marginLeft = style.marginRight = 5;
            style.marginTop = 4;
            var bar = Row();
            search.style.flexGrow = 1;
            search.style.minWidth = 70;
            search.style.width = 0;
            bar.Add(search);
            matchCase = ActionButton(bar, () => { sensitive = !sensitive; Filter(); });
            matchCase.text = "Aa";
            clear = ActionButton(bar, ClearFilters);
            count.style.minWidth = 56;
            count.style.unityTextAlign = TextAnchor.MiddleRight;
            count.style.fontSize = 11;
            count.style.marginRight = 2;
            bar.Add(count);

            var grid = Row();
            grid.style.flexWrap = Wrap.Wrap;
            for (int i=0; i<tabs.Length; ++i)
            {
                var index = (Page)i;
                var tab = tabs[i] = ActionButton(grid, () => { page = index; Filter(); });
                tab.name = "ct-page-" + index;
                tab.style.flexBasis = Length.Percent(30);
                tab.style.flexGrow = 1;
                tab.style.height = 24;
                tab.style.unityFontStyleAndWeight = FontStyle.Bold;
            }
            var tools = Row();
            tools.style.flexWrap = Wrap.Wrap;
            changed = ActionButton(tools, () => { changesOnly = !changesOnly; Filter(); });
            changed.name = "ct-changed";
            ids = ActionButton(tools, () => { showIds = !showIds; Filter(); });
            ids.name = "ct-identifiers";
            expand = ActionButton(tools, () => Open(true));
            collapse = ActionButton(tools, () => Open(false));
            foreach (var button in tools.Children()) button.style.flexGrow = 1;
            empty.style.whiteSpace = WhiteSpace.Normal;
            empty.style.marginTop = 4;
            Add(empty);
            notes.style.whiteSpace = WhiteSpace.Normal;
            notes.style.fontSize = 11;
            notes.style.marginTop = 4;
            Add(notes);

            Index(properties, sections);
            // The stock search walks the entire inspector and resets the display
            // of unrelated controls. Retire only that row for these two shaders.
            var stock = properties.parent?.Q<ToolbarSearchField>();
            if (items.Count > 0 && stock?.parent != null && stock.parent.parent == properties.parent)
                stock.parent.style.display = DisplayStyle.None;
            search.RegisterValueChangedCallback(_ => Filter());
            Localize();
        }

        VisualElement Row()
        {
            var line = new VisualElement();
            line.style.flexDirection = FlexDirection.Row;
            line.style.alignItems = Align.Center;
            line.style.marginTop = 2;
            Add(line);
            return line;
        }

        static Button ActionButton(VisualElement host, Action action)
        {
            var button = new Button(action);
            button.style.marginLeft = button.style.marginRight = 1;
            button.style.marginTop = button.style.marginBottom = 1;
            button.style.minHeight = 20;
            host.Add(button);
            return button;
        }

        void Select(Button button,bool on)
        {
            button.style.backgroundColor = on
                ? new StyleColor(dark ? new Color(.45f,.85f,.77f) : new Color(.06f,.4f,.36f))
                : new StyleColor(StyleKeyword.Null);
            button.style.color = on ? new StyleColor(dark ? new Color(.06f,.15f,.16f) : Color.white)
                : new StyleColor(StyleKeyword.Null);
        }

        void Index(VisualElement properties,Dictionary<Foldout,string> sections)
        {
            foreach (var element in properties.Query<VisualElement>().Build())
            {
                if (element is not IMaterialPropertyElement field || field.Property == null) continue;
                var id = field.Property.name;
                var row = element.parent;
                if (row == null) continue;
                // Shader Core takes drawer attributes from the first shader in a
                // mixed selection. Respect Fur's SCHide regardless of selection order.
                if (fur && id is "_Cutoff" or "_CTUseDither" or "_CTDitherTex")
                {
                    row.style.display = DisplayStyle.None;
                    continue;
                }
                // Number boxes and the slider inside SCMinMax edit one vector.
                if (row.parent is IMaterialPropertyElement owner && owner.Property?.name == id) continue;
                var item = new Item { name = id, field = field, row = row };
                for (var p = row; p != null && p != properties; p = p.parent)
                {
                    if (p is Foldout fold && sections.TryGetValue(fold,out var key))
                    {
                        item.group = key;
                        item.section = fold;
                    }
                    if (p == row || p is Foldout || p.GetType().Name == "SCBox")
                    {
                        item.path.Add(p);
                        containers.TryAdd(p,p.style.display);
                    }
                }
                // Texture tiling/offset lives in a separate collapsible sibling.
                if (element.GetType().Name == "SCScaleOffset" && row.parent?.parent is VisualElement parent)
                {
                    int index = parent.IndexOf(row.parent);
                    if (index > 0 && parent[index-1] is Toggle arrow)
                    {
                        item.path.Add(arrow);
                        containers.TryAdd(arrow,arrow.style.display);
                    }
                }
                item.page = Classify(item.group,id);
                item.moduleSwitch = id.EndsWith("_Enable");
                item.header = item.moduleSwitch || item.path.OfType<Foldout>().Any(f => !sections.ContainsKey(f) && id.EndsWith("MaskChannel"));
                if (!item.header) FitRow(element,row);
                items.Add(item);
            }
        }

        static void FitRow(VisualElement element, VisualElement row)
        {
            row.style.minWidth = row.contentContainer.style.minWidth = 0;
            row.style.minHeight = 23;
            element.style.minWidth = 0;
            element.style.minHeight = 19;
            // The IMGUI colour picker has no intrinsic height in a narrow UI Toolkit host.
            if (element is ColorField && element.Q<IMGUIContainer>() is IMGUIContainer picker)
            {
                picker.style.height = 18;
                row.style.minHeight = 26;
            }
            var label = element.Children().OfType<Label>().FirstOrDefault();
            if (label == null || string.IsNullOrWhiteSpace(label.text)) return;
            label.style.minWidth = 0;
            label.style.maxWidth = 154;
            label.style.width = Length.Percent(41);
            label.style.whiteSpace = WhiteSpace.NoWrap;
            label.style.overflow = Overflow.Hidden;
            label.style.textOverflow = TextOverflow.Ellipsis;
            label.style.paddingRight = 4;
            label.style.flexShrink = 0;
            if (element.GetType().Name is "SCRemap" or "SCScaleOffset")
            {
                element.style.flexDirection = FlexDirection.Column;
                element.style.alignItems = Align.Stretch;
                label.style.width = StyleKeyword.Auto;
            }
            else if (element is PopupField<int>) element.style.flexGrow = 1;
        }

        // Shader Core falls back to English for its shared keys when it has no
        // language pack. Use Cotoon's existing translations within this view only.
        void LocalizeSharedFields()
        {
            if (SCL10n.L("Panel language") != "zh-CN") return;
            var path = System.IO.Path.GetDirectoryName(shaderPath) + "/lang/";
            var words = SCModule.LoadLocalizationDirect("zh-CN",path);
            foreach (var pair in sections)
            {
                string key = pair.Value == "Main" ? "__Main" : pair.Value;
                if (key.StartsWith("__") && words.TryGetValue(key,out var title)) pair.Key.text = title;
            }
            foreach (var item in items)
            {
                var element = (VisualElement)item.field;
                string key = item.field.Property.displayName;
                var label = element.Children().OfType<Label>().FirstOrDefault();
                if (label != null && !string.IsNullOrWhiteSpace(label.text))
                {
                    string full = key.StartsWith("__") && words.TryGetValue(key,out var text)
                        ? text : item.field.LocalizedLabel;
                    if (string.IsNullOrEmpty(full)) continue;
                    if (full.Contains('（') || string.IsNullOrEmpty(label.tooltip)) label.tooltip = full;
                    // Keep units on screen. Longer hints remain searchable and available on hover.
                    int split = full.IndexOf('（');
                    label.text = item.field.LocalizedLabel = key == "Screen Rim Width" ? "宽度 (1080p px)" :
                        split > 0 && !full.EndsWith("米）") ? full.Substring(0,split) : full;
                }
                if (element.GetType().Name != "SCRemap") continue;
                var buttons = element.Query<Button>().ToList();
                if (buttons.Count == 2 && words.TryGetValue("__Invert",out string invert))
                {
                    buttons[0].text = SCL10n.L("Identity");
                    buttons[1].text = invert;
                }
            }
        }

        internal void Localize()
        {
            SCL10n.Load(shaderPath);
            LocalizeSharedFields();
            for (int i=0; i<tabs.Length; ++i) tabs[i].text = SCL10n.L(Pages[i]);
            search.tooltip = SCL10n.L("Find by label, section or property ID");
            clear.text = SCL10n.L("Clear filters");
            matchCase.tooltip = SCL10n.L("Match case");
            changed.text = SCL10n.L("Changed only");
            changed.tooltip = SCL10n.L("Compare with shader defaults");
            ids.text = SCL10n.L("Property IDs");
            ids.tooltip = SCL10n.L("Click an ID to copy it");
            expand.text = SCL10n.L("Expand");
            collapse.text = SCL10n.L("Collapse");
            empty.text = SCL10n.L("No matching parameters. Clear filters or check the selected modules.");
            notes.text = SCL10n.L("_UseLTCGI synchronizes _LTCGI automatically.") +
                (fur ? " " + SCL10n.L("Fur uses noise clipping. _Cutoff, _CTDitherTex and _CTUseDither are unused.") : "");
            foreach (var i in items)
            {
                var label = ((VisualElement)i.field).Children().OfType<Label>().FirstOrDefault();
                i.keywords = string.Join(" ",i.name,i.field.Property.displayName,i.field.LocalizedLabel,label?.tooltip,
                    i.group,i.section?.text,Aliases(i.group,i.name),
                    i.name.Contains("Mask") ? "遮罩 蒙版 マスク" : "",
                    i.field.GetType().Name == "SCScaleOffset" ? "平铺 偏移 tiling offset" : "");
            }
            Filter();
        }

        internal void OpenCommon()
        {
            ClearFilters();
            foreach (var pair in sections)
                if (pair.Value is "Main" or "Shade" or "Cast Shadow" or "Outline" or "Fur" or "Baked Volume GI" or "Backlight")
                    pair.Key.value = true;
        }

        void ClearFilters()
        {
            page = Page.All;
            changesOnly = sensitive = false;
            search.SetValueWithoutNotify("");
            Filter();
        }

        void Open(bool open)
        {
            foreach (var element in containers.Keys)
                if (element is Foldout fold && fold.style.display != DisplayStyle.None) fold.value = open;
        }

        void Filter()
        {
            var words = (search.value ?? "").Split(new[]{' ', '\t','　'}, StringSplitOptions.RemoveEmptyEntries);
            bool active = page != Page.All || changesOnly || words.Length != 0;
            var comparison = sensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
            if (changesOnly) ReadChanges();
            matches.Clear();
            shown.Clear();
            var unique = new HashSet<string>();
            foreach (var item in items)
            {
                unique.Add(item.name);
                if (page != Page.All && item.page != page) continue;
                if (changesOnly && !modified.Contains(item.name)) continue;
                if (!words.All(w => item.keywords.IndexOf(w,comparison) >= 0)) continue;
                matches.Add(item.name);
                shown.UnionWith(item.path);
            }
            // A matched child must keep its module's master switch available.
            foreach (var item in items)
                if (item.moduleSwitch && item.section != null && shown.Contains(item.section))
                    shown.UnionWith(item.path);
            foreach (var pair in containers)
            {
                var node = pair.Key;
                bool show = !active || shown.Contains(node);
                node.style.display = show ? pair.Value : new StyleEnum<DisplayStyle>(DisplayStyle.None);
                if (node is not Foldout fold || !show) continue;
                if (active)
                {
                    expanded.TryAdd(fold,fold.value);
                    fold.SetValueWithoutNotify(true);
                }
                else if (expanded.TryGetValue(fold,out var restore)) fold.SetValueWithoutNotify(restore);
            }
            if (!active) expanded.Clear();
            bool focused = words.Length != 0 || changesOnly;
            bool render = page is Page.Render or Page.All;
            const string builtIn = "Render Queue m_CustomRenderQueue 渲染队列 Enable GPU Instancing m_EnableInstancingVariants 实例化 Double Sided GI m_DoubleSidedGI 双面全局光照";
            bool drawSettings = renderSettings != null && render && !changesOnly && words.All(w => builtIn.IndexOf(w,comparison) >= 0);
            if (renderSettings != null) renderSettings.style.display = drawSettings ? DisplayStyle.Flex : DisplayStyle.None;
            foreach (var pair in sections)
            {
                if (active && !shown.Contains(pair.Key)) continue;
                var fold = pair.Key;
                if (fold.Q<Label>("ct-guide") is Label help)
                    help.style.display = focused || help.text == "" ? DisplayStyle.None : DisplayStyle.Flex;
                if (fold.Q("ct-actions") is VisualElement actions)
                    actions.style.display = focused && pair.Value != "__Stencil" ? DisplayStyle.None : DisplayStyle.Flex;
            }
            for (int i=0; i<tabs.Length; ++i) Select(tabs[i],(int)page == i);
            Select(changed,changesOnly);
            Select(ids,showIds);
            Select(matchCase,sensitive);
            clear.SetEnabled(active || sensitive);
            count.text = matches.Count + " / " + unique.Count;
            empty.style.display = matches.Count == 0 && !drawSettings ? DisplayStyle.Flex : DisplayStyle.None;
            notes.style.display = page == Page.Render && !focused || words.Any(w =>
                w.Length >= 4 && notes.text.IndexOf(w,comparison) >= 0) ? DisplayStyle.Flex : DisplayStyle.None;
            UpdateCaptions();
        }

        void UpdateCaptions()
        {
            foreach (var caption in captions) caption.RemoveFromHierarchy();
            captions.Clear();
            if (!showIds) return;
            var drawn = new HashSet<string>();
            foreach (var item in items)
            {
                if (!matches.Contains(item.name) || !drawn.Add(item.name)) continue;
                var host = item.header ? item.path.OfType<Foldout>().FirstOrDefault()?.contentContainer : item.row.parent;
                if (host == null) continue;
                var label = new Label(item.name) { tooltip = item.name + "\n" + ids.tooltip };
                label.name = "ct-id-" + item.name;
                label.style.fontSize = 10;
                label.style.color = dark ? new Color(.58f,.83f,.79f) : new Color(.04f,.32f,.28f);
                label.style.marginLeft = 14;
                label.style.overflow = Overflow.Hidden;
                label.style.textOverflow = TextOverflow.Ellipsis;
                label.RegisterCallback<ClickEvent>(e => {
                    GUIUtility.systemCopyBuffer = item.name;
                    e.StopPropagation();
                });
                if (item.header) host.Insert(0,label);
                else host.Insert(Math.Max(0,host.IndexOf(item.row)),label);
                captions.Add(label);
            }
        }

        readonly HashSet<string> previous = new();
        internal void RefreshChanges()
        {
            if (!changesOnly) return;
            previous.Clear();
            previous.UnionWith(modified);
            ReadChanges();
            if (!previous.SetEquals(modified)) Filter();
        }

        void ReadChanges()
        {
            modified.Clear();
            foreach (var m in materials)
            {
                if (!CotoonStylePresets.IsCotoon(m)) continue;
                var shader = m.shader;
                foreach (var item in items)
                {
                    string id = item.name;
                    if (modified.Contains(id)) continue;
                    int i = shader.FindPropertyIndex(id);
                    if (i < 0) continue;
                    bool different = shader.GetPropertyType(i) switch {
                        ShaderPropertyType.Texture => m.GetTexture(id) ||
                            (!shader.GetPropertyFlags(i).HasFlag(ShaderPropertyFlags.NoScaleOffset) &&
                            (m.GetTextureScale(id) != Vector2.one || m.GetTextureOffset(id) != Vector2.zero)),
                        ShaderPropertyType.Int => m.GetInteger(id) != shader.GetPropertyDefaultIntValue(i),
                        ShaderPropertyType.Color => (Vector4)m.GetColor(id) != shader.GetPropertyDefaultVectorValue(i),
                        ShaderPropertyType.Vector => m.GetVector(id) != shader.GetPropertyDefaultVectorValue(i),
                        _ => !Mathf.Approximately(m.GetFloat(id),shader.GetPropertyDefaultFloatValue(i))
                    };
                    if (different) modified.Add(id);
                }
            }
        }
    }
}
