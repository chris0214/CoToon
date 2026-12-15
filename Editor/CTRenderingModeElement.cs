// Adapted from lilxyzw/NonToon. See THIRD_PARTY_NOTICES.md.
using System;
using System.Collections.Generic;
using System.Linq;
using jp.lilxyzw.shadercore;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;
using static Cotoon.Editor.CotoonStylePresets;

#if !UNITY_6000_1_OR_NEWER
using MaterialProperty = jp.lilxyzw.shadercore.MaterialProperty;
#endif

namespace Cotoon.Editor
{
    internal sealed class CTRenderingModeElement : PopupField<int>, IMaterialPropertyElement
    {
        internal const string ModeProperty = "_RenderingMode";
        internal const string UseDither = "_CTUseDither";
        internal const string DitherTexture = "_CTDitherTex";
        private const string Src = "_SrcBlend", Dst = "_DstBlend", ZWrite = "_ZWrite", Alpha = "_AlphaToMask";
        private static readonly string[] Required = { ModeProperty, Src, Dst, ZWrite, Alpha };
        private static readonly string[] ModeNames = { "Opaque", "Cutout", "Transparent" };
        private static readonly string[] Tags = { "Opaque", "TransparentCutout", "Transparent" };
        private static readonly int[] Queues = { -1, 2450, 3000 };

        public MaterialProperty Property { get; set; }
        public string ModuleID { get; set; }
        public string LocalizedLabel { get; set; }
        private readonly Material[] materials;

        [InitializeOnLoadMethod]
        private static void Init() => AttributeActions.AddDrawer("CTRenderingMode", (editor, property, args, container) =>
            container.Add(new CTRenderingModeElement(property)));

        private CTRenderingModeElement(MaterialProperty property)
        {
            materials = Materials(property.targets);
            choices = new List<int> { 0, 1, 2 };
            string[] names = ModeNames.Select(SCL10n.L).ToArray();
            string Format(int v) => v >= 0 && v < names.Length ? names[v] : "";
            formatListItemCallback = Format;
            formatSelectedValueCallback = Format;
            CTCustomDrawers.GuardTargets(this, this, materials, property.name);
            ((IMaterialPropertyElement)this).InitializeVisualElement(this, UpdateUI, property);
            CTCustomDrawers.BindCoupledMenu(this, this, materials, "Change Rendering Mode", (m, edit, value) => {
                if (value == 0 || value == 1 || value == 2) AddModeChange(m, edit, (int)value);
            });
            RegisterCallback<SCLocalizeEvent>(_ => {
                SCL10n.Load(ModuleID);
                names = ModeNames.Select(SCL10n.L).ToArray();
                if (!showMixedValue) textElement.text = Format(value);
            });
            this.RegisterValueChangedCallback(evt => {
                int mode = evt.newValue;
                if (mode >= 0 && mode <= 2)
                    Apply(CurrentMaterials(), "Change Rendering Mode", (m, edit) => AddModeChange(m, edit, mode), new VisualElementSource(this));
                UpdateUI();
            });
            SCStyles.ApplyPopupStyle(this);
        }

        public void UpdateUI()
        {
            var current = CurrentMaterials();
            if (current.Length == 0) return;
            int mode = ReadMode(current[0]);
            SetValueWithoutNotify(mode);
            showMixedValue = current.Any(m => ReadMode(m) != mode);
        }

        private Material[] CurrentMaterials() => materials.Where(SupportsMode).ToArray();

        internal static bool SupportsMode(Material m) => IsCotoon(m) && Required.All(name => m.HasProperty(name));
        internal static int ReadMode(Material m)
        {
            float mode = Number(m, ModeProperty, -1);
            return mode == 0 || mode == 1 || mode == 2 ? (int)mode : -1;
        }
        internal static string ModeName(int mode) => mode >= 0 && mode < ModeNames.Length ? ModeNames[mode] : "Unknown";

        internal static bool HasDitherTexture(Material material)
        {
            var texture = material.HasProperty(DitherTexture) ? material.GetTexture(DitherTexture) : null;
            if (!texture || texture.dimension != TextureDimension.Tex2D || texture.width < 4 || texture.height < 4) return false;
            if (texture is not Texture2D pixels || !pixels.isReadable) return true;

            float a = pixels.GetPixel(0, 0).r;
            float b = pixels.GetPixel(1, 0).r;
            float c = pixels.GetPixel(0, 1).r;
            float d = pixels.GetPixel(1, 1).r;
            return Mathf.Max(Mathf.Max(a, b), Mathf.Max(c, d)) > 0 &&
                   Mathf.Min(Mathf.Min(a, b), Mathf.Min(c, d)) < 0.99f;
        }

        internal static void AddDitherChange(Material m, Edit edit, bool enabled)
        {
            if (!m.HasProperty(UseDither)) return;
            edit.Number(UseDither, enabled ? 1 : 0);
            if (SupportsMode(m) && ReadMode(m) == 1) edit.Number(Alpha, enabled ? 0 : 1);
        }

        private static (int Src, int Dst, int Depth, int Coverage) State(Material m, int mode) =>
            (mode == 2 ? (int)BlendMode.SrcAlpha : (int)BlendMode.One,
             mode == 2 ? (int)BlendMode.OneMinusSrcAlpha : (int)BlendMode.Zero,
             mode == 2 ? 0 : 1, mode == 1 && Number(m, UseDither) == 0 ? 1 : 0);

        internal static bool IsOutOfSync(Material m)
        {
            if (!SupportsMode(m)) return false;
            int mode = ReadMode(m);
            return mode < 0 || IsOutOfSync(m, mode, State(m, mode));
        }

        private static bool IsOutOfSync(Material m, int mode, (int Src, int Dst, int Depth, int Coverage) state) =>
            Number(m, ModeProperty) != mode || Number(m, Src) != state.Src || Number(m, Dst) != state.Dst ||
            Number(m, ZWrite) != state.Depth || Number(m, Alpha) != state.Coverage ||
            m.GetTag("RenderType", false, "") != Tags[mode] || !QueueMatches(mode, m);

        private static bool QueueMatches(int mode, Material m) => mode switch {
            0 => m.renderQueue < 2450 || IsFringeReceiver(m),
            1 => m.renderQueue >= 2450 && m.renderQueue < 3000,
            2 => m.renderQueue >= 2500,
            _ => false
        };

        internal static void AddModeChange(Material m, Edit edit, int mode)
        {
            if (!SupportsMode(m) || mode < 0 || mode > 2) return;
            var state = State(m, mode);
            if (!IsOutOfSync(m, mode, state)) return;
            bool switching = ReadMode(m) != mode;
            edit.Number(ModeProperty, mode);
            edit.Number(Src, state.Src);
            edit.Number(Dst, state.Dst);
            edit.Number(ZWrite, state.Depth);
            edit.Number(Alpha, state.Coverage);
            if (m.GetTag("RenderType", false, "") != Tags[mode]) edit.Add(() => m.SetOverrideTag("RenderType", Tags[mode]));
            if (switching || !QueueMatches(mode, m))
                edit.RenderQueue(mode != 2 && IsFringeReceiver(m) ? FaceQueue : Queues[mode]);
        }
    }
}
