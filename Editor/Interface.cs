using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using VRC.SDKBase.Editor.BuildPipeline;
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
        public bool OnBuildRequested(VRCSDKRequestedBuildType type)
        {
            if(type!=VRCSDKRequestedBuildType.Scene||!Preferences.Gate)return true;
            try {
                var r=WorldScanner.Scan(SceneManager.GetActiveScene(),Preferences.Get(EditorUserBuildSettings.activeBuildTarget==BuildTarget.Android));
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
    public sealed class WorldWindow:EditorWindow
    {
        ScanSettings settings; Report report; bool android,editing;Vector2 scroll; string error,filter="",disabled="";
        [MenuItem("Tools/WorldCheck/World Inspector")]
        public static void Open(){GetWindow<WorldWindow>("WorldCheck");}
        void OnEnable(){android=EditorUserBuildSettings.activeBuildTarget==BuildTarget.Android;Load();}
        void Load(){try{settings=Preferences.Get(android);error=null;}catch(Exception e){settings=android?ScanSettings.Android():new ScanSettings();error=e.Message;}
            disabled=string.Join(",",settings.disabledWarnings??new string[0]);}
        void OnGUI()
        {
            scroll=EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.LabelField("WorldCheck / 世界发布前检查",EditorStyles.boldLabel);
            var scene=SceneManager.GetActiveScene();EditorGUILayout.LabelField("当前场景 / Active scene",scene.name);
            EditorGUILayout.HelpBox("只读静态检查。PC / Android 是自定预算，不代表上传资格、帧率或联机实测。",MessageType.Info);
            bool next=GUILayout.Toolbar(android?1:0,new[]{"PC / PCVR","Android 独立运行"})==1;
            if(next!=android){android=next;report=null;Load();}
            if(EditorGUILayout.ToggleLeft("VRChat SDK 构建前拦截明确错误（本机项目设置）",Preferences.Gate)!=Preferences.Gate)
                Preferences.Gate=!Preferences.Gate;
            editing=EditorGUILayout.Foldout(editing,"规则与预算 / Rules & budgets",true);
            if(editing){
                settings.triangles=Edit("Triangles",settings.triangles);settings.materials=Edit("Materials",settings.materials);
                settings.maxTextureEdge=Edit("Texture edge (px)",settings.maxTextureEdge);
                settings.realtimeLights=Edit("Realtime + mixed lights",settings.realtimeLights);settings.shadowLights=Edit("Shadow lights",settings.shadowLights);
                settings.activeMirrors=Edit("Active mirrors",settings.activeMirrors);settings.skinnedRenderers=Edit("Skinned renderers",settings.skinnedRenderers);
                settings.particleCapacity=Edit("Particle capacity",settings.particleCapacity);settings.audioSources=Edit("Audio sources",settings.audioSources);
                settings.udonBehaviours=Edit("Udon behaviours",settings.udonBehaviours);settings.syncedObjects=Edit("Object Sync",settings.syncedObjects);
                settings.realtimeProbes=Edit("Realtime probes",settings.realtimeProbes);
                settings.supportDepth=EditorGUILayout.FloatField("Ground probe depth (m)",settings.supportDepth);
                disabled=EditorGUILayout.TextField("Ignore warnings (IDs, CSV)",disabled);
                EditorGUILayout.BeginHorizontal();
                if(GUILayout.Button("保存本机设置"))Try(()=>{Prepare();Preferences.Save(settings);});
                if(GUILayout.Button("恢复预设")){Preferences.Reset(android);Load();report=null;}
                EditorGUILayout.EndHorizontal();
            }
            if(GUILayout.Button("扫描当前场景 / Scan active scene",GUILayout.Height(32)))Try(()=>{
                report=null;Prepare();
                // Freeze the settings with the report even if budgets are edited later.
                var snapshot=JsonUtility.FromJson<ScanSettings>(JsonUtility.ToJson(settings));
                report=WorldScanner.Scan(scene,snapshot);});
            if(!string.IsNullOrEmpty(error))EditorGUILayout.HelpBox(error,MessageType.Warning);
            if(report!=null){
                EditorGUILayout.Space();EditorGUILayout.LabelField("上次扫描 / "+report.scene+" · "+report.platform+" · "+report.findings.Count+" 条",EditorStyles.boldLabel);
                var m=report.metrics;EditorGUILayout.LabelField("三角形 "+m.triangles+"   材质 "+m.materials+"   灯光 "+m.realtimeLights+"   镜子 "+m.activeMirrors);
                if(GUILayout.Button("导出本地 HTML + JSON"))Try(()=>{
                    string path=EditorUtility.OpenFolderPanel("选择本地报告目录","","");if(path!=""){string dir=Output.Save(report,path);EditorUtility.RevealInFinder(Path.Combine(dir,"report.html"));}});
                filter=EditorGUILayout.TextField("过滤 ID / 名称",filter);
                foreach(var f in report.findings){
                    if((f.id+" "+f.path+" "+f.message).IndexOf(filter??"",StringComparison.OrdinalIgnoreCase)<0)continue;
                    EditorGUILayout.LabelField(f.id+" · "+f.severity,EditorStyles.boldLabel);
                    EditorGUILayout.LabelField(f.message,EditorStyles.wordWrappedLabel);
                    if(f.instanceId!=0 && GUILayout.Button("定位 / "+f.path,EditorStyles.miniButton)){
                        var obj=EditorUtility.InstanceIDToObject(f.instanceId);if(obj){Selection.activeObject=obj;EditorGUIUtility.PingObject(obj);}else ShowNotification(new GUIContent("请重新扫描"));}
                }
                if(report.findings.Count==0)EditorGUILayout.HelpBox("未发现已启用规则的问题。仍需客户端及头显实测。",MessageType.Info);
            }EditorGUILayout.EndScrollView();
        }
        static int Edit(string label,int value){return EditorGUILayout.IntField(label,value);}
        void Prepare(){settings.disabledWarnings=Array.ConvertAll((disabled??"").Split(new[]{','},StringSplitOptions.RemoveEmptyEntries),s=>s.Trim().ToUpperInvariant());settings.Validate();}
        void Try(Action act){try{error=null;act();}catch(Exception e){error=e.Message;}}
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

