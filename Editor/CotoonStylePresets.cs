using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using jp.lilxyzw.shadercore;

namespace Cotoon.Editor
{
    public enum CotoonMaterialRole { Auto, Face, Skin, Hair, Cloth, MetalHard, Eye, Fur, Effect }

    public static class CotoonStylePresets
    {
        internal const string RoleTag = "CotoonRole";
        private const string StyleTag = "CotoonStyle";
        internal const string Hair = "_com_cotoon_hairspecular_Hair";
        internal const string ShadowBias = "_CTShadowBias";
        internal const float HairShadowBias = .10f; // World units, independent of the receiving surface.
        private static readonly string[] LightingProperties = {
            "_BakedNormalBlend", "_CameraLightAssist", "_BakedBacklightStrength", "_DarkAmbientFloor",
            "_BakedRampLift", "_LightMaxLimit", "_AddLightLimit"
        };

        internal static readonly string[] AtmosphereNames = {
            "Soft Anime", "Natural Balance", "Dark Contrast", "Deep Darkness"
        };

        private static readonly float[][] Atmospheres = {
            new[] {.65f, .25f, .85f, .18f, .65f, 1.2f, 1f},
            new[] {1f, 0f, 1f, .12f, .55f, 1.2f, 1.2f},
            new[] {1f, .05f, 1f, .06f, .28f, 1.1f, .85f},
            new[] {1f, 0f, .75f, .02f, .08f, .95f, .65f}
        };

        internal static readonly string[] OptionalModules = { "details", "matcaps", "envreflection", "emission", "stockings", "fabricsheen" };
        internal const string UseLtcgi = "_UseLTCGI";
        internal const string Ltcgi = "_LTCGI";
        private static readonly Regex RoleBoundary = new(@"(?<=[a-z])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])|[^a-zA-Z]+");

        public static CotoonMaterialRole DetectRole(Material material)
        {
            if (!material || !material.shader) return CotoonMaterialRole.Auto;
            if (material.shader.name == "CotoonFur") return CotoonMaterialRole.Fur;
            return DetectNamedRole(material.name);
        }

        internal static CotoonMaterialRole DetectNamedRole(string name)
        {
            var tokens = RoleBoundary.Split(name).Select(token => token.ToLowerInvariant()).ToArray();
            bool Has(params string[] words) => words.Any(word => word[0] > 127 ? name.Contains(word) :
                tokens.Any(token => token.StartsWith(word, StringComparison.Ordinal)));
            if (Has("effect", "vfx", "particle", "特效", "假影", "疑似影") ||
                tokens.Contains("fake") && tokens.Contains("shadow")) return CotoonMaterialRole.Effect;
            if (Has("glasses", "eyeglass") ||
                Enumerable.Range(1, tokens.Length - 1).Any(i => tokens[i - 1] == "eye" && tokens[i].StartsWith("glass", StringComparison.Ordinal)))
                return CotoonMaterialRole.MetalHard;
            if (Enumerable.Range(1, tokens.Length - 1).Any(i => tokens[i - 1] == "eye" && tokens[i] is "brow" or "brows"))
                return CotoonMaterialRole.Face;
            if (tokens.Contains("eye") || tokens.Contains("eyes") || Has("eyelash", "iris", "pupil", "瞳", "眼"))
                return CotoonMaterialRole.Eye;
            if (Has("eyebrow", "face", "顔", "脸")) return CotoonMaterialRole.Face;
            if (Has("hair", "bang", "髪", "头发", "頭髮", "前发", "后发", "ヘア", "发型")) return CotoonMaterialRole.Hair;
            if (Has("skin", "body", "肌", "皮肤")) return CotoonMaterialRole.Skin;
            if (Has("metal", "armor", "chrome", "shoe", "boot", "leather", "belt", "accessor", "金属")) return CotoonMaterialRole.MetalHard;
            if (Has("cloth", "dress", "shirt", "stocking", "costume", "skirt", "coat", "jacket", "hoodie", "sweater", "pants", "trouser", "outfit", "服", "布", "衣", "裙", "裤", "褲", "コート", "スカート")) return CotoonMaterialRole.Cloth;
            if (Has("fur", "fluff", "毛皮")) return CotoonMaterialRole.Fur;
            return CotoonMaterialRole.Auto;
        }

