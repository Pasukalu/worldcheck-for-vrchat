using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace WorldCheck.Editor
{
    public static class WorldScanner
    {
        // Only public SDK members; ignore unavailable members, never infer the opposite.
        static bool Is(Component c, string name)
        {
            for (var t=c.GetType();t!=null;t=t.BaseType) if(t.FullName==name) return true;
            return false;
        }
        static bool Public<T>(Component c,string name,out T value)
        {
            value=default(T);
            try {
                const BindingFlags f=BindingFlags.Instance|BindingFlags.Public;
                var field=c.GetType().GetField(name,f);
                if(field!=null && typeof(T).IsAssignableFrom(field.FieldType)) {value=(T)field.GetValue(c); return true;}
                var prop=c.GetType().GetProperty(name,f);
                if(prop!=null && typeof(T).IsAssignableFrom(prop.PropertyType) && prop.GetIndexParameters().Length==0)
                    {value=(T)prop.GetValue(c,null);return true;}
            } catch (TargetInvocationException) {} catch (InvalidCastException) {}
            return false;
        }
        static string PathOf(Transform t)
        {
            var parts=new Stack<string>();
            while(t!=null){parts.Push(t.name+"["+t.GetSiblingIndex()+"]");t=t.parent;}
            return string.Join("/",parts.ToArray());
        }
        static bool Excluded(Transform t)
        {
            for(;t!=null;t=t.parent) if(t.CompareTag("EditorOnly") || (t.gameObject.hideFlags&HideFlags.DontSaveInBuild)!=0) return true;
            return false;
        }
        static bool Exported(Transform t,Scene scene){return t && t.gameObject.scene==scene && !Excluded(t);}
        public static Report Scan(Scene scene, ScanSettings settings)
        {
            if(!scene.IsValid()||!scene.isLoaded)throw new ArgumentException("WorldCheck requires a loaded scene.");
            if(settings==null)throw new ArgumentNullException(nameof(settings)); settings.Validate();
            // Refresh query poses after editor transform drags; no time step, asset writes or scene edits.
            Physics.SyncTransforms();
            var r=new Report{scene=scene.name,platform=settings.platform,settings=settings};
            // A VPM preview can have a different installed package version from the source baseline.
            // Provenance is optional: a metadata-query failure must not prevent scanning.
            try {
                var package=UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(WorldScanner).Assembly);
                if(package!=null && package.name=="com.pasukalu.worldcheck" && !string.IsNullOrWhiteSpace(package.version))
                    r.version=package.version;
            } catch(Exception) { /* retain the baseline Report.version */ }
            var m=r.metrics;
            var colliders=new List<Collider>();
            var descriptors=new List<Component>();
            var stations=new List<Component>();
            var materials=new HashSet<Material>(); var textures=new HashSet<Texture>(); 
            var pending=new Stack<Transform>();foreach(var root in scene.GetRootGameObjects()) pending.Push(root.transform);
            while(pending.Count!=0)
            {
                var t=pending.Pop(); var go=t.gameObject;
                if(t.CompareTag("EditorOnly") || (go.hideFlags&HideFlags.DontSaveInBuild)!=0)continue;
                for(int i=t.childCount-1;i>=0;i--)pending.Push(t.GetChild(i));
                bool active=go.activeInHierarchy; m.objects++; if(active)m.activeObjects++;
                string path=PathOf(t); int obj=go.GetInstanceID();
                Action<string,string> add=(id,text)=>r.Add(id,path,obj,text);
                foreach(var c in go.GetComponents<Component>())
                {
                    if(!c){add("WC003","");continue;}
                    if((c.hideFlags&HideFlags.DontSaveInBuild)!=0)continue;
                    bool enabled=active && (!(c is Behaviour)||((Behaviour)c).enabled);
                    if(c is MonoBehaviour) InspectRefs(c,add);
                    if(enabled && (Is(c,"VRC.SDKBase.VRC_SceneDescriptor")||Is(c,"VRC.SDK3.Components.VRCSceneDescriptor")))descriptors.Add(c);
                    if(enabled && (Is(c,"VRC.SDKBase.VRCStation")||Is(c,"VRC.SDK3.Components.VRCStation")))stations.Add(c);
                    if(enabled && (Is(c,"VRC.SDKBase.VRC_MirrorReflection")||Is(c,"VRC.SDK3.Components.VRCMirrorReflection")))m.activeMirrors++;
                    if(enabled && Is(c,"VRC.Udon.UdonBehaviour"))m.udonBehaviours++;
                    if(enabled && (Is(c,"VRC.SDK3.Components.VRCObjectSync")||Is(c,"VRC.SDKBase.VRC_ObjectSync")))m.syncedObjects++;
                    if(c is Collider col && active && col.enabled)
                    {
                        if(!col.isTrigger)colliders.Add(col);
                        if(col is MeshCollider mc) {
                            if(!mc.sharedMesh)add("WC011","");
                            if(!mc.convex && mc.attachedRigidbody && !mc.attachedRigidbody.isKinematic)add("WC012","");
                        }
                    }
                    if(c is Renderer ren && active && ren.enabled)
                    {
                        m.renderers++; var mats=ren.sharedMaterials;
                        for(int i=0;i<mats.Length;i++)
                        {
                            var mat=mats[i]; if(!mat){add("WC009","slot "+i);continue;}
                            if(!materials.Add(mat))continue;
                            if(!mat.shader || mat.shader.name=="Hidden/InternalErrorShader"){add("WC013",mat.name);continue;}
                            foreach(var key in mat.GetTexturePropertyNames()) {
                                var tex=mat.GetTexture(key);if(tex && textures.Add(tex))
                                    m.maxTextureEdge=Math.Max(m.maxTextureEdge,Math.Max(tex.width,tex.height)); }
                        }
                        Mesh mesh=null;bool expected=false;
                        if(ren is SkinnedMeshRenderer skin){mesh=skin.sharedMesh;m.skinnedRenderers++;expected=true;}
                        else if(ren is MeshRenderer){
                            var mf=go.GetComponent<MeshFilter>();
                            if(mf && (mf.hideFlags&HideFlags.DontSaveInBuild)==0)mesh=mf.sharedMesh;
                            // A built-in TextMesh supplies its renderer's geometry without a MeshFilter.
                            if(!mesh){
                                var text=go.GetComponent<TextMesh>();
                                expected=!text || (text.hideFlags&HideFlags.DontSaveInBuild)!=0;
                            }
                        }
                        if(expected && !mesh)add("WC010","");
                        if(mesh){
                            if(mesh.subMeshCount>mats.Length)add("WC027",mesh.subMeshCount+" submeshes / "+mats.Length+" slots");
                            for(int i=0;i<mesh.subMeshCount;i++)if(mesh.GetTopology(i)==MeshTopology.Triangles)m.triangles+=mesh.GetIndexCount(i)/3;
                        }
                    }
                    if(c is Light light && enabled && light.lightmapBakeType!=LightmapBakeType.Baked){
                        m.realtimeLights++;if(light.shadows!=LightShadows.None)m.shadowLights++; }
                    if(c is ReflectionProbe probe && enabled && probe.mode==ReflectionProbeMode.Realtime){
                        m.realtimeProbes++; if(probe.refreshMode==ReflectionProbeRefreshMode.EveryFrame)add("WC028",""); }
                    if(c is AudioSource && enabled)m.audioSources++;
                    if(c is ParticleSystem ps && active)m.particleCapacity+=ps.main.maxParticles;
                    if(c is Animator ani && enabled && !ani.runtimeAnimatorController && !ani.hasBoundPlayables)add("WC030","");
                }
            }
            m.materials=materials.Count;m.textures=textures.Count;
            if(descriptors.Count==0)r.Add("WC001");
            if(descriptors.Count>1)foreach(var d in descriptors)r.Add("WC002",PathOf(d.transform),d.gameObject.GetInstanceID());
            // No physics simulation or global raycast. Each ray targets only enumerated active, non-trigger colliders.
            foreach(var d in descriptors)
            {
                var t=d.transform;var p=PathOf(t);int obj=t.gameObject.GetInstanceID();
                if(!Public(d,"spawns",out Transform[] spawns)){r.Add("WC029",p,obj,"spawn list");continue;}
                bool gotHeight=Public(d,"RespawnHeightY",out float height);
                if(!gotHeight)r.Add("WC029",p,obj,"respawn height");
                if(spawns==null||spawns.Length==0)spawns=new[]{t};
                for(int i=0;i<spawns.Length;i++){
                    var s=spawns[i];if(!s){r.Add("WC005",p,obj,"index "+i);continue;}
                    if(!Exported(s,scene)){r.Add("WC026",p,obj,"index "+i);continue;}
                    if(gotHeight && s.position.y<=height)r.Add("WC006",PathOf(s),s.gameObject.GetInstanceID(),"index "+i);
                    Probe(r,s,colliders,"WC007");
                }
            }
            foreach(var st in stations){
                if(!Public(st,"stationExitPlayerLocation",out Transform exit)){r.Add("WC029",PathOf(st.transform),st.gameObject.GetInstanceID(),"station exit");continue;}
                // An unassigned optional exit has no explicit landing point to assess.
                if(!exit)continue;
                if(!Exported(exit,scene))r.Add("WC031",PathOf(st.transform),st.gameObject.GetInstanceID());
                else Probe(r,exit,colliders,"WC008");
            }
            r.Finish();return r;
        }
        static void Probe(Report r,Transform t,List<Collider> colliders,string rule)
        {
            const float lift=.15f;
            var ray=new Ray(t.position+Vector3.up*lift,Vector3.down);float dist=r.settings.supportDepth+lift;
            foreach(var c in colliders)
            {
                if(c.bounds.IntersectRay(ray,out float enter) && enter<=dist &&
                    c.Raycast(ray,out RaycastHit hit,dist) && hit.normal.y>0.1f)return;
            }
            r.Add(rule,PathOf(t),t.gameObject.GetInstanceID(),r.settings.supportDepth+" m; triggers excluded");
        }
        // Each yielded property is the current iterator position, valid until the next MoveNext.
        // Managed-reference IDs are scoped to a serialized host, so never share this set between components.
        internal static IEnumerable<SerializedProperty> VisibleFields(SerializedProperty prop)
        {
            HashSet<long> visited=null;
            bool descend=true;
            while(prop.NextVisible(descend))
            {
                descend=prop.propertyType==SerializedPropertyType.Generic;
                if(prop.propertyType==SerializedPropertyType.ManagedReference)
                {
                    if(visited==null)visited=new HashSet<long>();
                    // SerializeReference can form cyclic or shared graphs; inspect each object once.
                    descend=visited.Add(prop.managedReferenceId);
                }
                if(prop.isArray && prop.propertyType!=SerializedPropertyType.String)
                {
                    string type=prop.arrayElementType;
                    if(type=="UInt8"||type=="SInt8"||type=="char"||type=="float"||type=="int"||type=="string")descend=false;
                }
                yield return prop;
            }
        }
        static void InspectRefs(Component c,Action<string,string> add)
        {
            using(var so=new SerializedObject(c))
            using(var prop=so.GetIterator())
            {
                foreach(var field in VisibleFields(prop))
                {
                    if(field.propertyType==SerializedPropertyType.ObjectReference && field.propertyPath!="m_Script" &&
                        !field.objectReferenceValue && field.objectReferenceInstanceIDValue!=0)
                        add("WC004",c.GetType().Name+"."+field.propertyPath);
                }
            }
        }
    }
}

