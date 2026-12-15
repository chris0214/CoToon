using System;
using System.Collections.Generic;
using System.Linq;
using jp.lilxyzw.shadercore;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;
using static Cotoon.Editor.CotoonStylePresets;
using static Cotoon.Editor.CTRenderingModeElement;

#if !UNITY_6000_1_OR_NEWER
using MaterialProperty = jp.lilxyzw.shadercore.MaterialProperty;
#endif

namespace Cotoon.Editor
{
    public static class CotoonPanelController
    {
        public static Action<VisualElement, Material[]> OnBuildExtraHeaderActions;
        private const string HeaderName = "cotoon-panel-header";
        private const string ShadeGradient = "_com_cotoon_shade_ShadeGradientIndex";
        private const string SdfType = "_com_cotoon_shade_SDFType";
        private const string StockingsIndex = "_com_cotoon_stockings_StockingsGradientIndex";

        private static readonly string[] RoleNames = { "Auto", "Face", "Skin", "Hair", "Cloth", "Metal / Hard Surface", "Eye", "Fur", "Effect" };
        private static readonly (string Title, string Module)[] Folds = {
            ("Main", null), ("Outline", null), ("Fur", null), ("Backlight", null), ("Baked Volume GI", null),
            ("LTCGI", null), ("Multi Light Limits", null), ("Cast Shadow", null), ("__Stencil", null),
            ("Details", "details"), ("MatCaps", "matcaps"), ("Environment Reflection", "envreflection"),
            ("Emission", "emission"), ("Stockings", "stockings"), ("Fabric Sheen", "fabricsheen"),
            ("Nearer", "nearer"), ("Shade", "shade"), ("Specular", "specular"), ("Lighten", "lighten"),
            ("Rim Shade", "rimshade"), ("Hair Specular", "hairspecular"), ("Rim Light", "rimlight"), ("Distance Fade", "distancefade"),
            ("__Rendering", null), ("ForwardAdd", null)
        };

        [InitializeOnLoadMethod]
        private static void Init() => AttributeActions.AddDecorator("CTPanelHeader", Build);

        private static void Build(SCMaterialEditor editor, MaterialProperty property, string args)
        {
            if (editor?.tempParent is not Foldout main || main.parent?.parent is not VisualElement root ||
                root.Q(HeaderName) != null) return;
            var materials = Materials(editor.targets);
            if (materials.Length == 0) return;
            var header = new Header(materials, editor.shaderPath, main) { name = HeaderName };
            int index = root.IndexOf(main.parent);
            root.Insert(index >= 0 ? index : 0, header);
        }

        internal static void Report(VisualElement source, EditResult result)
        {
            for (var element = source; element != null; element = element.parent)
            {
                var header = element.Q<Header>(HeaderName);
                if (header == null) continue;
                header.LastEdit = result;
                header.Refresh();
                return;
            }
        }

        private sealed class Header : VisualElement
        {
            private readonly Material[] materials;
            private readonly string shaderPath;
            private readonly Foldout main;
            private readonly VisualElement properties;
            private readonly bool temporary;
            private readonly PopupField<CotoonMaterialRole> role;
            private readonly Label autoRoles = new();
            private readonly VisualElement diagnostics = new();
            private readonly Label messages = new();
            private readonly Button repair;
            private readonly List<(Button Button, string Key)> buttons = new();
            private readonly List<(Label Label, string Key)> labels = new();
            private readonly Dictionary<Foldout,string> partSections = new();
            private readonly Foldout presets = new() { name = "cotoon-presets", value = false };
            private CotoonPropertyBrowser browser;
            private Label globalGI;
            private static readonly Color Accent = EditorGUIUtility.isProSkin ? new Color(.52f,.85f,.78f) : new Color(.03f,.34f,.31f);
            private static readonly Color Wash = EditorGUIUtility.isProSkin ? new Color(.42f,.78f,.69f,.10f) : new Color(.02f,.36f,.31f,.09f);
            private readonly List<(Label Badge, string Title, string Module)> badges = new();
            private readonly List<(VisualElement Row, string Name, StyleFloat Opacity, string Tooltip)> rows = new();
            private IVisualElementScheduledItem poll;
            private bool bound;
            internal EditResult LastEdit;

            private VisualElementSource Source => new(this);

