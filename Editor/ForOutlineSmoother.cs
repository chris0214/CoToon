// Adapted from lilxyzw/NonToon. See THIRD_PARTY_NOTICES.md.
using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Cotoon.Editor
{
    public class ForOutlineSmoother
    {
        private static int ID_OutlineFromVertexColor = -1;
        [InitializeOnLoadMethod]
        private static void InitializeInternal()
        {
            // The shader package can run without OutlineSmoother installed.
            var processor = Type.GetType("jp.lilxyzw.outlinesmoother.OutlineSmootherProcessor, jp.lilxyzw.outlinesmoother");
            if (processor == null) return;

            AddCallback(processor, "outputCallbacks", nameof(VectorAndZOffset));
            AddCallback(processor, "materialModifyCallbacks", nameof(ModifyOutlineVertexR2Width));
        }

        private static void AddCallback(Type processor, string memberName, string methodName)
        {
            const BindingFlags staticMember = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            var list = processor.GetField(memberName, staticMember)?.GetValue(null)
                ?? processor.GetProperty(memberName, staticMember)?.GetValue(null);
            if (list == null) return;

            var add = list.GetType().GetMethod("Add");
            var callback = typeof(ForOutlineSmoother).GetMethod(methodName, staticMember);
            if (add == null || callback == null) return;

            var handler = Delegate.CreateDelegate(add.GetParameters()[0].ParameterType, callback, false);
            if (handler != null) add.Invoke(list, new object[] { handler });
        }

        private static bool VectorAndZOffset(Shader shader, float x, float y, float z, float width, float zoffset, ref Color color)
        {
            if (!shader || shader.name != "Cotoon") return false;
            color = new(Mathf.Lerp(0.5f, x, width), Mathf.Lerp(0.5f, y, width), Mathf.Lerp(0.5f, z, width), zoffset);
            return true;
        }

        private static bool ModifyOutlineVertexR2Width(ref Material material)
        {
            if (material.shader.name != "Cotoon") return false;
            if (ID_OutlineFromVertexColor == -1) ID_OutlineFromVertexColor = Shader.PropertyToID("_OutlineFromVertexColor");
            material.SetInteger(ID_OutlineFromVertexColor, 1);
            return true;
        }
    }
}