        internal static CotoonMaterialRole ReadRole(Material material)
        {
            var tag = material.GetTag(RoleTag, false, "");
            return Enum.TryParse(tag, out CotoonMaterialRole role) && role.ToString() == tag ? role : CotoonMaterialRole.Auto;
        }

        internal static void SetRole(Material[] materials, CotoonMaterialRole role, VisualElementSource source) =>
            Apply(materials, "Material Role", (material, edit) => {
                string value = role == CotoonMaterialRole.Auto ? "" : role.ToString();
                if (material.GetTag(RoleTag, false, "") != value)
                    edit.Add(() => material.SetOverrideTag(RoleTag, value));
            }, source);

        internal static void SetAtmosphere(Material[] materials, int index, VisualElementSource source) =>
            Apply(materials, AtmosphereNames[index], (material, edit) => AddLighting(material, edit, Atmospheres[index]), source);

        internal static readonly string[] Styles = { "Natural Balance", "Warm Diffusion", "Clear Highlights", "Cool Sharp" };
        internal const string Shade = "_com_cotoon_shade_Shade";

        internal static bool HasRamp(Material m)
        {
            float index = Number(m, Shade + "GradientIndex", -1);
            return index >= 0 && m.HasProperty("_SharedGradients") &&
                m.GetTexture("_SharedGradients") is Texture2DArray array && array && index < array.depth;
        }

        private static CotoonMaterialRole ResolveRole(Material m)
        {
            var role = ReadRole(m);
            return role == CotoonMaterialRole.Auto ? DetectRole(m) : role;
        }

        internal static void SetStyle(Material[] materials, int index, VisualElementSource source) =>
            Apply(materials, Styles[index], (m, edit) => {
                AddStyle(m, edit, index, ResolveRole(m));
                if (m.GetTag(StyleTag, false, "") != Styles[index])
                    edit.Add(() => m.SetOverrideTag(StyleTag, Styles[index]));
            }, source);

        internal static readonly string[] QualityNames = { "Lightweight", "Daily", "Photo" };

        internal static void ProtectBrightRoom(Material[] materials, VisualElementSource source) =>
            Apply(materials, "Bright Room Protection", (material, edit) => edit.Group(group => {
                group.Number("_LightMaxLimit", .9f);
                group.Number("_HighlightProtection", 1);
                group.Number("_ExtraLightGuard", 1);
            }), source);

        internal static void SetQuality(Material[] materials, int index, VisualElementSource source) =>
            Apply(materials, QualityNames[index], (material, edit) => edit.Group(group => {
                group.Number("_ScreenRimQuality", 2 - index);
                group.Number("_CastShadowBlurRadius", index == 0 ? 0f : index == 1 ? 1.25f : 2.5f);
                group.Number("_CastShadowQuality", index == 2 ? 1 : 0);
            }), source);