            internal Header(Material[] materials, string shaderPath, Foldout main)
            {
                this.materials = materials;
                this.shaderPath = shaderPath;
                this.main = main;
                properties = main.parent;
                temporary = materials.Any(m => (m.hideFlags & HideFlags.DontSaveInEditor) != 0 && !EditorUtility.IsPersistent(m));
                style.marginBottom = 6;
                style.paddingBottom = 5;
                style.backgroundColor = EditorGUIUtility.isProSkin ? new Color(.16f,.17f,.18f) : new Color(.86f,.87f,.87f);
                style.borderLeftWidth = style.borderRightWidth = style.borderTopWidth = style.borderBottomWidth = 1;
                style.borderLeftColor = style.borderRightColor = style.borderTopColor = style.borderBottomColor = new Color(0,0,0,.28f);
                Round(this, 6);
                string variant = materials.Any(m => m.shader != materials[0].shader) ? "TOON + FUR" :
                    materials[0].shader.name == "CotoonFur" ? "FUR" : "TOON";
                var title = new Label("COTOON    /    " + variant + (materials.Length > 1 ? "    × " + materials.Length : ""));
                title.style.backgroundColor = Wash;
                title.style.color = Accent;
                title.style.paddingLeft = 9;
                title.style.height = 24;
                title.style.unityFontStyleAndWeight = FontStyle.Bold;
                title.style.unityTextAlign = TextAnchor.MiddleLeft;
                title.style.marginBottom = 3;
                Add(title);

                var roles = (CotoonMaterialRole[])Enum.GetValues(typeof(CotoonMaterialRole));
                role = new PopupField<CotoonMaterialRole>(roles.ToList(), 0, FormatRole, FormatRole);
                role.RegisterValueChangedCallback(e => SetRole(materials, e.newValue, Source));
                SCStyles.ApplyPopupStyle(role);
                var roleRow = AddRow("Part");
                role.style.flexGrow = 1;
                role.style.minWidth = 86;
                roleRow.Add(role);
                autoRoles.style.marginLeft = 4;
                autoRoles.style.alignSelf = Align.Center;
                roleRow.Add(autoRoles);
                presets.style.marginTop = 3;
                presets.contentContainer.style.marginLeft = 0;
                Add(presets);
                var styles = AddRow("Style",presets);
                for (int i = 0; i < Styles.Length; ++i)
                {
                    int index = i;
                    AddButton(styles, Styles[i], () => SetStyle(materials, index, Source));
                }

                var atmosphere = AddRow("Atmosphere",presets);
                for (int i = 0; i < AtmosphereNames.Length; ++i)
                {
                    int index = i;
                    AddButton(atmosphere, AtmosphereNames[i], () => SetAtmosphere(materials, index, Source));
                }

                var actions = AddRow("Quick",presets);
                AddButton(actions, "Open Common", () => browser?.OpenCommon());
                AddButton(actions, "Recommend by Role", () => Recommend(materials, Source));
                AddButton(actions, "Reset Core Defaults", () => ResetCore(materials, Source));
                AddButton(actions, "Disable Optional Extensions", () => DisableExtensions(materials, Source));
                try { OnBuildExtraHeaderActions?.Invoke(actions, (Material[])materials.Clone()); }
                catch (Exception exception) { Debug.LogException(exception); }

                diagnostics.style.marginTop = 4;
                messages.style.whiteSpace = WhiteSpace.Normal;
                diagnostics.Add(messages);
                repair = new Button(Repair) { name = "cotoon-repair" };
                repair.style.alignSelf = Align.FlexStart;
                RegisterCallback<SCLocalizeEvent>(_ => Localize());
                RegisterCallback<SCUpdateEvent>(_ => Refresh());
                RegisterCallback<AttachToPanelEvent>(_ => {
                    Undo.undoRedoPerformed -= RefreshAfterUndo;
                    Undo.undoRedoPerformed += RefreshAfterUndo;
                    schedule.Execute(() => { BindProperties(); Localize(); });
                    poll ??= schedule.Execute(Refresh).Every(400);
                    poll.Resume();
                });
                RegisterCallback<DetachFromPanelEvent>(_ => {
                    Undo.undoRedoPerformed -= RefreshAfterUndo;
                    poll?.Pause();
                });
                Localize();
            }

