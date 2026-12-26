using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace WorldCheck.Editor
{
    // Built only for the Inspector. The public report remains a platform-independent DTO.
    internal sealed class ResourceUsage
    {
        internal sealed class Row
        {
            internal readonly Object asset;
            internal readonly string name, path;
            internal long triangles;
            readonly HashSet<GameObject> owners = new HashSet<GameObject>();
            internal int Count => owners.Count;

            internal Row(Object asset)
            {
                this.asset = asset;
                name = asset.name;
                path = AssetDatabase.GetAssetPath(asset) ?? "";
            }

            internal void Add(GameObject owner) => owners.Add(owner);

            internal GameObject[] Targets(Scene scene)
            {
                if (!asset || !scene.isLoaded || scene != SceneManager.GetActiveScene())
                    return Array.Empty<GameObject>();
                var result = new List<GameObject>(Count);
                var textureMatches = new Dictionary<Material, bool>();
                foreach (var owner in owners)
                {
                    if (!owner || owner.scene != scene || !owner.activeInHierarchy ||
                        WorldScanner.Excluded(owner.transform)) continue;
                    foreach (var renderer in owner.GetComponents<Renderer>())
                    {
                        if (!renderer.enabled || (renderer.hideFlags & HideFlags.DontSaveInBuild) != 0) continue;
                        if (!StillUses(renderer, textureMatches)) continue;
                        result.Add(owner);
                        break;
                    }
                }
                return result.ToArray();
            }

            bool StillUses(Renderer renderer, Dictionary<Material, bool> textureMatches)
            {
                if (asset is Mesh) return WorldScanner.SharedMesh(renderer) == asset;
                foreach (var material in renderer.sharedMaterials)
                {
                    if (!material) continue;
                    if (material == asset) return true;
                    if (!(asset is Texture) || !material.shader) continue;
                    if (!textureMatches.TryGetValue(material, out var match))
                    {
                        foreach (var property in material.GetTexturePropertyNames())
                            if (material.GetTexture(property) == asset) { match = true; break; }
                        textureMatches.Add(material, match);
                    }
                    if (match) return true;
                }
                return false;
            }

            internal bool Matches(string query, bool sharedOnly)
            {
                if (sharedOnly && Count < 2) return false;
                return string.IsNullOrEmpty(query) ||
                    name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    path.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
            }
        }

        internal readonly List<Row> meshes = new List<Row>();
        internal readonly List<Row> materials = new List<Row>();
        internal readonly List<Row> textures = new List<Row>();
        readonly Dictionary<Object, Row> byAsset = new Dictionary<Object, Row>();
        readonly Dictionary<Material, HashSet<Texture>> bindings = new Dictionary<Material, HashSet<Texture>>();

        Row Get(Object asset, List<Row> list)
        {
            if (!byAsset.TryGetValue(asset, out var row))
            {
                row = new Row(asset);
                byAsset.Add(asset, row);
                list.Add(row);
            }
            return row;
        }

        internal void MeshInstance(GameObject owner, Mesh mesh, long triangles)
        {
            var row = Get(mesh, meshes);
            row.Add(owner);
            row.triangles += triangles;
        }

        // The scanner enumerates properties once per material. Replay its texture
        // bindings for later renderers without reopening the material.
        internal void Bind(Material material, Texture texture)
        {
            if (!bindings.TryGetValue(material, out var set))
                bindings.Add(material, set = new HashSet<Texture>());
            set.Add(texture);
        }

        internal void MaterialSlot(GameObject owner, Material material)
        {
            Get(material, materials).Add(owner);
            if (bindings.TryGetValue(material, out var set))
                foreach (var texture in set) Get(texture, textures).Add(owner);
        }

        static int Compare(Row a, Row b)
        {
            int order = b.triangles.CompareTo(a.triangles);
            if (order == 0) order = b.Count.CompareTo(a.Count);
            if (order == 0) order = string.CompareOrdinal(a.name, b.name);
            if (order == 0) order = string.CompareOrdinal(a.path, b.path);
            return order;
        }

        internal void Finish()
        {
            bindings.Clear();
            byAsset.Clear();
            meshes.Sort(Compare);
            materials.Sort(Compare);
            textures.Sort(Compare);
        }
    }
}