        private static void AddStyle(Material m, Edit edit, int style, CotoonMaterialRole role = CotoonMaterialRole.Auto, bool reset = false)
        {
            void Set(string name, float value)
            {
                int id = m.shader.FindPropertyIndex(name);
                if (id < 0) return;
                if (reset) value = m.shader.GetPropertyType(id) == ShaderPropertyType.Int
                    ? m.shader.GetPropertyDefaultIntValue(id) : m.shader.GetPropertyDefaultFloatValue(id);
                edit.Number(name, value);
            }
            void Tone(string name, Color value)
            {
                int id = m.shader.FindPropertyIndex(name);
                if (id >= 0) edit.Tint(name, reset ? (Color)m.shader.GetPropertyDefaultVectorValue(id) : value);
            }
            float Pick(float natural, float warm, float clear, float cool) =>
                style switch { 1 => warm, 2 => clear, 3 => cool, _ => natural };
            var tint = style switch {
                1 => new Color(1f,.85f,.78f), 2 => new Color(.94f,.98f,1f),
                3 => new Color(.72f,.82f,1f), _ => new Color(.97f,.94f,1f)
            };
            var edge = style switch {
                1 => new Color(1f,.32f,.12f), 2 => new Color(1f,.62f,.38f),
                3 => new Color(.48f,.68f,1f), _ => new Color(1f,.42f,.22f)
            };
            // Shadow depth and light response are shared across the whole avatar.
            // Roles only refine surface detail, edge softness and hair highlights.
            var (softness, detail) = role switch {
                CotoonMaterialRole.Face => (.37f, .08f),
                CotoonMaterialRole.Skin => (.37f, .32f),
                CotoonMaterialRole.Hair => (.14f, .75f),
                CotoonMaterialRole.Cloth => (.27f, .92f),
                CotoonMaterialRole.MetalHard => (.065f, 1f),
                CotoonMaterialRole.Eye => (.37f, 0f),
                CotoonMaterialRole.Fur => (.5f, .55f),
                _ => (.24f, 1f)
            };
            softness = Mathf.Clamp(softness * Pick(1f, 1.18f, 1.08f, .67f), .035f, 1f);
            bool hair = role == CotoonMaterialRole.Hair;
            Set(Shade + "Mode", HasRamp(m) ? 2 : 1);
            Set(Shade + "Shift", Pick(0,.055f,.09f,-.05f));
            Set(Shade + "Softness", softness);
            Set(Shade + "DetailNormal", detail);
            Set(Shade + "Contrast", Pick(1,.83f,.72f,1.44f));
            Set(Shade + "OverlapProtection", .25f);
            Set(Shade + "Hue", Pick(0, -4, -2, 5));
            Set(Shade + "ChromaPurify", Pick(.28f,.44f,.2f,.62f));
            Set(Shade + "EnvTint", Pick(.3f,.22f,.16f,.46f));
            Set(Shade + "TermStrength", Pick(.07f,.26f,.1f,.045f));
            Set(Shade + "TermWidth", Pick(.085f,.17f,.11f,.035f));
            Tone(Shade + "TermColor", edge);
            Tone(Shade + "ShadowTint", tint);
            Set("_CastShadowReceive", 1);
            Set("_CastShadowSharpness", Pick(.15f,.04f,.22f,.85f));
            Set("_CastShadowOffset", Pick(0,.05f,.08f,-.06f));
            Set("_CastShadowEdgeSSS", Pick(.04f,.16f,.08f,.025f));
            Tone("_CastShadowTint", Color.Lerp(Color.white, tint, .55f));
            Tone("_CastShadowEdgeColor", edge);
            Set("_OutlineAlbedoTint", Pick(.4f,.62f,.55f,.28f));
            Set("_OutlineDarken", Pick(.45f,.36f,.25f,.68f));
            Set("_OutlineSatBoost", Pick(1.35f,1.52f,1.12f,1.72f));
            Set("_OutlineLightResponse", Pick(.25f,.36f,.45f,.18f));
            Set("_BacklightRimBoost", Pick(.45f,.58f,.82f,.32f));
            Set("_BacklightDimming", Pick(.05f,.02f,0,.32f));
            Set("_HighlightProtection", Pick(.55f,.5f,.32f,.65f));
            Set("_EyeLightFloor", 0);
            Set("_SkinTransmission", 0);
            bool rampHair = Number(m, Hair + "SpecularGradientIndex", -1) >= 0;
            Set(Hair + "PrimaryStrength", hair && !rampHair ? Pick(.13f,.11f,.18f,.1f) : 0);
            Set(Hair + "SecondaryStrength", hair ? Pick(.06f,.07f,.09f,.045f) : 0);
            Tone(Hair + "SecondaryColor", Color.Lerp(Color.white, edge, .4f));
            if (reset)
            {
                if (ResolveRole(m) == CotoonMaterialRole.Hair) Set(ShadowBias, HairShadowBias);
                Set("_DarkTintProtection", 0);
                Set("_ExtraLightGuard", 0);
                Set("_CastShadowBlurRadius", 0);
                Set("_CastShadowQuality", 0);
                Set("_CastShadowStable", 0);
                Set("_ScreenRimQuality", 0);
                Set("_CTScleraNeutral", 0);
                Set("_CTScreenRimStrength", 0);
                Set("_CTScreenRimWidth", 5);
                Set("_CTScreenRimWrap", 0);
                Set("_CTScreenRimDepth", .075f);
                Set("_CTScreenRimDirection", 1);
                Tone("_CTScreenRimTint", Color.white);
                if (m.GetTag(StyleTag, false, "") != "") edit.Add(() => m.SetOverrideTag(StyleTag, ""));
            }
        }