            private void RefreshAfterUndo()
            {
                // A slider's focused text editor can keep displaying the pre-undo
                // string even after Shader Core has restored the material and thumb.
                if (properties != null && panel?.focusController.focusedElement is VisualElement focus && properties.Contains(focus))
                {
                    for (var field = focus; field != null && field != properties; field = field.parent)
                    {
                        if (field is not IMaterialPropertyElement property) continue;
                        if (field is Slider or SliderInt or FloatField or IntegerField)
                        {
                            focus.Blur();
                            property.UpdateUI();
                        }
                        break;
                    }
                }
                Refresh();
            }

            private static void Round(VisualElement element, float radius)
            {
                element.style.borderTopLeftRadius = element.style.borderTopRightRadius = radius;
                element.style.borderBottomLeftRadius = element.style.borderBottomRightRadius = radius;
            }

            private VisualElement AddRow(string name, VisualElement parent = null)
            {
                var line = new VisualElement();
                line.style.flexDirection = FlexDirection.Row;
                line.style.marginLeft = line.style.marginRight = 5;
                line.style.marginTop = 2;
                var label = new Label();
                label.style.minWidth = 36;
                label.style.alignSelf = Align.Center;
                label.style.color = Accent;
                label.style.unityFontStyleAndWeight = FontStyle.Bold;
                labels.Add((label, name));
                line.Add(label);
                var row = new VisualElement();
                row.style.flexGrow = 1;
                row.style.flexBasis = 0;
                row.style.minWidth = 0;
                row.style.flexDirection = FlexDirection.Row;
                row.style.flexWrap = Wrap.Wrap;
                line.Add(row);
                (parent ?? this).Add(line);
                return row;
            }

            private void AddButton(VisualElement row, string key, Action click)
            {
                var button = new Button(click);
                button.style.flexGrow = 1;
                button.style.minHeight = 21;
                button.style.whiteSpace = WhiteSpace.Normal;
                Round(button, 4);
                row.Add(button);
                buttons.Add((button, key));
            }

            private string FormatRole(CotoonMaterialRole value)
            {
                SCL10n.Load(shaderPath);
                return SCL10n.L(RoleNames[(int)value]);
            }

            private void Localize()
            {
                SCL10n.Load(shaderPath);
                presets.text = SCL10n.L("Presets and tools");
                foreach (var pair in partSections) pair.Key.text = SCL10n.L(pair.Value);
                role.tooltip = SCL10n.L("Material Role");
                foreach (var (label, key) in labels)
                {
                    label.text = SCL10n.L(key);
                    if (label.name == "ct-guide" && label.text == key) label.text = "";
                }
                foreach (var (button, key) in buttons) button.text = SCL10n.L(key);
                repair.text = SCL10n.L("Repair Material State");
                if (browser != null) browser.schedule.Execute(browser.Localize);
                Refresh();
            }

            private void BindProperties()
            {
                if (bound || properties == null) return;
                bound = true;
                if (temporary)
                {
                    // Module selection edits the shader on disk. Shader Core's texture
                    // authoring buttons also write assets, unlike assigning a texture.
                    foreach (var b in properties.parent.Children().OfType<Button>())
                        b.style.display = DisplayStyle.None;
                    foreach (var b in properties.Query<Button>().Build())
                        if (b.GetType().Name.StartsWith("SCEditableTextureButton",StringComparison.Ordinal))
                            b.style.display = DisplayStyle.None;
                }
                var foldouts = properties.Query<Foldout>().ToList();
                var sections = new Dictionary<Foldout,string>();
                foreach (var (title, module) in Folds)
                {
                    SCL10n.Load(module == null ? shaderPath : "com.cotoon." + module);
                    var text = SCL10n.L(title);
                    var foldout = title == "Main" ? main : foldouts.FirstOrDefault(f => f.text == text);
                    var toggle = foldout?.Q<Toggle>();
                    if (toggle == null) continue;
                    sections[foldout] = title;
                    // The generated Main fold contains other sections. Give them independent navigation.
                    if (foldout.parent == main)
                        properties.Insert(properties.IndexOf(main) + sections.Count - 1,foldout);
                    foldout.contentContainer.style.marginLeft = 4;
                    if (title is "__Rendering" or "ForwardAdd")
                    {
                        AddGuide(foldout,title);
                        continue;
                    }
                    var badge = new Label { name = "cotoon-foldout-status", pickingMode = PickingMode.Ignore };
                    badge.style.marginLeft = 4;
                    badge.style.marginRight = 4;
                    badge.style.paddingLeft = badge.style.paddingRight = 6;
                    badge.style.fontSize = 10;
                    badge.style.alignSelf = Align.Center;
                    badge.style.flexShrink = 0;
                    Round(badge, 8);
                    badge.style.unityFontStyleAndWeight = FontStyle.Normal;
                    var caption = toggle.Q(null, Toggle.textUssClassName);
                    if (caption != null) caption.style.flexGrow = 1;
                    toggle.Add(badge);
                    badges.Add((badge, title, module));
                    AddGuide(foldout, title);
                    if (module != null && OptionalModules.Contains(module))
                        AddRowState(foldout.contentContainer, "module:" + module);
                }

                GroupRelatedRows(sections);
                var seen = new HashSet<VisualElement>();
                foreach (var element in properties.Query<VisualElement>().Build())
                {
                    if (element is not IMaterialPropertyElement field || field.Property == null) continue;
                    var name = field.Property.name;
                    if (!HasRowRule(name)) continue;
                    // UI Toolkit's logical parent is the property row; the physical parent is its content box.
                    var row = element.parent;
                    if (row != null && seen.Add(row)) AddRowState(row, name);
                }
                browser = new CotoonPropertyBrowser(materials, shaderPath, properties, sections);
                Add(browser);
            }

