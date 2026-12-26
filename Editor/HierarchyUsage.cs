using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace WorldCheck.Editor
{
    // Only additive counters belong here. Distinct materials and textures may span branches.
    internal sealed class HierarchyUsage
    {
        internal enum Metric { Triangles, Renderers, Lights, Shadows, Particles, Audio }

        internal readonly struct Counts
        {
            readonly long triangles, particles;
            readonly int renderers, lights, shadows, audio;

            Counts(long triangles, int renderers, int lights, int shadows, long particles, int audio)
            {
                this.triangles = triangles;
                this.renderers = renderers;
                this.lights = lights;
                this.shadows = shadows;
                this.particles = particles;
                this.audio = audio;
            }

            internal Counts(Metrics m) : this(m.triangles, m.renderers, m.realtimeLights,
                m.shadowLights, m.particleCapacity, m.audioSources) { }

            public static Counts operator -(Counts a, Counts b) =>
                new Counts(a.triangles - b.triangles, a.renderers - b.renderers, a.lights - b.lights,
                    a.shadows - b.shadows, a.particles - b.particles, a.audio - b.audio);

            public static Counts operator +(Counts a, Counts b) =>
                new Counts(a.triangles + b.triangles, a.renderers + b.renderers, a.lights + b.lights,
                    a.shadows + b.shadows, a.particles + b.particles, a.audio + b.audio);

            internal long this[Metric metric] => metric switch
            {
                Metric.Triangles => triangles,
                Metric.Renderers => renderers,
                Metric.Lights => lights,
                Metric.Shadows => shadows,
                Metric.Particles => particles,
                Metric.Audio => audio,
                _ => throw new ArgumentOutOfRangeException(nameof(metric))
            };
        }

        internal sealed class Node
        {
            internal readonly GameObject owner;
            internal readonly string label;
            internal readonly Node parent;
            internal readonly Counts own;
            internal Counts total;
            List<Node> children;
            internal int ChildCount => children?.Count ?? 0;

            internal Node(GameObject owner, Node parent, Counts own)
            {
                this.owner = owner;
                this.parent = parent;
                this.own = total = own;
                label = owner ? $"{owner.name}[{owner.transform.GetSiblingIndex()}]" : "全场景";
                if (parent != null) (parent.children ??= new List<Node>()).Add(this);
            }

            internal List<Node> Ranked(Metric metric)
            {
                if (children == null) return new List<Node>();
                var result = new List<Node>(children);
                result.Sort((a, b) =>
                {
                    int order = b.total[metric].CompareTo(a.total[metric]);
                    return order != 0 ? order : string.CompareOrdinal(a.label, b.label);
                });
                return result;
            }

            internal bool CanLocate(Scene scene) =>
                owner && owner.scene == scene && scene == SceneManager.GetActiveScene();
        }

        internal readonly Node root = new Node(null, null, default);
        readonly Dictionary<GameObject, Node> nodes = new Dictionary<GameObject, Node>();
        readonly List<Node> traversal = new List<Node>();

        internal Node Find(GameObject owner) =>
            owner && nodes.TryGetValue(owner, out var node) ? node : null;

        internal void Record(Transform transform, Counts own)
        {
            var parent = transform.parent;
            var node = new Node(transform.gameObject, parent ? nodes[parent.gameObject] : root, own);
            nodes.Add(node.owner, node);
            traversal.Add(node);
        }

        internal void Finish()
        {
            // The scanner visits parents first. Reverse order rolls up each edge once.
            for (int i = traversal.Count - 1; i >= 0; i--)
            {
                var node = traversal[i];
                node.parent.total += node.total;
            }
            traversal.Clear();
        }
    }
}