        internal static void TunePreview(Material material)
        {
            // Tune only a fresh copy. Both previews and conversion own their undo scope.
            var edit = new Edit(material);
            PlanRecommendation(material, edit);
            edit.Commit(new EditResult());
        }

        internal static void Recommend(Material[] materials, VisualElementSource source) =>
            Apply(materials, "Recommend by Role", PlanRecommendation, source);

        private static void PlanRecommendation(Material material, Edit edit)
        {
            var role = ResolveRole(material);
            int style = Array.IndexOf(Styles, material.GetTag(StyleTag, false, ""));
            // An explicit style is respected. Untagged parts share Natural Balance.
            if (style < 0) style = 0;
            AddStyle(material, edit, style, role);
            // Move real hair casts off nearby eyes without weakening shadows received by the face.
            if (role == CotoonMaterialRole.Hair && material.HasProperty(ShadowBias))
                edit.Number(ShadowBias, HairShadowBias);
        }

        internal static void ResetCore(Material[] materials, VisualElementSource source) =>
            Apply(materials, "Reset Core Defaults", (material, edit) => {
                AddLighting(material, edit, null);
                AddStyle(material, edit, 0, reset: true);
            }, source);

        internal const int FringeBit = 8;
        internal const int FaceQueue = 2455;

        internal static bool IsFringeReceiver(Material m)
        {
            if (m.renderQueue != FaceQueue || !m.HasProperty("_StencilWriteMask")) return false;
            int bit = (int)Number(m,"_StencilWriteMask");
            return bit > 0 && (bit & (bit-1)) == 0 && Number(m,"_StencilRef") == bit &&
                Number(m,"_StencilPass") == (int)StencilOp.Replace && Number(m,"_StencilComp") == (int)CompareFunction.Always;
        }

        internal static Material NewFringe(Material hair)
        {
            var shader = Shader.Find("Cotoon/Fringe Shadow");
            if (!shader || !shader.isSupported)
                throw new InvalidOperationException("找不到可用的 Cotoon/Fringe Shadow，请检查内置管线与着色器编译。");
            var shadow = new Material(shader) { name = hair.name + "_Fringe" };
            if (Number(hair,"_RenderingMode") != 0)
            {
                shadow.SetTexture("_MainTex",hair.GetTexture("_BaseTexture"));
                shadow.SetFloat("_Cutoff",Number(hair,"_Cutoff",.5f));
            }
            return shadow;
        }

        internal static void CreateFringeMaterial(Material hair)
        {
            string path = EditorUtility.SaveFilePanelInProject("保存刘海投影材质",hair.name + "_Fringe","mat",
                "将新材质追加到刘海网格的材质列表末尾。");
            if (string.IsNullOrEmpty(path)) return;
            var shadow = NewFringe(hair);
            try
            {
                AssetDatabase.CreateAsset(shadow,AssetDatabase.GenerateUniqueAssetPath(path));
                EditorGUIUtility.PingObject(shadow);
            }
            finally
            {
                if (!EditorUtility.IsPersistent(shadow)) UnityEngine.Object.DestroyImmediate(shadow);
            }
        }

        internal static void SetStencil(Material[] materials, int preset, VisualElementSource source) =>
            Apply(materials, "Cotoon Stencil", (m, edit) => edit.Group(group => {
                if (!m.HasProperty("_StencilRef") || !m.HasProperty("_StencilComp") || !m.HasProperty("_StencilPass")) return;
                bool receiver = preset == 3;
                if (receiver && (!m.HasProperty("_StencilWriteMask") || Number(m,"_RenderingMode") == 2)) return;
                if (m.HasProperty("_StencilWriteMask"))
                {
                    if (receiver) group.RenderQueue(FaceQueue);
                    else if (IsFringeReceiver(m)) group.RenderQueue(Number(m,"_RenderingMode") == 1 ? 2450 : -1);
                    group.Number("_StencilWriteMask",receiver ? FringeBit : 255);
                }
                group.Number("_StencilRef", receiver ? FringeBit : preset == 0 ? 0 : 86);
                group.Number("_StencilComp", (int)(preset == 2 ? CompareFunction.NotEqual : CompareFunction.Always));
                group.Number("_StencilPass", (int)(preset == 1 || receiver ? StencilOp.Replace : StencilOp.Keep));
            }), source);