            private void GroupRelatedRows(Dictionary<Foldout,string> sections)
            {
                // The generated property order is shared with existing materials.
                // Move complete editor rows only, keeping locks and callbacks intact.
                var source = properties.Query<VisualElement>().ToList()
                    .Where(e => e is IMaterialPropertyElement field && field.Property != null)
                    .ToLookup(e => ((IMaterialPropertyElement)e).Property.name, e => e.parent);
                Foldout Find(string key) => sections.FirstOrDefault(p => p.Value == key).Key;
                void Move(Foldout destination, params string[] names)
                {
                    if (destination == null) return;
                    foreach (var row in names.SelectMany(n => source[n]).Distinct())
                        if (row?.parent is Foldout) destination.Add(row);
                }
                Move(Find("Cast Shadow"), "_CTShadowBias");
                Move(Find("Backlight"), "_ScreenRimQuality");
                void AddSection(string title, params string[] names)
                {
                    if (!names.Any(n => source.Contains(n))) return;
                    var fold = new Foldout { value = false, viewDataKey = "cotoon-" + title };
                    fold.contentContainer.style.marginLeft = 4;
                    var toggle = fold.Q<Toggle>();
                    toggle.style.unityFontStyleAndWeight = FontStyle.Bold;
                    toggle.style.backgroundColor = Wash;
                    toggle.style.height = 22;
                    toggle.style.marginLeft = toggle.style.marginRight = 0;
                    Round(toggle, 4);
                    var anchor = Find("Multi Light Limits") ?? main;
                    properties.Insert(properties.IndexOf(anchor),fold);
                    sections.Add(fold,title);
                    partSections.Add(fold,title);
                    AddGuide(fold,title);
                    Move(fold,names);
                }
                AddSection("Eye shading","_CTScleraNeutral","_CTScleraMask","_EyeLightFloor","_EyeFloorMask");
                AddSection("Skin translucency","_SkinTransmission","_SkinTransmissionColor","_SkinTransmissionMask");
            }

