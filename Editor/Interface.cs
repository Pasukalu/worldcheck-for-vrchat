using System;
using System.IO;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using VRC.SDKBase.Editor.BuildPipeline;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Pasukalu.WorldCheck.Editor.Tests")]

namespace WorldCheck.Editor
{
    static class Preferences
    {
        static string Key { get {return "WorldCheck.v1."+Hash128.Compute(Application.dataPath)+".";} }
        public static bool Gate { get {return EditorPrefs.GetBool(Key+"gate",false);} set {EditorPrefs.SetBool(Key+"gate",value);} }
        public static ScanSettings Get(bool android)
        {
            var s=android?ScanSettings.Android():new ScanSettings();
            string v=EditorPrefs.GetString(Key+s.platform,"");
            if(v!="")JsonUtility.FromJsonOverwrite(v,s);s.Validate();return s;
        }
        public static void Save(ScanSettings settings){settings.Validate();EditorPrefs.SetString(Key+settings.platform,JsonUtility.ToJson(settings));}
        public static void Reset(bool android){EditorPrefs.DeleteKey(Key+(android?"Android":"PC"));}
    }
    public sealed class BuildGate:IVRCSDKBuildRequestedCallback
    {
        public int callbackOrder {get { return -100; }}
        // The SDK callback identifies the build kind, not a selected Scene. Only block
        // when the active scene is the unambiguous single loaded authoring scene.
        internal static bool CanInspectScene(Scene scene,int loadedCount,bool prefabStageOpen)
        {
            return loadedCount==1 && !prefabStageOpen && scene.IsValid() && scene.isLoaded &&
                !EditorSceneManager.IsPreviewScene(scene);
        }
        public bool OnBuildRequested(VRCSDKRequestedBuildType type)
        {
            if(type!=VRCSDKRequestedBuildType.Scene)return true;
            try {
                if(!Preferences.Gate)return true;
                var scene=SceneManager.GetActiveScene();
                if(!CanInspectScene(scene,SceneManager.loadedSceneCount,PrefabStageUtility.GetCurrentPrefabStage()!=null))
                {
                    Debug.LogWarning("WorldCheck skipped the optional build gate: no unambiguous single loaded authoring scene. Inspect the intended world scene before building.");
                    return true;
                }
                var r=WorldScanner.Scan(scene,Preferences.Get(EditorUserBuildSettings.activeBuildTarget==BuildTarget.Android));
                if(r.HasBlockers){Debug.LogError("WorldCheck: check WC001/WC002 in Tools > WorldCheck > World Inspector. Disable the optional gate in the inspector to bypass.");return false;}
            } catch(Exception e){Debug.LogWarning("WorldCheck scan incomplete (non-blocking): "+e.Message);}
            return true;
        }
    }
    public static class Batch
    {
        static string Arg(string[] a,string k){int i=Array.IndexOf(a,k);if(i<0)return null;
            if(i+1>=a.Length||a[i+1].StartsWith("-"))throw new ArgumentException("Missing value for "+k);return a[i+1];}
        // -quit is deliberately unnecessary: exit code reflects this method.
        public static void Run()
        {
            if(!Application.isBatchMode){Debug.LogError("WorldCheck.Batch is for -batchmode only.");return;}
            int code=2;
            try {
                var a=Environment.GetCommandLineArgs(); string scene=Arg(a,"-wcScene"), dest=Arg(a,"-wcOutput"),
                    profile=Arg(a,"-wcPlatform")??"PC", config=Arg(a,"-wcConfig");
                if(string.IsNullOrEmpty(scene) || !scene.StartsWith("Assets/",StringComparison.Ordinal) ||
                   scene.Contains("..") || !scene.EndsWith(".unity",StringComparison.OrdinalIgnoreCase) ||
                   !AssetDatabase.LoadAssetAtPath<SceneAsset>(scene))
                    throw new ArgumentException("-wcScene must name one existing Assets/...unity scene.");
                if(string.IsNullOrWhiteSpace(dest))throw new ArgumentException("-wcOutput requires a local folder.");
                if(profile!="Android"&&profile!="PC")throw new ArgumentException("-wcPlatform must be PC or Android.");
                var s=profile=="Android"?ScanSettings.Android():new ScanSettings();
                if(config!=null){JsonUtility.FromJsonOverwrite(File.ReadAllText(config),s);
                    if(s.platform!=profile)throw new ArgumentException("Config platform does not match -wcPlatform.");}
                s.Validate();
                var r=WorldScanner.Scan(EditorSceneManager.OpenScene(scene,OpenSceneMode.Single),s);
                string dir=Output.Save(r,dest); Debug.Log("WorldCheck report: "+dir);
                code=r.HasBlockers?1:0;
            }catch(Exception ex){Debug.LogError("WorldCheck could not complete: "+ex.Message);}
            EditorApplication.Exit(code);
        }
    }
    // Report findings retain session-local object IDs. Never resolve them in a different scene.
    internal sealed class InspectorSnapshot
    {
        internal enum Level { All, Error, Warning, Info }

