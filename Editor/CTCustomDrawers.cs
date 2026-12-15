using System;
using System.Linq;
using System.Reflection;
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
    internal static class CTCustomDrawers
    {
        [InitializeOnLoadMethod]
        private static void Init()
        {
            AttributeActions.AddDrawer("CTToggleLTCGI", (editor, property, args, container) =>
                container.Add(new CoupledToggle(property, "Use LTCGI (BIRP)", AddLtcgiChange)));
            AttributeActions.AddDrawer("CTToggleDither", (editor, property, args, container) =>
                container.Add(new CoupledToggle(property, "Use Dither Clip", AddDitherChange)));
            AttributeActions.AddDrawer("CTEmissionScroll", (editor, property, args, container) =>
                container.Add(new EmissionScroll(property)));
        }

        internal static Material[] CurrentMaterials(Material[] materials, string name) =>
            materials.Where(m => IsCotoon(m) && m.HasProperty(name)).ToArray();

        internal static void GuardTargets<T>(BaseField<T> field, IMaterialPropertyElement owner, Material[] materials, string name)
        {
            // ShaderCore's callbacks dereference Property.targets before or after UpdateUI.
            // Keep that native behavior on the surviving materials and stop the event if none remain.
            void Check(EventBase evt)
            {
                var current = CurrentMaterials(materials, name);
                if (current.Length == 0)
                {
                    field.SetEnabled(false);
                    evt.StopImmediatePropagation();
                }
                else if (!owner.Property.targets.SequenceEqual(current))
                {
                    owner.Property = MaterialEditor.GetMaterialProperty(current, name);
                }
            }

            field.RegisterCallback<SCUpdateEvent>(Check, TrickleDown.TrickleDown);
            field.RegisterCallback<ChangeEvent<T>>(Check, TrickleDown.TrickleDown);
            field.RegisterCallback<PointerUpEvent>(evt => {
                if (evt.button == 1) Check(evt);
            }, TrickleDown.TrickleDown);
        }

        internal static void BindCoupledMenu<T>(BaseField<T> field, IMaterialPropertyElement owner,
            Material[] materials, string undoLabel, Action<Material, Edit, float> plan)
        {
            string name = owner.Property.name;
            field.RegisterCallback<PointerUpEvent>(evt => {
                if (evt.button != 1 || evt.target is not VisualElement target ||
                    (target != field.labelElement && !field.labelElement.Contains(target))) return;

                // The field receives the event before ShaderCore's label callback.
                evt.StopImmediatePropagation();
                var current = CurrentMaterials(materials, name);
                if (current.Length == 0) return;
                bool overridden = current[0].IsPropertyOverriden(name);
                string[] actions = overridden
                    ? new[] { "Copy", "Paste", "Apply to parent", "Revert", "Copy Name" }
                    : new[] { "Copy", "Paste", "Reset", "Copy Name" };
                SCL10n.Load(owner.ModuleID);
                EditorUtility.DisplayCustomMenu(new Rect(Event.current.mousePosition, Vector2.one),
                    actions.Select(action => new GUIContent(SCL10n.L(action))).ToArray(), -1, (_, _, index) => {
                        current = CurrentMaterials(materials, name);
                        if (current.Length == 0) return;
                        MaterialProperty property = MaterialEditor.GetMaterialProperty(current, name);
                        var source = new VisualElementSource(field);
                        switch (actions[index])
                        {
                            case "Copy":
                                NativePropertyMenu.Copy.Invoke(null, new object[] { property });
                                break;
                            case "Copy Name":
                                GUIUtility.systemCopyBuffer = name;
                                break;
                            case "Apply to parent":
                                NativePropertyMenu.ApplyToParent.Invoke(null, new object[] { new[] { property } });
                                SCUpdateEvent.Invoke();
                                break;
                            case "Paste":
                                var shader = current[0].shader;
                                if (NativePropertyMenu.TryReadNumber(shader.GetPropertyType(shader.FindPropertyIndex(name)), out float value))
                                    Apply(current, undoLabel, (m, edit) => plan(m, edit, value), source);
                                break;
                            case "Reset":
                                Apply(current, undoLabel, (m, edit) => plan(m, edit, DefaultNumber(m, name)), source);
                                break;
                            case "Revert":
                                Apply(current, undoLabel, (m, edit) => plan(m, edit, edit.RevertNumber(name)), source);
                                break;
                        }
                    }, null);
            }, TrickleDown.TrickleDown);
        }

        private static float DefaultNumber(Material material, string name)
        {
            int index = material.shader.FindPropertyIndex(name);
            return material.shader.GetPropertyType(index) == ShaderPropertyType.Int
                ? material.shader.GetPropertyDefaultIntValue(index)
                : material.shader.GetPropertyDefaultFloatValue(index);
        }

        private static class NativePropertyMenu
        {
            // These are the helpers used by ShaderCore's own label menu.
            private static readonly Assembly ShaderCore = typeof(IMaterialPropertyElement).Assembly;
            internal static readonly MethodInfo Copy = ShaderCore.GetType("jp.lilxyzw.shadercore.MaterialPropertyUtils").GetMethod("Copy");
            internal static readonly MethodInfo ApplyToParent = ShaderCore.GetType("jp.lilxyzw.shadercore.PropertyClipboard").GetMethod("ApplyToParent");
            private static readonly Type Clipboard = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.Clipboard");
            private static readonly PropertyInfo HasInt = Clipboard.GetProperty("hasInteger");
            private static readonly PropertyInfo IntValue = Clipboard.GetProperty("integerValue");
            private static readonly PropertyInfo HasFloat = Clipboard.GetProperty("hasFloat");
            private static readonly PropertyInfo FloatValue = Clipboard.GetProperty("floatValue");

            internal static bool TryReadNumber(ShaderPropertyType type, out float value)
            {
                value = 0;
                if (type == ShaderPropertyType.Int)
                {
                    if (!(bool)HasInt.GetValue(null)) return false;
                    value = (int)IntValue.GetValue(null);
                }
                else
                {
                    if (!(bool)HasFloat.GetValue(null)) return false;
                    value = (float)FloatValue.GetValue(null);
                }
                return true;
            }
        }

        private sealed class CoupledToggle : Toggle, IMaterialPropertyElement
        {
            public MaterialProperty Property { get; set; }
            public string ModuleID { get; set; }
            public string LocalizedLabel { get; set; }
            private readonly Material[] materials;
            private readonly string propertyName;

            internal CoupledToggle(MaterialProperty property, string undoLabel, Action<Material, Edit, bool> plan)
            {
                materials = Materials(property.targets);
                propertyName = property.name;
                GuardTargets(this, this, materials, propertyName);
                ((IMaterialPropertyElement)this).InitializeVisualElement(this, UpdateUI, property);
                BindCoupledMenu(this, this, materials, undoLabel, (m, edit, value) => plan(m, edit, value != 0));
                this.RegisterValueChangedCallback(evt => {
                    bool enabled = evt.newValue;
                    Apply(CurrentMaterials(materials, propertyName), undoLabel, (m, edit) => plan(m, edit, enabled), new VisualElementSource(this));
                    UpdateUI();
                });
            }

            public void UpdateUI()
            {
                var current = CurrentMaterials(materials, propertyName);
                if (current.Length == 0) return;
                bool enabled = Number(current[0], propertyName) != 0;
                SetValueWithoutNotify(enabled);
                showMixedValue = current.Any(m => (Number(m, propertyName) != 0) != enabled);
            }
        }

        private sealed class EmissionScroll : BaseField<Vector4>, IMaterialPropertyElement
        {
            private static readonly string[] Labels = { "UV Scroll X", "UV Scroll Y", "Pulse Hz", "Pulse Floor (0-1)" };
            private readonly FloatField[] components = new FloatField[4];
            private readonly Material[] materials;
            private readonly string propertyName;
            public MaterialProperty Property { get; set; }
            public string ModuleID { get; set; }
            public string LocalizedLabel { get; set; }

            internal EmissionScroll(MaterialProperty property) : this(property, new VisualElement()) { }

            private EmissionScroll(MaterialProperty property, VisualElement input) : base(null, input)
            {
                materials = Materials(property.targets);
                propertyName = property.name;
                style.flexDirection = FlexDirection.Column;
                style.minWidth = 0;
                input.style.flexDirection = FlexDirection.Row;
                input.style.flexWrap = Wrap.Wrap;
                for (int i = 0; i < components.Length; i++)
                {
                    int component = i;
                    var field = components[i] = new FloatField(SCL10n.L(Labels[i])) { isDelayed = true };
                    field.style.flexDirection = FlexDirection.Column;
                    field.style.flexGrow = 1;
                    field.style.flexBasis = 90;
                    field.labelElement.style.minWidth = 0;
                    field.labelElement.style.whiteSpace = WhiteSpace.Normal;
                    input.Add(field);
                    field.RegisterValueChangedCallback(e => {
                        e.StopPropagation();
                        float value = e.newValue;
                        Apply(CurrentMaterials(materials, propertyName), "Edit Emission Scroll", (m, edit) => {
                            var vector = m.GetVector(propertyName);
                            vector[component] = value;
                            edit.Vector(propertyName, vector);
                        }, new VisualElementSource(this));
                        UpdateUI();
                    });
                }
                GuardTargets(this, this, materials, propertyName);
                ((IMaterialPropertyElement)this).InitializeVisualElement(this, UpdateUI, property);
                RegisterCallback<SCLocalizeEvent>(_ => {
                    SCL10n.Load(ModuleID);
                    for (int i = 0; i < components.Length; i++) components[i].label = SCL10n.L(Labels[i]);
                    UpdateUI();
                });
                RegisterCallback<AttachToPanelEvent>(_ => {
                    Undo.undoRedoPerformed -= UpdateUI;
                    Undo.undoRedoPerformed += UpdateUI;
                    UpdateUI();
                });
                RegisterCallback<DetachFromPanelEvent>(_ => Undo.undoRedoPerformed -= UpdateUI);
            }

            public void UpdateUI()
            {
                var valid = CurrentMaterials(materials, propertyName);
                if (valid.Length == 0) return;
                var vectors = valid.Select(m => m.GetVector(propertyName)).ToArray();
                SetValueWithoutNotify(vectors[0]);
                for (int i = 0; i < components.Length; i++)
                {
                    int component = i;
                    components[i].SetValueWithoutNotify(vectors[0][i]);
                    components[i].showMixedValue = vectors.Any(v => !v[component].Equals(vectors[0][component]));
                }
                bool pulses = vectors.Any(v => v.z > 0);
                components[3].style.opacity = pulses ? 1f : .55f;
                // UpdateUI can run after another module loaded its own translations.
                SCL10n.Load(ModuleID);
                components[3].tooltip = pulses ? null : SCL10n.L("Pulse Hz must be above zero.");
            }
        }
    }
}