            private void AddGuide(Foldout fold, string title)
            {
                var guide = new Label { name = "ct-guide", pickingMode = PickingMode.Ignore };
                guide.style.whiteSpace = WhiteSpace.Normal;
                guide.style.paddingLeft = 6;
                guide.style.paddingTop = guide.style.paddingBottom = 3;
                guide.style.marginBottom = 3;
                guide.style.backgroundColor = Wash;
                guide.style.borderLeftColor = Accent;
                guide.style.borderLeftWidth = 2;
                labels.Add((guide, temporary && title == "__Stencil" ? "Guide preview stencil" : "Guide " + title));
                fold.contentContainer.Insert(0, guide);
                if (title == "Baked Volume GI")
                {
                    globalGI = new Label();
                    globalGI.style.whiteSpace = WhiteSpace.Normal;
                    globalGI.style.color = Accent;
                    fold.contentContainer.Insert(1, globalGI);
                }
                if (title != "__Stencil" && title != "Multi Light Limits") return;
                var row = new VisualElement { name = "ct-actions" };
                row.style.flexDirection = FlexDirection.Row;
                row.style.flexWrap = Wrap.Wrap;
                if (title == "__Stencil")
                {
                    AddButton(row, "Stencil Default", () => SetStencil(materials, 0, Source));
                    AddButton(row, "Write Face", () => SetStencil(materials, 1, Source));
                    AddButton(row, "Test Hair", () => SetStencil(materials, 2, Source));
                    if (!GraphicsSettings.currentRenderPipeline && materials.All(m => m.HasProperty("_StencilWriteMask") && Number(m,"_RenderingMode") != 2))
                        AddButton(row, "Receive Fringe", () => SetStencil(materials, 3, Source));
                    if (!temporary && !GraphicsSettings.currentRenderPipeline && materials.Length == 1 && materials[0].HasProperty("_StencilWriteMask"))
                        AddButton(row, "Create Fringe Material", () => CreateFringeMaterial(materials[0]));
                }
                else
                {
                    for (int i = 0; i < QualityNames.Length; i++)
                    {
                        int index = i;
                        AddButton(row, QualityNames[i], () => SetQuality(materials, index, Source));
                    }
                    if (!GraphicsSettings.currentRenderPipeline)
                        AddButton(row, "Bright Room Protection", () => ProtectBrightRoom(materials, Source));
                }
                fold.contentContainer.Insert(1, row);
            }

            private void AddRowState(VisualElement row, string key) => rows.Add((row, key, row.style.opacity, row.tooltip));

            private static bool HasRowRule(string name) => name == "_Cutoff" || name == DitherTexture || name == UseDither ||
                name is "_CTScleraMask" or "_CTScreenRimWrap" ||
                name.StartsWith("_LTCGI", StringComparison.Ordinal) || name.StartsWith("_com_cotoon_shade_", StringComparison.Ordinal) ||
                name.StartsWith("_CastShadow", StringComparison.Ordinal) || name == "_OutlineSatBoost" ||
                name is "_SkinTransmissionColor" or "_SkinTransmissionMask" or "_DarkTintProtection" or "_EyeFloorMask" or "_ExtraLightGuard" ||
                name == Hair + "PrimaryWidth" || name == Hair + "SecondaryColor" ||
                name == Hair + "SecondaryWidth" || name == Hair + "SecondaryOffset" ||
                name == "_com_cotoon_rimlight_RimScreenDepthMix" || name == "_com_cotoon_emission_EmissionAudioBand" ||
                name == "_com_cotoon_emission_EmissionMaskChannel" || name == "_com_cotoon_emission_EmissionMaskRemap";

