using System;
using System.Collections.Generic;
using UnityEngine;

namespace WorldCheck.Editor
{
    // Window-only snapshots. Keep Unity references and ranking data out of exported reports.
    internal sealed class Hotspots
    {
        internal const int Limit = 10;
        internal readonly ResourceUsage usage = new ResourceUsage();
        internal readonly HierarchyUsage hierarchy = new HierarchyUsage();

        internal readonly struct Entry
        {
            internal readonly long rank;
            internal readonly GameObject owner;
            internal readonly Texture texture;
            internal readonly string path, detail;

            internal Entry(long rank, GameObject owner, string path, string detail, Texture texture = null)
            {
                this.rank = rank;
                this.owner = owner;
                this.path = path;
                this.detail = detail;
                this.texture = texture;
            }
        }

        internal readonly List<Entry> meshes = new List<Entry>(Limit);
        internal readonly List<Entry> textures = new List<Entry>(Limit);
        internal readonly List<Entry> lights = new List<Entry>(Limit);

        // Retain only the best ten, even for scenes with thousands of renderers.
        static void Add(List<Entry> rows, Entry entry)
        {
            int index = 0;
            while (index < rows.Count)
            {
                var other = rows[index];
                if (entry.rank > other.rank) break;
                if (entry.rank == other.rank && string.CompareOrdinal(entry.path, other.path) < 0) break;
                index++;
            }
            if (index == Limit) return;
            if (rows.Count == Limit) rows.RemoveAt(Limit - 1);
            rows.Insert(index, entry);
        }

        internal void RecordMesh(GameObject owner, string path, Mesh mesh, long triangles)
        {
            usage.MeshInstance(owner, mesh, triangles);
            if (triangles > 0)
                Add(meshes, new Entry(triangles, owner, path, mesh.name));
        }

        internal void RecordTexture(GameObject owner, string path, Material material, string property, Texture texture)
        {
            int edge = Math.Max(texture.width, texture.height);
            Add(textures, new Entry(edge, owner, path,
                $"{texture.width} × {texture.height} · {texture.name} · {material.name} / {property}", texture));
        }

        internal void RecordLight(GameObject owner, string path, Light light)
        {
            int priority = light.shadows == LightShadows.None ? 0 : light.type == LightType.Point ? 2 : 1;
            Add(lights, new Entry(priority, owner, path,
                $"{light.type} · {light.lightmapBakeType} · 阴影 {light.shadows}"));
        }
    }
}
