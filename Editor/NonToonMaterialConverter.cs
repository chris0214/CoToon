using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static Cotoon.Editor.CotoonStylePresets;
using static Cotoon.Editor.CTRenderingModeElement;

namespace Cotoon.Editor
{
    // Keep this editor independent of the NonToon assembly. Read actual imported
    // properties so material variants are flattened without changing the parent.
    internal static class NonToonMaterialConverter
    {
        internal static string Target(Material m) => !m || !m.shader ? null : m.shader.name switch
        {
            "NonToon" => "Cotoon",
            "NonToonFur" => "CotoonFur",
            _ => null
        };

        private const string ModulePrefix = "_jp_lilxyzw_nontoon_";

        private static string Destination(string name) => name switch
        {
            "_NTShadowBias" => ShadowBias,
            "_NTDitherTex" => DitherTexture,
            _ => name.StartsWith(ModulePrefix, StringComparison.Ordinal)
                ? "_com_cotoon_" + name.Substring(ModulePrefix.Length) : name
        };

        internal static Material Create(Material source, CotoonMaterialRole role, bool tune)
        {
            var name = Target(source);
            var shader = name == null ? null : Shader.Find(name);
            if (!shader || !shader.isSupported || ShaderUtil.ShaderHasError(shader))
                throw new InvalidOperationException($"请先检查 {name ?? "NonToon"} 着色器是否可用。");

            var copy = new Material(shader) { name = source.name };
            try
            {
                for (int i = 0; i < source.shader.GetPropertyCount(); ++i)
                    CopyProperty(source, copy, i);

                copy.enableInstancing = source.enableInstancing;
                copy.doubleSidedGI = source.doubleSidedGI;
                copy.globalIlluminationFlags = source.globalIlluminationFlags;
                for (int i = 0; i < source.passCount; i++)
                {
                    var pass = source.GetPassName(i);
                    if (!string.IsNullOrEmpty(pass) && !source.GetShaderPassEnabled(pass))
                        copy.SetShaderPassEnabled(pass, false);
                }
                foreach (var keyword in source.enabledKeywords)
                {
                    var local = shader.keywordSpace.FindKeyword(keyword.name);
                    if (local.isValid) copy.EnableKeyword(local);
                }
                SyncState(source, copy);
                if (role != CotoonMaterialRole.Auto) copy.SetOverrideTag(RoleTag, role.ToString());
                if (tune) TunePreview(copy);
                return copy;
            }
            catch
            {
                UnityEngine.Object.DestroyImmediate(copy);
                throw;
            }
        }

        private static void CopyProperty(Material source, Material copy, int index)
        {
            var from = source.shader.GetPropertyName(index);
            var to = Destination(from);
            int dest = copy.shader.FindPropertyIndex(to);
            var kind = source.shader.GetPropertyType(index);
            // A stripped module cannot be migrated safely. Fail before assigning any slots.
            if (dest < 0 || kind != copy.shader.GetPropertyType(dest) ||
                kind == ShaderPropertyType.Texture &&
                source.shader.GetPropertyTextureDimension(index) != copy.shader.GetPropertyTextureDimension(dest))
                throw new InvalidOperationException($"{source.name} 缺少兼容参数 {to}。请检查 Shader Core 的模块选择和版本。");

            switch (kind)
            {
                case ShaderPropertyType.Texture:
                    var texture = source.GetTexture(from);
                    if (texture && !EditorUtility.IsPersistent(texture))
                        throw new InvalidOperationException($"{source.name} 的 {from} 使用临时贴图，请先将贴图保存为资源。");
                    copy.SetTexture(to, texture);
                    copy.SetTextureOffset(to, source.GetTextureOffset(from));
                    copy.SetTextureScale(to, source.GetTextureScale(from));
                    break;
                case ShaderPropertyType.Color: copy.SetColor(to, source.GetColor(from)); break;
                case ShaderPropertyType.Vector: copy.SetVector(to, source.GetVector(from)); break;
                case ShaderPropertyType.Int: copy.SetInteger(to, source.GetInteger(from)); break;
                default: copy.SetFloat(to, source.GetFloat(from)); break;
            }
        }

        private static void SyncState(Material source, Material copy)
        {
            // Respect custom orders and disabled additive passes (e.g. fake shadow layers).
            int queue = source.renderQueue;
            copy.renderQueue = queue == source.shader.renderQueue ? -1 : queue;
            bool dither = HasDitherTexture(copy);
            var edit = new Edit(copy);
            edit.Number(UseDither, dither ? 1 : 0);
            AddLtcgiChange(copy, edit, Number(source, Ltcgi) != 0);
            foreach (var module in OptionalModules)
            {
                var property = EnableProperty(module);
                AddModuleChange(copy, edit, property, Number(copy, property) != 0 ? 1 : 0);
            }
            edit.Commit(new EditResult());

            if (!SupportsMode(copy)) return;
            int mode = ReadMode(copy);
            if (mode < 0) throw new InvalidOperationException($"{source.name} 的透明模式无法识别。");
            // NonToon 0.3 uses 2460 for transparent materials in the built-in pipeline.
            // CoToon draws them after opaque geometry. Preserve custom queues.
            if (mode == 2 && queue == 2460) copy.renderQueue = (int)RenderQueue.Transparent;
            copy.SetOverrideTag("RenderType", mode switch { 1 => "TransparentCutout", 2 => "Transparent", _ => "Opaque" });
            if (mode == 1) copy.SetFloat("_AlphaToMask", dither ? 0 : 1);
            if (mode == 2)
            {
                copy.SetFloat("_ZWrite", 0);
                if (Number(source, "_SrcBlendFA") == (int)BlendMode.One)
                    copy.SetFloat("_SrcBlendFA", (int)BlendMode.SrcAlpha);
            }
        }
    }
}