            private static (bool Active, string Note) Usage(Material material, string row, bool birp)
            {
                if (row.StartsWith("module:", StringComparison.Ordinal))
                    return (Number(material, EnableProperty(row.Substring(7))) != 0, "This module is off.");
                if (row == "_Cutoff" || row == DitherTexture || row == UseDither)
                {
                    if (!SupportsMode(material)) return (false, "Not applicable to CotoonFur.");
                    var mode = ReadMode(material);
                    if (mode == 0) return (false, "Inactive in Opaque mode.");
                    if (row != DitherTexture) return (true, null);
                    if (Number(material, UseDither) == 0) return (false, "Dither clip is off.");
                    return (true, mode == 2 ? "Used by shadows and other shared clipping passes." : null);
                }
                if (row.StartsWith("_LTCGI", StringComparison.Ordinal))
                    return (birp && Number(material, UseLtcgi) != 0, birp ? "LTCGI is off." : "Requires the Built-in Render Pipeline.");
                if (row == "_OutlineSatBoost") return (Number(material, "_OutlineAlbedoTint") > 0, "Needs outline tint.");
                if (row == "_DarkTintProtection") return (Number(material, "_DarkAmbientFloor") > 0, "Needs dark ambient floor.");
                if (row == "_EyeFloorMask") return (Number(material, "_EyeLightFloor") > 0, "Needs eye light floor.");
                if (row == "_CTScleraMask") return (Number(material, "_CTScleraNeutral") != 0, "Eye lighting is off.");
                if (row == "_CTScreenRimWrap") return (Number(material, "_ScreenRimQuality") != 3, "Disabled in depth-only mode.");
                if (row == "_ExtraLightGuard") return (birp, "Requires the Built-in Render Pipeline.");
                if (row is "_SkinTransmissionColor" or "_SkinTransmissionMask")
                    return (Number(material, "_SkinTransmission") > 0, "Transmission is off.");
                if (row.StartsWith(Hair, StringComparison.Ordinal))
                    return (Number(material, Hair + (row == Hair + "PrimaryWidth" ? "PrimaryStrength" : "SecondaryStrength")) > 0,
                        "Hair band is off.");
                if (row.StartsWith("_CastShadow", StringComparison.Ordinal))
                {
                    if (row == "_CastShadowReceive") return (true, null);
                    if (Number(material, "_CastShadowReceive") <= 0) return (false, "Shadow reception is off.");
                    if (row == "_CastShadowMaskChannel") return (Number(material, "_CastShadowUseMask") != 0, "Shared mask is off.");
                    if ((row == "_CastShadowQuality" || row == "_CastShadowStable") && Number(material, "_CastShadowBlurRadius") <= 0) return (false, "Blur is off.");
                    if (row == "_CastShadowEdgeColor" && Number(material, "_CastShadowEdgeSSS") <= 0) return (false, "Edge is off.");
                    return (true, null);
                }
                if (row.StartsWith("_com_cotoon_shade_", StringComparison.Ordinal))
                {
                    int path = (int)Number(material, Shade + "Mode");
                    if (row == Shade + "Mode") return (true, null);
                    if (row == ShadeGradient || row == Shade + "GradientRange")
                        return (path != 1, path == 1 ? "Unused by the current Shade mode." : null);
                    if (path != 1 && !HasRamp(material)) return (false, "Shade needs a gradient.");
                    if (path == 0 && row.StartsWith(Shade, StringComparison.Ordinal) &&
                        row != Shade + "ChromaPurify" && row != Shade + "EnvTint" && row != Shade + "DetailNormal" && row != Shade + "Hue")
                        return (false, "Select Procedural or Enhanced Ramp.");
                    if ((row == Shade + "TermWidth" || row == Shade + "TermColor") && Number(material, Shade + "TermStrength") <= 0)
                        return (false, "Edge is off.");
                    if (row == SdfType || !row.StartsWith("_com_cotoon_shade_SDF", StringComparison.Ordinal))
                        return (true, null);
                    var mode = Number(material, SdfType);
                    bool used = row.EndsWith("_SDFMap", StringComparison.Ordinal) ? mode >= 1 && mode <= 3 :
                        row.EndsWith("_SDFBlendVertical", StringComparison.Ordinal) ? mode == 1 : mode == 3;
                    return (used, used ? null : "Unused by the current Shade mode.");
                }
                if (row == "_com_cotoon_rimlight_RimScreenDepthMix")
                    return (Number(material, "_com_cotoon_rimlight_RimUseScreenDepth") != 0, "Screen depth is off.");
                if (Number(material, EnableProperty("emission")) == 0)
                    return (false, "This module is off.");
                if (row == "_com_cotoon_emission_EmissionAudioBand")
                    return (Number(material, "_com_cotoon_emission_EmissionAudioLink") > 0, "AudioLink amount must be above zero.");
                return (Number(material, "_com_cotoon_emission_EmissionUseSharedMask") != 0, "Shared mask is off.");
            }

