using System;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Pandamonium.EditorTools
{
    /// <summary>
    /// Small helpers the scene builder uses: create-or-update assets with stable GUIDs, spawn
    /// low-poly objects, and set private [SerializeField] references by name.
    /// </summary>
    static class BuildKit
    {
        public const string ArtDir = "Assets/Art";
        public const string MaterialsDir = ArtDir + "/Materials";
        public const string MeshesDir = ArtDir + "/Meshes";

        static Shader litShader;
        static Shader LitShader => litShader ??= Shader.Find("Universal Render Pipeline/Lit")
            ?? throw new InvalidOperationException("URP Lit shader not found. Is URP the active pipeline?");

        public static Mesh Icosphere, IcoLow, Cylinder, ThinCylinder, Cone, Cube;

        /// <summary>Creates (or refreshes) the shared low-poly mesh assets.</summary>
        public static void PrepareMeshes()
        {
            EnsureFolder(MeshesDir);
            Icosphere = SaveMesh("LP_Icosphere", LowPolyMeshes.Icosphere(1));
            IcoLow = SaveMesh("LP_IcoLow", LowPolyMeshes.Icosphere(0));
            Cylinder = SaveMesh("LP_Cylinder", LowPolyMeshes.Cylinder(10));
            ThinCylinder = SaveMesh("LP_Cylinder6", LowPolyMeshes.Cylinder(6));
            Cone = SaveMesh("LP_Cone", LowPolyMeshes.Cone(7));
            Cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        }

        /// <summary>Gets or creates a flat-coloured URP Lit material. Re-running keeps the same asset GUID.</summary>
        public static Material Mat(string name, Color color, float smoothness = 0.1f)
        {
            EnsureFolder(MaterialsDir);
            string path = $"{MaterialsDir}/M_{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(LitShader);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = LitShader;
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", 0f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>
        /// Gets or creates an opaque URP particle material. Particle colour comes from each
        /// particle (vertex colour), so one white material serves every lane.
        /// </summary>
        public static Material ParticleMat(string name)
        {
            var shader = Shader.Find("Universal Render Pipeline/Particles/Simple Lit")
                ?? throw new InvalidOperationException("URP Particles/Simple Lit shader not found.");
            EnsureFolder(MaterialsDir);
            string path = $"{MaterialsDir}/M_{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            mat.SetColor("_BaseColor", Color.white);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>
        /// A copy of the default TextMesh Pro font material with a dark outline, saved as an asset
        /// (TMP's runtime outline settings would otherwise create an unsaved material instance).
        /// For text drawn over the busy 3D scene.
        /// </summary>
        public static Material OutlinedTextMaterial(Color outline, float width)
        {
            var font = TMP_Settings.defaultFontAsset;
            EnsureFolder(MaterialsDir);
            string path = $"{MaterialsDir}/{font.name} - Outline.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(font.material);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = font.material.shader;
            mat.CopyPropertiesFromMaterial(font.material);
            mat.SetFloat(ShaderUtilities.ID_OutlineWidth, width);
            mat.SetColor(ShaderUtilities.ID_OutlineColor, outline);
            mat.SetFloat(ShaderUtilities.ID_FaceDilate, width * 0.5f); // keep the letters' weight
            // The default font material uses TMP's Mobile SDF shader, which only draws the outline
            // with this keyword on.
            mat.EnableKeyword(ShaderUtilities.Keyword_Outline);
            ShaderUtilities.UpdateShaderRatios(mat); // the shader's outline scale depends on these
            EditorUtility.SetDirty(mat);
            return mat;
        }

        public static Color Hex(string hex)
        {
            if (!ColorUtility.TryParseHtmlString(hex, out var c))
                throw new ArgumentException("Bad colour " + hex);
            return c;
        }

        public static GameObject Group(string name, Transform parent, Vector3 localPosition = default)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            return go;
        }

        /// <summary>Spawns a mesh object with a material. No collider: nothing here uses physics.</summary>
        public static GameObject Shape(string name, Mesh mesh, Material mat, Transform parent,
            Vector3 localPosition, Vector3 localScale, Vector3 localEuler = default)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.Euler(localEuler);
            go.transform.localScale = localScale;
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        /// <summary>A world-space TextMeshPro label (used for the lane keycaps).</summary>
        public static TextMeshPro WorldText(string name, Transform parent, string text, float fontSize,
            Color color, Vector2 size, Vector3 localPosition, Vector3 localEuler)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var tmp = go.AddComponent<TextMeshPro>();
            tmp.font = TMP_Settings.defaultFontAsset;
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = color;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.rectTransform.sizeDelta = size;
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.Euler(localEuler);
            return tmp;
        }

        /// <summary>Sets a (usually private) serialized field by name. Fails loudly if it was renamed.</summary>
        public static void Set(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field)
                ?? throw new InvalidOperationException($"{target.GetType().Name} has no serialized field '{field}'");
            if (value == null)
                throw new InvalidOperationException($"{target.GetType().Name}.{field}: value is null or destroyed");
            prop.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
            so.Update();
            if (prop.objectReferenceValue == null)
                throw new InvalidOperationException(
                    $"{target.GetType().Name}.{field}: Unity rejected the reference to {value.GetType().Name} '{value.name}'");
        }

        public static void SetColor(Object target, string field, Color value)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field)
                ?? throw new InvalidOperationException($"{target.GetType().Name} has no serialized field '{field}'");
            prop.colorValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void SetArray(Object target, string field, Object[] values)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field)
                ?? throw new InvalidOperationException($"{target.GetType().Name} has no serialized field '{field}'");
            prop.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
                prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        /// <summary>Saves a generated mesh, refilling the existing asset so scene references stay valid.</summary>
        static Mesh SaveMesh(string name, Mesh generated)
        {
            string path = $"{MeshesDir}/{name}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            generated.name = name;
            if (existing == null)
            {
                AssetDatabase.CreateAsset(generated, path);
                return generated;
            }
            existing.Clear();
            existing.vertices = generated.vertices;
            existing.normals = generated.normals;
            existing.triangles = generated.triangles;
            existing.RecalculateBounds();
            EditorUtility.SetDirty(existing);
            return existing;
        }
    }
}