        private static void AddLighting(Material material, Edit edit, float[] values)
        {
            for (int i = 0; i < LightingProperties.Length; ++i)
            {
                string name = LightingProperties[i];
                int property = material.shader.FindPropertyIndex(name);
                if (property >= 0) edit.Number(name, values?[i] ?? material.shader.GetPropertyDefaultFloatValue(property));
            }
        }

        internal static void DisableExtensions(Material[] materials, VisualElementSource source) =>
            Apply(materials, "Disable Optional Extensions", (material, edit) => {
                foreach (var module in OptionalModules)
                    edit.Group(group => AddModuleChange(material, group, EnableProperty(module), 0));
            }, source);

        internal static string ModuleProperty(string module, string name) => "_com_cotoon_" + module + name;
        internal static string EnableProperty(string module) => ModuleProperty(module, "_Enable");

        internal static bool IsCotoon(Material material) => material && material.shader &&
            (material.shader.name == "Cotoon" || material.shader.name == "CotoonFur");

        internal static Material[] Materials(UnityEngine.Object[] targets) => targets == null ? Array.Empty<Material>() :
            targets.OfType<Material>().Where(IsCotoon).Distinct().ToArray();

        internal static float Number(Material material, string name, float fallback = 0)
        {
            if (!material || !material.shader) return fallback;
            int index = material.shader.FindPropertyIndex(name);
            if (index < 0) return fallback;
            return material.shader.GetPropertyType(index) == ShaderPropertyType.Int ? material.GetInteger(name) : material.GetFloat(name);
        }

        internal static bool LtcgiMismatch(Material material) => material.HasProperty(UseLtcgi) && material.HasProperty(Ltcgi) &&
            Number(material, Ltcgi) != (Number(material, UseLtcgi) == 0 ? 0 : 1);

        internal static void AddLtcgiChange(Material material, Edit edit, bool enabled)
        {
            if (!material.HasProperty(UseLtcgi) || !material.HasProperty(Ltcgi)) return;
            edit.Number(UseLtcgi, enabled ? 1 : 0);
            edit.Number(Ltcgi, enabled ? 1 : 0);
        }

        private static bool TryModuleKeywords(Material material, string property, out LocalKeyword off, out LocalKeyword on)
        {
            var space = material.shader.keywordSpace;
            string key = property.ToUpperInvariant();
            off = space.FindKeyword(key + "_0");
            on = space.FindKeyword(key + "_1");
            return material.HasProperty(property) && off.isValid && on.isValid;
        }

        internal static bool ModuleMismatch(Material material, string property) =>
            TryModuleKeywords(material, property, out var off, out var on) &&
            KeywordMismatch(material, off, on, Number(material, property));

        private static bool KeywordMismatch(Material material, LocalKeyword off, LocalKeyword on, float value)
        {
            bool onSet = material.IsKeywordEnabled(on);
            return value == 0 ? onSet : value != 1 || !onSet || material.IsKeywordEnabled(off);
        }

        internal static void AddModuleChange(Material material, Edit edit, string property, int value)
        {
            if (!material.HasProperty(property)) return;
            bool sync = TryModuleKeywords(material, property, out var off, out var on) && KeywordMismatch(material, off, on, value);
            edit.Number(property, value);
            if (sync) edit.Add(() => {
                material.SetKeyword(off, value == 0);
                material.SetKeyword(on, value != 0);
            });
        }