            internal void Refresh()
            {
                var current = materials.Where(IsCotoon).ToArray();
                if (current.Length == 0)
                {
                    SetDiagnostics(Array.Empty<string>(), false);
                    return;
                }
                browser?.RefreshChanges();
                bool birp = GraphicsSettings.currentRenderPipeline == null;
                var roles = current.Select(ReadRole).ToArray();
                SCL10n.Load(shaderPath);
                if (globalGI != null)
                {
                    bool volumes = Shader.GetGlobalFloat("_UdonLightVolumeEnabled") != 0 && Shader.GetGlobalFloat("_UdonLightVolumeVersion") >= 2;
                    bool ltc = Shader.GetGlobalFloat("_Udon_LTCGI_GlobalEnable") > .001f;
                    string State(bool enabled) => SCL10n.L(!birp ? "Not Applicable" : enabled ? "On" : "Off");
                    string pipeline = birp ? "BIRP" : GraphicsSettings.currentRenderPipeline.GetType().Name.Contains("Universal") ? "URP" : "SRP";
                    globalGI.text = $"{pipeline}   ·   {SCL10n.L("Global")}   VRC Light Volumes: {State(volumes)}   ·   LTCGI: {State(ltc)}";
                }
                role.SetValueWithoutNotify(roles[0]);
                role.showMixedValue = roles.Any(r => r != roles[0]);
                var detected = current.Where(m => ReadRole(m) == CotoonMaterialRole.Auto).Select(DetectRole).Distinct().ToArray();
                autoRoles.text = detected.Length == 0 ? "" : string.Format(SCL10n.L("Auto: {0}"),
                    detected.Length == 1 ? FormatRole(detected[0]) : SCL10n.L("Mixed"));

                foreach (var (badge, title, module) in badges)
                {
                    var states = current.Select(m => Status(m, title, module, birp)).Distinct().ToArray();
                    string state = states.Length == 1 ? states[0] : "Mixed";
                    badge.text = SCL10n.L(state);
                    bool muted = state is "Off" or "Not Applicable";
                    badge.style.backgroundColor = muted ? new Color(.5f,.5f,.5f,.2f) :
                        state == "Mixed" ? new Color(.92f,.6f,.16f,.24f) : new Color(.13f,.65f,.49f,.22f);
                    badge.style.color = muted || state == "Mixed" ? new StyleColor(StyleKeyword.Null) : new StyleColor(Accent);
                }
                foreach (var (row, name, opacity, tooltip) in rows)
                {
                    var applicable = current.Where(m => name.StartsWith("module:", StringComparison.Ordinal) || m.HasProperty(name)).ToArray();
                    if (applicable.Length == 0) continue;
                    var usage = applicable.Select(m => Usage(m, name, birp)).ToArray();
                    bool active = usage.Any(u => u.Active);
                    row.style.opacity = active ? opacity : new StyleFloat(.55f);
                    var notes = usage.Where(u => (!active || u.Active) && u.Note != null).Select(u => SCL10n.L(u.Note)).Distinct().ToArray();
                    row.tooltip = notes.Length == 0 ? tooltip : string.Join("\n", notes);
                }

                var lines = new List<string>();
                bool fixable = false;
                void Warn(Material m, string key, bool canRepair = false, string detail = null)
                {
                    lines.Add(m.name + ": " + SCL10n.L(key) + (detail == null ? "" : " (" + detail + ")"));
                    fixable |= canRepair;
                }
                foreach (var material in current)
                {
                    if (material.HasProperty(ShadeGradient) && Number(material, Shade + "Mode") != 1 &&
                        (Number(material, Shade + "Mode") == 2 || Number(material, ShadeGradient) >= 0) && !HasRamp(material))
                        Warn(material, "Shade needs a gradient.");
                    if (LtcgiMismatch(material)) Warn(material, "LTCGI settings are out of sync.", true);
                    foreach (var module in OptionalModules)
                    {
                        string property = EnableProperty(module);
                        if (ModuleMismatch(material, property)) Warn(material, "Module toggle and shader keywords are out of sync.", true, property);
                    }
                    if (IsOutOfSync(material)) Warn(material, "Rendering mode and render state are out of sync.", true);
                    if (SupportsMode(material) && ReadMode(material) > 0 &&
                        Number(material, UseDither) != 0 && !HasDitherTexture(material))
                        Warn(material, "Dither clip is enabled without a valid 4x4 texture. The cutoff threshold is used.");
                    if (Number(material, EnableProperty("stockings")) != 0 && !HasStockingsGradient(material))
                        Warn(material, "Stockings needs a valid shared gradient.");
                    if (LastEdit != null && LastEdit.Skipped.TryGetValue(material, out var locked))
                        Warn(material, "Skipped: locked by a parent material.", false, string.Join(", ", locked));
                }
                SetDiagnostics(lines, fixable);
            }

            private void SetDiagnostics(IReadOnlyCollection<string> lines, bool fixable)
            {
                messages.text = string.Join("\n", lines);
                if (fixable && repair.parent == null) diagnostics.Add(repair);
                else if (!fixable && repair.parent != null) repair.RemoveFromHierarchy();
                if (lines.Count > 0 && diagnostics.parent == null) Add(diagnostics);
                else if (lines.Count == 0 && diagnostics.parent != null) diagnostics.RemoveFromHierarchy();
            }

