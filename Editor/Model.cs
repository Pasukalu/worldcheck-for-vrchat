using System;
using System.Collections.Generic;

namespace WorldCheck.Editor
{
    [Serializable]
    public class ScanSettings
    {
        public string platform = "PC";
        // Advisory starter budgets, not VRChat upload limits.
        public int triangles = 1500000, materials = 250, maxTextureEdge = 4096, realtimeLights = 12,
            shadowLights = 4, activeMirrors = 1, skinnedRenderers = 40, particleCapacity = 20000,
            audioSources = 64, udonBehaviours = 400, syncedObjects = 80, realtimeProbes = 1;
        public float supportDepth = 3f;
        public string[] disabledWarnings = new string[0];
        public static ScanSettings Android()
        {
            return new ScanSettings { platform = "Android", triangles = 250000, materials = 80,
                maxTextureEdge = 2048, realtimeLights = 4, shadowLights = 1, activeMirrors = 0,
                skinnedRenderers = 12, particleCapacity = 4000, audioSources = 24,
                udonBehaviours = 200, syncedObjects = 40, realtimeProbes = 0 };
        }
        public void Validate()
        {
            if (platform != "PC" && platform != "Android") throw new ArgumentException("platform must be PC or Android.");
            foreach (var n in new [] {triangles,materials,maxTextureEdge,realtimeLights,shadowLights,activeMirrors,
                skinnedRenderers,particleCapacity,audioSources,udonBehaviours,syncedObjects,realtimeProbes})
                if (n < 0) throw new ArgumentException("Budgets must be nonnegative.");
            if (!(supportDepth > 0 && supportDepth <= 100)) throw new ArgumentException("supportDepth must be in (0,100].");
            foreach (string id in disabledWarnings ?? new string[0])
                if (!Rules.Known(id) || Rules.IsBlocker(id)) throw new ArgumentException("Invalid disabled warning: " + id);
        }
    }
    [Serializable] public class Metrics
    {
        public long triangles, particleCapacity;
        public int objects, activeObjects, renderers, materials, textures, maxTextureEdge, realtimeLights,
            shadowLights, activeMirrors, skinnedRenderers, audioSources, udonBehaviours, syncedObjects, realtimeProbes;
    }
    [Serializable] public class Finding
    {
        public string id, severity, message, path;
        public bool blocking;
        [NonSerialized] public int instanceId;
    }
    [Serializable] public class Report
    {
        public string schema = "worldcheck/1", version = "0.2.0-preview.1", scene, platform;
        public Metrics metrics = new Metrics();
        public ScanSettings settings;
        public List<Finding> findings = new List<Finding>();
        public bool HasBlockers { get { return findings.Exists(x => x.blocking); } }
        public void Add(string id,string path="",int instanceId=0,string detail="")
        {
            if (!Rules.Known(id)) throw new ArgumentException(id);
            bool block = Rules.IsBlocker(id);
            if (!block && Array.IndexOf(settings.disabledWarnings ?? new string[0],id) >= 0) return;
            var label = Rules.Labels[id];
            findings.Add(new Finding { id=id,severity=block?"Error":(id=="WC029"?"Info":"Warning"),
                blocking=block,path=path??"",instanceId=instanceId,
                message=label+(string.IsNullOrEmpty(detail)?"":" | "+detail) });
        }
        public void Finish()
        {
            // WC014–WC025 are derived from the current scene totals, not stored scan
            // observations. Recalculate them rather than appending to an earlier pass.
            findings.RemoveAll(f=>string.CompareOrdinal(f.id,"WC014")>=0 && string.CompareOrdinal(f.id,"WC025")<=0);
            Check("WC014",metrics.triangles,settings.triangles); Check("WC015",metrics.materials,settings.materials);
            Check("WC016",metrics.maxTextureEdge,settings.maxTextureEdge);
            Check("WC017",metrics.realtimeLights,settings.realtimeLights); Check("WC018",metrics.shadowLights,settings.shadowLights);
            Check("WC019",metrics.activeMirrors,settings.activeMirrors);
            Check("WC020",metrics.skinnedRenderers,settings.skinnedRenderers);
            Check("WC021",metrics.particleCapacity,settings.particleCapacity); Check("WC022",metrics.audioSources,settings.audioSources);
            Check("WC023",metrics.udonBehaviours,settings.udonBehaviours); Check("WC024",metrics.syncedObjects,settings.syncedObjects);
            Check("WC025",metrics.realtimeProbes,settings.realtimeProbes);
            findings.Sort((a,b)=>{int c=string.CompareOrdinal(a.id,b.id);if(c==0)c=string.CompareOrdinal(a.path,b.path);
                return c==0?string.CompareOrdinal(a.message,b.message):c;});
        }
        void Check(string id,long value,int limit) {if(value>limit)Add(id,detail:value+" > "+limit+" (author budget)");}
    }
    public static class Rules
    {
        public static bool IsBlocker(string id) {return id=="WC001" || id=="WC002";}
        public static bool Known(string id) {return id!=null && Labels.ContainsKey(id);}
        public static readonly Dictionary<string,string> Labels = new Dictionary<string,string> {
            {"WC001","No active, enabled World scene descriptor. Add or enable one."},
            {"WC002","More than one active, enabled World scene descriptor. Keep one."},
            {"WC003","Missing script slot. Restore the script or remove the orphaned slot."},
            {"WC004","Broken serialized object reference (not an explicitly empty field). Reassign it."},
            {"WC005","Null entry in the explicit spawn list. Review or remove that entry."},
            {"WC006","Spawn at or below respawn height. Verify spawn and respawn height."},
            {"WC007","No supporting collider found below spawn in the probe distance. Verify in ClientSim."},
            {"WC008","No supporting collider found below station exit. Verify dismount in a client."},
            {"WC009","Empty renderer material slot. Check whether this surface should render."},
            {"WC010","Mesh renderer has no usable mesh. Assign one or confirm runtime assignment."},
            {"WC011","MeshCollider has no mesh. Check intended collision."},
            {"WC012","Non-convex MeshCollider attached to a non-kinematic Rigidbody. Review the collider."},
            {"WC013","Material shader missing or internal error shader. Inspect on target platform."},
            {"WC014","Triangle inventory exceeds budget (all enabled mesh renderer instances, all LODs)."},
            {"WC015","Unique shared material count exceeds budget. Review material reuse."},
            {"WC016","Largest referenced material texture dimension exceeds budget. Review import overrides."},
            {"WC017","Realtime or mixed light count exceeds budget. Review bake settings."},
            {"WC018","Shadow-casting realtime/mixed light count exceeds budget. Review shadow settings."},
            {"WC019","Active mirror component count exceeds budget. Consider opt-in activation."},
            {"WC020","Enabled skinned renderer count exceeds budget. Profile on target."},
            {"WC021","Sum of active particle-system capacities exceeds budget. Inspect peak counts."},
            {"WC022","Enabled audio source count exceeds budget (not simultaneous voices)."},
            {"WC023","Enabled Udon behaviour count exceeds budget. Profile event load in a client."},
            {"WC024","Enabled VRC Object Sync count exceeds budget. Check traffic with multiple clients."},
            {"WC025","Enabled realtime reflection probe count exceeds budget. Check update strategy."},
            {"WC026","Spawn belongs to another scene or EditorOnly hierarchy. Check built-scene references."},
            {"WC027","Renderer mesh has more submeshes than material slots. Check rendered submeshes."},
            {"WC028","Realtime reflection probe refreshes every frame. Measure its cost."},
            {"WC029","An SDK member was unavailable or unreadable; dependent checks were skipped."},
            {"WC030","Animator has no controller assigned. Confirm runtime setup if animation is expected."},
            {"WC031","Station exit references another scene or EditorOnly hierarchy. Verify in the built world."}
        };
    }
}