        readonly Scene scene;
        readonly int[] counts = new int[4];
        // Capture references at scan time, not IDs resolved against a possibly changed hierarchy.
        readonly Dictionary<int, GameObject> targets = new Dictionary<int, GameObject>();
        readonly List<Finding> matches = new List<Finding>();
        Level matchedLevel;
        string matchedSearch;
        internal readonly Report Report;
        internal bool IsStale { get; private set; }
        internal const int PageSize = 100;

        internal InspectorSnapshot(Scene scene, Report report)
        {
            this.scene = scene;
            Report = report;
            counts[(int)Level.All] = report.findings.Count;
            foreach (var f in report.findings) {
                var level = Severity(f);
                if (level != Level.All) counts[(int)level]++;
                if (f.instanceId != 0 && !targets.ContainsKey(f.instanceId)) {
                    var target = EditorUtility.InstanceIDToObject(f.instanceId) as GameObject;
                    if (target && target.scene == scene) targets.Add(f.instanceId, target);
                }
            }
        }

        internal bool IsFor(Scene active) => active.IsValid() && active.isLoaded && scene == active;
        internal int Count(Level level) => counts[(int)level];
        internal void MarkStale() => IsStale = true;
        internal bool CanExport(Scene active) => IsFor(active) && !IsStale;

        internal IReadOnlyList<Finding> Filter(Level level, string search)
        {
            search = search ?? "";
            if (matchedSearch != search || matchedLevel != level) {
                matches.Clear();
                foreach (var f in Report.findings)
                    if (Matches(f, level, search)) matches.Add(f);
                matchedSearch = search;
                matchedLevel = level;
            }
            return matches;
        }

        internal static int PageCount(int matches) => matches == 0 ? 1 : 1 + (matches - 1) / PageSize;

        internal GameObject Resolve(Scene active, int id)
        {
            if (id == 0 || !IsFor(active)) return null;
            // Unity's destroyed-object null check also rejects a deleted object's retained wrapper.
            return targets.TryGetValue(id, out var target) && target && target.scene == active ? target : null;
        }

        static Level Severity(Finding f)
        {
            switch (f.severity) {
                case "Error": return Level.Error;
                case "Warning": return Level.Warning;
                case "Info": return Level.Info;
                default: return Level.All; // An unrecognised severity still appears under All.
            }
        }

        internal static bool Matches(Finding f, Level level, string search)
        {
            if (level != Level.All && Severity(f) != level) return false;
            if (string.IsNullOrEmpty(search)) return true;
            return Contains(f.id, search) || Contains(f.path, search) || Contains(f.message, search);
        }

