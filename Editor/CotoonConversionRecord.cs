using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Cotoon.Editor
{
    // The asset holds project references and stable scene IDs only. It never
    // attaches a component to the avatar or serializes the scene into a prefab.
    internal sealed class CotoonConversionRecord : ScriptableObject
    {
        [Serializable]
        internal sealed class Binding
        {
            public string rendererId;
            public int index;
            public Material source;
            public Material copy;
        }

        [SerializeField, HideInInspector] private string owner;
        [SerializeField, HideInInspector] internal List<Binding> bindings = new();

        internal static CotoonConversionRecord Find(string ownerId)
        {
            CotoonConversionRecord found = null;
            foreach (var guid in AssetDatabase.FindAssets("t:CotoonConversionRecord", new[] { "Assets" }))
            {
                var entry = AssetDatabase.LoadAssetAtPath<CotoonConversionRecord>(AssetDatabase.GUIDToAssetPath(guid));
                if (!entry || entry.owner != ownerId) continue;
                if (found) throw new InvalidOperationException("这个角色有多份转换记录，请检查是否重复复制了记录文件。");
                found = entry;
            }
            return found;
        }

        internal static string FileStem(string name)
        {
            var invalid = Path.GetInvalidFileNameChars();
            var safe = new string(name.Select(c => invalid.Contains(c) || "/\\:*?\"<>|".Contains(c) ? '_' : c).ToArray()).Trim(' ', '.');
            if (safe.Length > 48) safe = safe.Substring(0, char.IsHighSurrogate(safe[47]) ? 47 : 48).TrimEnd(' ', '.');
            return string.IsNullOrWhiteSpace(safe) ? "Material" : safe;
        }

        private static string AddFolder(string parent, string name)
        {
            string path = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder(parent, name));
            if (string.IsNullOrEmpty(path)) throw new IOException("无法新建目录 " + parent + "/" + name);
            return path;
        }

        internal static CotoonConversionRecord Create(GameObject root, string ownerId)
        {
            const string folder = "Assets/CotoonConversions";
            if (!AssetDatabase.IsValidFolder(folder)) AddFolder("Assets", "CotoonConversions");
            var parent = AddFolder(folder, FileStem(root.name) + "_CoToon");
            var editor = AddFolder(parent, "Editor");
            var record = CreateInstance<CotoonConversionRecord>();
            record.owner = ownerId;
            AssetDatabase.CreateAsset(record, editor + "/Conversion.asset");
            if (!AssetDatabase.Contains(record)) throw new IOException("无法创建转换记录。");
            return record;
        }

        internal string Folder
        {
            get
            {
                var dir = Path.GetDirectoryName(AssetDatabase.GetAssetPath(this));
                if (Path.GetFileName(dir) == "Editor") dir = Path.GetDirectoryName(dir);
                return string.IsNullOrEmpty(dir) ? "Assets" : dir.Replace('\\', '/');
            }
        }

        internal void Save(List<Binding> added)
        {
            if (!AssetDatabase.IsOpenForEdit(this))
                throw new IOException("转换记录不可写，请检查文件权限。");
            int start = bindings.Count;
            try
            {
                bindings.AddRange(added);
                EditorUtility.SetDirty(this);
                AssetDatabase.SaveAssetIfDirty(this);
                if (EditorUtility.IsDirty(this)) throw new IOException("无法保存转换记录。");
            }
            catch
            {
                bindings.RemoveRange(start, bindings.Count - start);
                EditorUtility.SetDirty(this);
                throw;
            }
        }
    }
}