            private static bool HasStockingsGradient(Material material)
            {
                if (!material.HasProperty("_SharedGradients") || material.GetTexture("_SharedGradients") is not Texture2DArray array || !array)
                    return false;
                float index = Number(material, StockingsIndex, -1);
                return index >= 0 && index < array.depth;
            }

            private static string Status(Material material, string title, string module, bool birp)
            {
                string On(bool value) => value ? "On" : "Off";
                string Test(string name, Func<float, bool> test) => material.HasProperty(name) ? On(test(Number(material, name))) : "Not Applicable";
                if (module != null && OptionalModules.Contains(module)) return Test(EnableProperty(module), n => n != 0);
                switch (title)
                {
                    case "Main":
                        if (material.shader.name == "CotoonFur") return "Fur";
                        int mode = ReadMode(material);
                        return mode == 1 && Number(material, UseDither) != 0 && HasDitherTexture(material)
                            ? "Cutout + Dither" : ModeName(mode);
                    case "Outline":
                        if (Number(material, "_OutlineWidth") == 0) return "Off";
                        return Number(material, "_OutlineFromVertexColor") != 0 ? "Vertex Color" : "On";
                    case "Fur": return Test("_FurSubdivision", n => n > 0);
                    case "Cast Shadow": return Test("_CastShadowReceive", n => n > 0);
                    case "__Stencil": return Test("_StencilComp", n => n != 8 || Number(material, "_StencilPass") != 0);
                    case "Backlight": return Number(material, "_CTScreenRimStrength") > 0 ? "Screen Contour" :
                        Number(material, "_BacklightDimming") > 0 ? "Dimming" : "Rim Only";
                    case "LTCGI": return birp ? Test(UseLtcgi, n => n != 0) : "Not Applicable";
                    case "Baked Volume GI": return !material.HasProperty("_BakedNormalBlend") ? "Not Applicable" :
                        birp && Number(material, "_UseVRCLightVolumes") != 0 ? "Baked + Volumes" : "Baked";
                    case "Multi Light Limits": return birp ?
                        (Number(material, "_VertexLightPerPixel") != 0 ? "4VL Per-Pixel" : "4VL Vertex") : "Limits";
                    case "Shade":
                        if (!material.HasProperty(ShadeGradient)) return "Not Applicable";
                        bool procedural = Number(material, Shade + "Mode") == 1;
                        if (!procedural && !HasRamp(material)) return "Off";
                        return Number(material, SdfType) switch { 1 => "SDF", 2 => "ShadeOffset", 3 => "MirroredSDF", _ => procedural ? "Procedural" : "On" };
                    case "Nearer": return Test("_com_cotoon_nearer_NearerEnabled", n => n != 0);
                    case "Lighten": return Test("_com_cotoon_lighten_LightBoost", n =>
                        Number(material, "_com_cotoon_lighten_LightBoostAsEmission") != 0 ? n > 0 : n > 1);
                    case "Rim Shade": return Test("_com_cotoon_rimshade_RimShadeGradientIndex", n => n >= 0);
                    case "Hair Specular":
                        if (Number(material, Hair + "PrimaryStrength") > 0 || Number(material, Hair + "SecondaryStrength") > 0) return "On";
                        return Test(Hair + "SpecularGradientIndex", n => n >= 0);
                    case "Distance Fade": return Test("_com_cotoon_distancefade_DistanceFadeStrength", n => n > 0);
                    case "Rim Light":
                    case "Specular":
                        string color = module == "rimlight" ? "_com_cotoon_rimlight_RimLightColor" : "_com_cotoon_specular_SpecularColor";
                        return material.HasProperty(color) ? On(material.GetColor(color).maxColorComponent > 0) : "Not Applicable";
                    default: return "Not Applicable";
                }
            }

            private void Repair() => Apply(materials, "Repair Material State", (material, edit) => {
                if (LtcgiMismatch(material))
                    edit.Group(group => AddLtcgiChange(material, group, Number(material, UseLtcgi) != 0));
                foreach (var module in OptionalModules)
                {
                    var property = EnableProperty(module);
                    if (ModuleMismatch(material, property))
                        edit.Group(group => AddModuleChange(material, group, property, Number(material, property) != 0 ? 1 : 0));
                }
                if (IsOutOfSync(material))
                    edit.Group(group => AddModeChange(material, group, Mathf.Max(0, ReadMode(material))));
            }, Source);
        }
    }
}