        static bool Contains(string value, string search) =>
            value != null && value.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    public sealed class WorldWindow:EditorWindow
    {
        static readonly string[] Levels = {"全部", "错误", "警告", "信息"};
        ScanSettings settings; InspectorSnapshot snapshot; InspectorSnapshot.Level level;
        int page;
        bool android,editing;Vector2 scroll; string error,filter="",disabled="";
        [MenuItem("Tools/WorldCheck/World Inspector")]
        public static void Open(){GetWindow<WorldWindow>("WorldCheck");}
        void OnEnable()
        {
            snapshot=null;page=0;
            android=EditorUserBuildSettings.activeBuildTarget==BuildTarget.Android;Load();
            ObjectChangeEvents.changesPublished+=OnObjectChanges;
            EditorApplication.projectChanged+=OnProjectChanged;
            EditorSceneManager.activeSceneChangedInEditMode+=OnActiveSceneChanged;
            EditorSceneManager.sceneClosing+=OnSceneClosing;
            EditorApplication.playModeStateChanged+=OnPlayModeChanged;
        }

        void OnDisable()
        {
            ObjectChangeEvents.changesPublished-=OnObjectChanges;
            EditorApplication.projectChanged-=OnProjectChanged;
            EditorSceneManager.activeSceneChangedInEditMode-=OnActiveSceneChanged;
            EditorSceneManager.sceneClosing-=OnSceneClosing;
            EditorApplication.playModeStateChanged-=OnPlayModeChanged;
            snapshot=null;
        }

        void MarkStale(){if(snapshot!=null){snapshot.MarkStale();Repaint();}}
        // Deliberately conservative: undoable changes may affect shared assets or scene contents.
        // These editor notifications are not proof that unreported/scripted changes did not happen.
        void OnObjectChanges(ref ObjectChangeEventStream stream){if(stream.length>0)MarkStale();}
        void OnProjectChanged(){MarkStale();}
        void OnHierarchyChange(){MarkStale();}
        void OnActiveSceneChanged(Scene previous,Scene next){if(snapshot!=null&&!snapshot.IsFor(next)){snapshot=null;Repaint();}}
        void OnSceneClosing(Scene scene,bool removingScene){if(snapshot!=null&&snapshot.IsFor(scene)){snapshot=null;Repaint();}}
        void OnPlayModeChanged(PlayModeStateChange state){snapshot=null;Repaint();}
        void Load(){try{settings=Preferences.Get(android);error=null;}catch(Exception e){settings=android?ScanSettings.Android():new ScanSettings();error=e.Message;}
            disabled=string.Join(",",settings.disabledWarnings??new string[0]);}
        void OnGUI()
        {
            scroll=EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.LabelField("WorldCheck / 世界发布前检查",EditorStyles.boldLabel);
            var scene=SceneManager.GetActiveScene();
            if(snapshot!=null && !snapshot.IsFor(scene))snapshot=null;
            EditorGUILayout.LabelField("当前场景 / Active scene",!scene.IsValid()?"(无活动场景 / No active scene)":(string.IsNullOrEmpty(scene.name)?"(未保存 / Untitled)":scene.name));
            EditorGUILayout.HelpBox("只读静态检查。PC / Android 是自定预算，不代表上传资格、帧率或联机实测。",MessageType.Info);
            bool next=GUILayout.Toolbar(android?1:0,new[]{"PC / PCVR","Android 独立运行"})==1;
            if(next!=android){android=next;snapshot=null;Load();}
            if(EditorGUILayout.ToggleLeft("VRChat SDK 构建前拦截明确错误（本机项目设置）",Preferences.Gate)!=Preferences.Gate)
                Preferences.Gate=!Preferences.Gate;
            editing=EditorGUILayout.Foldout(editing,"规则与预算 / Rules & budgets",true);
            if(editing){
                EditorGUI.BeginChangeCheck();
                settings.triangles=Edit("Triangles",settings.triangles);settings.materials=Edit("Materials",settings.materials);
                settings.maxTextureEdge=Edit("Texture edge (px)",settings.maxTextureEdge);
                settings.realtimeLights=Edit("Realtime + mixed lights",settings.realtimeLights);settings.shadowLights=Edit("Shadow lights",settings.shadowLights);
                settings.activeMirrors=Edit("Active mirrors",settings.activeMirrors);settings.skinnedRenderers=Edit("Skinned renderers",settings.skinnedRenderers);
                settings.particleCapacity=Edit("Particle capacity",settings.particleCapacity);settings.audioSources=Edit("Audio sources",settings.audioSources);
                settings.udonBehaviours=Edit("Udon behaviours",settings.udonBehaviours);settings.syncedObjects=Edit("Object Sync",settings.syncedObjects);
                settings.realtimeProbes=Edit("Realtime probes",settings.realtimeProbes);
                settings.supportDepth=EditorGUILayout.FloatField("Ground probe depth (m)",settings.supportDepth);
                disabled=EditorGUILayout.TextField("Ignore warnings (IDs, CSV)",disabled);
                if(EditorGUI.EndChangeCheck())MarkStale();
                EditorGUILayout.BeginHorizontal();
                if(GUILayout.Button("保存本机设置"))Try(()=>{Prepare();Preferences.Save(settings);});
                if(GUILayout.Button("恢复预设")){Preferences.Reset(android);Load();snapshot=null;}
                EditorGUILayout.EndHorizontal();
            }
            bool canScan=!EditorApplication.isPlayingOrWillChangePlaymode && scene.IsValid() && scene.isLoaded;
            using(new EditorGUI.DisabledScope(!canScan)) {
                if(GUILayout.Button("扫描当前场景 / Scan active scene",GUILayout.Height(32)))Try(()=>{
                    snapshot=null;page=0;Prepare();
                    // Freeze the settings with the report even if budgets are edited later.
                    var frozen=JsonUtility.FromJson<ScanSettings>(JsonUtility.ToJson(settings));
                    snapshot=new InspectorSnapshot(scene,WorldScanner.Scan(scene,frozen));});
            }
            if(!canScan)EditorGUILayout.HelpBox("请在编辑模式打开有效场景后扫描。",MessageType.Info);
            if(!string.IsNullOrEmpty(error))EditorGUILayout.HelpBox(error,MessageType.Warning);
            if(snapshot!=null){
                // Modal export pickers may dispatch scene and project events while this GUI event
                // is suspended. Keep one report for the remainder of the current drawing pass.
                var displayed=snapshot;
                var report=displayed.Report;
                EditorGUILayout.Space();EditorGUILayout.LabelField("上次扫描 / "+report.scene+" · "+report.platform+" · "+report.findings.Count+" 条",EditorStyles.boldLabel);
                var m=report.metrics;EditorGUILayout.LabelField("三角形 "+m.triangles+"   材质 "+m.materials+"   灯光 "+m.realtimeLights+"   镜子 "+m.activeMirrors);
                EditorGUILayout.LabelField("错误 "+displayed.Count(InspectorSnapshot.Level.Error)+"   警告 "+displayed.Count(InspectorSnapshot.Level.Warning)+"   信息 "+displayed.Count(InspectorSnapshot.Level.Info));
                EditorGUILayout.HelpBox("结果是快照；修改场景或预算后请重新扫描。导出包含全部结果及场景中的对象名称，不受筛选影响。",MessageType.Info);
                if(displayed.IsStale)EditorGUILayout.HelpBox("检测到场景、项目或预算修改。旧结果仅供参考，重新扫描后才能导出。",MessageType.Warning);
                using(new EditorGUI.DisabledScope(!canScan || !displayed.CanExport(scene))) {
                    if(GUILayout.Button("导出完整报告 / HTML + JSON"))Try(()=>Export(displayed));
                }
                var nextLevel=(InspectorSnapshot.Level)GUILayout.Toolbar((int)level,Levels);
                var nextFilter=EditorGUILayout.TextField("过滤 ID / 名称",filter);
                if(nextLevel!=level || nextFilter!=filter)page=0;
                level=nextLevel;filter=nextFilter;
                var matches=displayed.Filter(level,filter);
                int pages=InspectorSnapshot.PageCount(matches.Count);
                page=Math.Min(Math.Max(page,0),pages-1);
                if(pages>1) {
                    EditorGUILayout.BeginHorizontal();
                    using(new EditorGUI.DisabledScope(page==0))if(GUILayout.Button("上一页"))page--;
                    EditorGUILayout.LabelField((page+1)+" / "+pages);
                    using(new EditorGUI.DisabledScope(page==pages-1))if(GUILayout.Button("下一页"))page++;
                    EditorGUILayout.EndHorizontal();
                }
                int first=page*InspectorSnapshot.PageSize;
                int end=first+Math.Min(InspectorSnapshot.PageSize,matches.Count-first);
                for(int i=first;i<end;i++) {
                    var f=matches[i];
                    EditorGUILayout.LabelField(f.id+" · "+f.severity,EditorStyles.boldLabel);
                    EditorGUILayout.LabelField(f.message,EditorStyles.wordWrappedLabel);
                    if(f.instanceId!=0){
                        var obj=displayed.Resolve(SceneManager.GetActiveScene(),f.instanceId);
                        using(new EditorGUI.DisabledScope(!obj))
                            if(GUILayout.Button("定位 / "+f.path,EditorStyles.miniButton)){
                                Selection.activeObject=obj;EditorGUIUtility.PingObject(obj);
                            }
                    }
                }
                if(report.findings.Count==0)EditorGUILayout.HelpBox(displayed.IsStale
                    ?"旧扫描未报告问题，当前状态需重新扫描。"
                    :"未发现已启用规则的问题。仍需客户端及头显实测。",MessageType.Info);
                else if(matches.Count==0)EditorGUILayout.HelpBox("没有匹配项。请选择“全部”或清空搜索。",MessageType.Info);
                else EditorGUILayout.LabelField("当前显示 "+(first+1)+"–"+end+" / "+matches.Count+"（全部 "+report.findings.Count+" 条）");
            }EditorGUILayout.EndScrollView();
        }

        void Export(InspectorSnapshot selected)
        {
            string path=EditorUtility.OpenFolderPanel("选择本地报告目录","","");
            if(string.IsNullOrEmpty(path))return;
            // The modal picker can pump editor events. Recheck the exact snapshot after it closes.
            if(snapshot!=selected || !selected.CanExport(SceneManager.GetActiveScene()) || EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("扫描结果已失效，请重新扫描后导出。");
            string dir=Output.Save(selected.Report,path);
            EditorUtility.RevealInFinder(Path.Combine(dir,"report.html"));
        }

        static int Edit(string label,int value){return EditorGUILayout.IntField(label,value);}
        void Prepare(){settings.disabledWarnings=Array.ConvertAll((disabled??"").Split(new[]{','},StringSplitOptions.RemoveEmptyEntries),s=>s.Trim().ToUpperInvariant());settings.Validate();}
        void Try(Action act){try{error=null;act();}catch(ExitGUIException){throw;}catch(Exception e){error=e.Message;Repaint();}}
    }
    public static class Demo
    {
        [MenuItem("Tools/WorldCheck/Open unsaved demo scene")]
        public static void Open()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)return;
            // Explicit action only. New additive, unsaved scene; no changes to existing scenes/assets.
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);SceneManager.SetActiveScene(scene);
            var stage=GameObject.CreatePrimitive(PrimitiveType.Cube);stage.name="Demo_Floor";stage.transform.localScale=new Vector3(8,.2f,8);
            var go=new GameObject("Demo_EmptyMesh");go.AddComponent<MeshFilter>();go.AddComponent<MeshRenderer>();
            var light=new GameObject("Demo_Light").AddComponent<Light>();light.type=LightType.Point;light.shadows=LightShadows.Soft;
            Debug.Log("WorldCheck demo: scan the new unsaved scene. Expected WC001 and WC010. Close the demo scene without saving to discard.");
            WorldWindow.Open();
        }
    }
}