        internal sealed class Edit
        {
            private static readonly Type SerializedPropertyType = typeof(Material).Assembly.GetType("UnityEngine.MaterialSerializedProperty");
            private static readonly object CustomQueue = Enum.Parse(SerializedPropertyType, "CustomRenderQueue");
            private static readonly MethodInfo GetSerializedState = typeof(Material).GetMethod("GetPropertyState",
                BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { SerializedPropertyType,
                    typeof(bool).MakeByRefType(), typeof(bool).MakeByRefType(), typeof(bool).MakeByRefType() }, null);
            private static readonly PropertyInfo RawQueue = typeof(Material).GetProperty("rawRenderQueue",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            private readonly Material material;
            private string revertedProperty;
            internal readonly List<Action> Writes = new();
            internal readonly HashSet<string> Locks = new();
            private readonly List<Action> groupWrites = new();
            private readonly HashSet<string> groupLocks = new();
            internal Edit(Material material) => this.material = material;
            internal void Add(Action write) => Writes.Add(write);

            private bool RequireUnlocked(string name)
            {
                if (!material.IsPropertyLockedByAncestor(name)) return true;
                Locks.Add(name);
                return false;
            }

            internal void Number(string name, float value)
            {
                if (name == revertedProperty || CotoonStylePresets.Number(material, name) == value || !RequireUnlocked(name)) return;
                bool integer = material.shader.GetPropertyType(material.shader.FindPropertyIndex(name)) == ShaderPropertyType.Int;
                Add(() => { if (integer) material.SetInteger(name, (int)value); else material.SetFloat(name, value); });
            }

            internal float RevertNumber(string name)
            {
                if (!material.parent || !material.IsPropertyOverriden(name)) return CotoonStylePresets.Number(material, name);
                if (!RequireUnlocked(name)) return CotoonStylePresets.Number(material, name);

                // Plan companions using the inherited value without creating a new override.
                revertedProperty = name;
                Add(() => material.RevertPropertyOverride(name));
                return CotoonStylePresets.Number(material.parent, name);
            }

            internal void RenderQueue(int value)
            {
                if ((int)RawQueue.GetValue(material) == value) return;
                if (material.parent)
                {
                    // Unity stores the queue lock separately from shader property locks.
                    var state = new[] { CustomQueue, false, false, false };
                    GetSerializedState.Invoke(material, state);
                    if ((bool)state[3])
                    {
                        Locks.Add("Render Queue");
                        return;
                    }
                }
                Add(() => material.renderQueue = value);
            }

            internal void Tint(string name, Color value)
            {
                if (material.GetColor(name).Equals(value) || !RequireUnlocked(name)) return;
                Add(() => material.SetColor(name, value));
            }

            internal void Vector(string name, Vector4 value)
            {
                if (material.GetVector(name).Equals(value) || !RequireUnlocked(name)) return;
                Add(() => material.SetVector(name, value));
            }

            internal void Group(Action<Edit> plan)
            {
                var group = new Edit(material);
                plan(group);
                if (group.Locks.Count == 0) groupWrites.AddRange(group.Writes);
                else groupLocks.UnionWith(group.Locks);
            }

            internal void Commit(EditResult result)
            {
                if (Locks.Count == 0) groupWrites.AddRange(Writes);
                groupLocks.UnionWith(Locks);
                if (groupLocks.Count > 0) result.Skipped.Add(material, groupLocks.OrderBy(name => name).ToArray());
                if (groupWrites.Count == 0) return;
                foreach (var write in groupWrites) write();
                EditorUtility.SetDirty(material);
            }
        }

        internal sealed class EditResult
        {
            internal readonly Dictionary<Material, string[]> Skipped = new();
        }

        private static Material[] SortParentFirst(IEnumerable<Material> materials) =>
            materials.Where(IsCotoon).Distinct().OrderBy(material => {
                int depth = 0;
                var visited = new HashSet<Material> { material };
                for (var parent = material.parent; parent && visited.Add(parent); parent = parent.parent) depth++;
                return depth;
            }).ToArray();

        internal static EditResult Apply(Material[] materials, string label, Action<Material, Edit> plan, VisualElementSource source)
        {
            var result = new EditResult();
            var ordered = SortParentFirst(materials);
            if (ordered.Length > 0) Undo.RecordObjects(ordered, label);
            foreach (var material in ordered)
            {
                var edit = new Edit(material);
                plan(material, edit);
                edit.Commit(result);
            }
            source.Report(result);
            SCUpdateEvent.Invoke();
            return result;
        }

        internal readonly struct VisualElementSource
        {
            private readonly UnityEngine.UIElements.VisualElement element;
            internal VisualElementSource(UnityEngine.UIElements.VisualElement element) => this.element = element;
            internal void Report(EditResult result) => CotoonPanelController.Report(element, result);
        }
    }
}
