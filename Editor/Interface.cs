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
    internal static class FindingView
    {
        // Counts are per rule, so renaming or reordering objects does not create false changes.
        internal static SortedDictionary<string, int> Changes(Report before, Report after)
        {
            if (before == null || before.platform != after.platform ||
                JsonUtility.ToJson(before.settings) != JsonUtility.ToJson(after.settings))
                return null;

            var changes = new SortedDictionary<string, int>(StringComparer.Ordinal);
            void Count(string id, int delta)
            {
                changes.TryGetValue(id, out var count);
                count += delta;
                if (count == 0) changes.Remove(id);
                else changes[id] = count;
            }
            foreach (var row in before.findings) Count(row.id, -1);
            foreach (var row in after.findings) Count(row.id, 1);
            return changes;
        }

        internal static bool Matches(Finding f, string severity, string query)
        {
            if (!string.IsNullOrEmpty(severity) && severity != f.severity) return false;
            return string.IsNullOrEmpty(query) ||
                f.id.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                f.path.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                f.message.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        internal static GameObject Resolve(Scene scene, int id)
        {
            if (id == 0 || scene != SceneManager.GetActiveScene()) return null;
            var obj = EditorUtility.InstanceIDToObject(id) as GameObject;
            return obj && obj.scene == scene ? obj : null;
        }

        internal static GameObject[] Targets(Scene scene, IEnumerable<Finding> findings)
        {
            var seen = new HashSet<int>();
            var targets = new List<GameObject>();
            foreach (var f in findings)
            {
                if (!seen.Add(f.instanceId)) continue;
                var obj = Resolve(scene, f.instanceId);
                if (obj) targets.Add(obj);
            }
            return targets.ToArray();
        }
    }

    public sealed class WorldWindow:EditorWindow
    {
        static readonly string[] Levels = { "全部", "Error", "Warning", "Info" };
        static readonly string[] HotspotTabs = { "模型", "贴图", "灯光" };
        Hotspots hotspots;
        int hotspotTab;
        bool showHotspots;
        static readonly string[] ResourceTabs = { "网格", "材质", "贴图" };
        const int PageSize = 10;
        static readonly string[] HierarchyMetrics = { "三角形", "渲染器", "实时与混合灯", "阴影灯", "粒子容量", "音源" };
        bool showHierarchy;
        int hierarchyMetric, hierarchyPage;
        HierarchyUsage.Node focus;
        string hierarchyPath;
        List<HierarchyUsage.Node> branches;
        bool showUsage, sharedOnly;
        int resourceTab, page;
        string resourceQuery = "";
        List<ResourceUsage.Row> resourceRows;
        readonly List<Finding> visible = new List<Finding>();
        SortedDictionary<string, int> changes;
        bool showChanges = true;
        int level;
        Scene scannedScene;
        ScanSettings settings; Report report; bool android,editing;Vector2 scroll; string error,filter="",disabled="";
        [MenuItem("Tools/WorldCheck/World Inspector")]
        public static void Open(){GetWindow<WorldWindow>("WorldCheck");}
        void OnEnable()
        {
            android=EditorUserBuildSettings.activeBuildTarget==BuildTarget.Android;
            Load();
            EditorSceneManager.activeSceneChangedInEditMode += SceneChanged;
        }
        void OnDisable(){EditorSceneManager.activeSceneChangedInEditMode -= SceneChanged;}
        void SceneChanged(Scene previous, Scene current)
        {
            report = null;
            ClearInventory();
            changes = null;
            visible.Clear();
            Repaint();
        }
        void Load(){try{settings=Preferences.Get(android);error=null;}catch(Exception e){settings=android?ScanSettings.Android():new ScanSettings();error=e.Message;}
            disabled=string.Join(",",settings.disabledWarnings??new string[0]);}
        void OnGUI()
        {
            scroll=EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.LabelField("WorldCheck / 世界发布前检查",EditorStyles.boldLabel);
            var scene=SceneManager.GetActiveScene();EditorGUILayout.LabelField("当前场景 / Active scene",scene.name);
            EditorGUILayout.HelpBox("只读静态检查。PC / Android 是自定预算，不代表上传资格、帧率或联机实测。",MessageType.Info);
            bool next=GUILayout.Toolbar(android?1:0,new[]{"PC / PCVR","Android 独立运行"})==1;
            if(next!=android){android=next;report=null;ClearInventory();Load();}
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
                if(GUILayout.Button("恢复预设")){Preferences.Reset(android);Load();report=null;ClearInventory();}
                EditorGUILayout.EndHorizontal();
            }
            if(GUILayout.Button("扫描当前场景 / Scan active scene",GUILayout.Height(32)))Try(()=>{
                var previous = scannedScene == scene ? report : null;
                report = null;
                ClearInventory();
                changes = null;
                Prepare();
                // Freeze the settings with the report even if budgets are edited later.
                var snapshot=JsonUtility.FromJson<ScanSettings>(JsonUtility.ToJson(settings));
                var inventory = new Hotspots();
                var nextReport=WorldScanner.Scan(scene,snapshot,inventory);
                hotspots = inventory;
                changes=FindingView.Changes(previous,nextReport);
                report=nextReport;
                scannedScene=scene;});
            if(!string.IsNullOrEmpty(error))EditorGUILayout.HelpBox(error,MessageType.Warning);
            if(report!=null){
                EditorGUILayout.Space();EditorGUILayout.LabelField("上次扫描 / "+report.scene+" · "+report.platform+" · "+report.findings.Count+" 条",EditorStyles.boldLabel);
                var m=report.metrics;EditorGUILayout.LabelField("三角形 "+m.triangles+"   材质 "+m.materials+"   灯光 "+m.realtimeLights+"   镜子 "+m.activeMirrors);
                DrawChanges();
                DrawHierarchy();
                DrawHotspots();
                DrawResourceUsage();
                if(GUILayout.Button("导出完整报告 HTML + JSON"))Try(()=>{
                    string path=EditorUtility.OpenFolderPanel("选择本地报告目录","","");if(path!=""){string dir=Output.Save(report,path);EditorUtility.RevealInFinder(Path.Combine(dir,"report.html"));}});
                level=GUILayout.Toolbar(level, Levels);
                filter=EditorGUILayout.TextField("过滤 ID / 路径 / 消息",filter);
                var query=filter.Trim();
                visible.Clear();
                foreach(var f in report.findings)
                    if(FindingView.Matches(f,level==0?null:Levels[level],query))visible.Add(f);
                EditorGUILayout.BeginHorizontal();
                GUILayout.Label($"匹配 {visible.Count} / {report.findings.Count}");
                using(new EditorGUI.DisabledScope(!visible.Exists(f=>f.instanceId!=0)))
                    if(GUILayout.Button("选中匹配对象")){
                        var targets=FindingView.Targets(scannedScene,visible);
                        if(targets.Length>0) Selection.objects=targets;
                        else ShowNotification(new GUIContent("对象已失效，请重新扫描"));
                    }
                if(GUILayout.Button("清除筛选")){filter="";level=0;GUI.FocusControl(null);}
                EditorGUILayout.EndHorizontal();
                foreach(var f in visible){
                    EditorGUILayout.LabelField(f.id+" · "+f.severity,EditorStyles.boldLabel);
                    EditorGUILayout.LabelField(f.message,EditorStyles.wordWrappedLabel);
                    if(f.instanceId!=0 && GUILayout.Button("定位 / "+f.path,EditorStyles.miniButton)){
                        var obj=FindingView.Resolve(scannedScene,f.instanceId);if(obj){Selection.activeObject=obj;EditorGUIUtility.PingObject(obj);}else ShowNotification(new GUIContent("请重新扫描"));}
                }
                if(report.findings.Count==0)EditorGUILayout.HelpBox("未发现已启用规则的问题。仍需客户端及头显实测。",MessageType.Info);
                else if(visible.Count==0)EditorGUILayout.HelpBox("当前筛选条件下没有匹配结果。",MessageType.Info);
            }EditorGUILayout.EndScrollView();
        }
        void ClearInventory()
        {
            hotspots = null;
            focus = null;
            hierarchyPath = null;
            branches = null;
            hierarchyPage = 0;
            resourceRows = null;
            page = 0;
        }

        void FocusBranch(HierarchyUsage.Node node)
        {
            focus = node;
            var path = new Stack<string>();
            for (var current = node; current != null; current = current.parent) path.Push(current.label);
            hierarchyPath = string.Join(" / ", path);
            branches = node.Ranked((HierarchyUsage.Metric)hierarchyMetric);
            hierarchyPage = 0;
        }

        void DrawHierarchy()
        {
            if (hotspots == null) return;
            showHierarchy = EditorGUILayout.Foldout(showHierarchy, "层级分析 / Hierarchy", true);
            if (!showHierarchy) return;
            var tree = hotspots.hierarchy;
            int next = EditorGUILayout.Popup("按指标排序", hierarchyMetric, HierarchyMetrics);
            if (next != hierarchyMetric || focus == null)
            {
                hierarchyMetric = next;
                FocusBranch(focus ?? tree.root);
            }
            var metric = (HierarchyUsage.Metric)hierarchyMetric;
            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(focus == tree.root))
            {
                if (GUILayout.Button("全场景")) FocusBranch(tree.root);
                if (GUILayout.Button("上一级")) FocusBranch(focus.parent);
            }
            if (GUILayout.Button("查看选中对象"))
            {
                var selected = tree.Find(Selection.activeGameObject);
                if (selected != null && selected.CanLocate(scannedScene)) FocusBranch(selected);
                else ShowNotification(new GUIContent("请选择本次扫描中的活动对象"));
            }
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.LabelField(hierarchyPath, EditorStyles.wordWrappedLabel);
            long total = focus.total[metric];
            EditorGUILayout.LabelField($"本层合计 {total:N0} · 对象自身 {focus.own[metric]:N0} · 子项 {branches.Count}",
                EditorStyles.wordWrappedLabel);
            if (branches.Count == 0) return;
            EditorGUILayout.LabelField("每项含全部后代，占比以本层合计为分母。编辑后请重新扫描。", EditorStyles.wordWrappedMiniLabel);
            int pages = (branches.Count + PageSize - 1) / PageSize;
            if (pages > 1)
            {
                EditorGUILayout.BeginHorizontal();
                using (new EditorGUI.DisabledScope(hierarchyPage == 0))
                    if (GUILayout.Button("上一页")) hierarchyPage--;
                GUILayout.Label($"{hierarchyPage + 1} / {pages}");
                using (new EditorGUI.DisabledScope(hierarchyPage + 1 == pages))
                    if (GUILayout.Button("下一页")) hierarchyPage++;
                EditorGUILayout.EndHorizontal();
            }
            HierarchyUsage.Node drill = null;
            int end = Math.Min(branches.Count, (hierarchyPage + 1) * PageSize);
            for (int i = hierarchyPage * PageSize; i < end; i++)
            {
                var child = branches[i];
                long amount = child.total[metric];
                float share = total == 0 ? 0 : (float)amount / total;
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUILayout.LabelField(child.label, EditorStyles.wordWrappedLabel);
                EditorGUILayout.BeginHorizontal();
                var rect = GUILayoutUtility.GetRect(60, 18, GUILayout.ExpandWidth(true));
                EditorGUI.ProgressBar(rect, share, total == 0 ? "0" : $"{amount:N0} · {share:P1}");
                using (new EditorGUI.DisabledScope(child.ChildCount == 0))
                    if (GUILayout.Button("展开", EditorStyles.miniButton, GUILayout.Width(48))) drill = child;
                if (GUILayout.Button("定位", EditorStyles.miniButton, GUILayout.Width(48)))
                {
                    if (child.CanLocate(scannedScene)) SelectAndPing(child.owner);
                    else ShowNotification(new GUIContent("对象已失效，请重新扫描"));
                }
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.EndVertical();
            }
            if (drill != null) FocusBranch(drill);
        }

        void DrawResourceUsage()
        {
            if (hotspots == null) return;
            showUsage = EditorGUILayout.Foldout(showUsage, "资源引用 / Resource usage", true);
            if (!showUsage) return;
            var usage = hotspots.usage;
            EditorGUI.BeginChangeCheck();
            resourceTab = GUILayout.Toolbar(resourceTab, ResourceTabs);
            resourceQuery = EditorGUILayout.TextField("资源名 / 路径", resourceQuery);
            sharedOnly = EditorGUILayout.ToggleLeft("仅显示多个对象共用的资源", sharedOnly);
            if (EditorGUI.EndChangeCheck() || resourceRows == null)
            {
                var source = resourceTab == 0 ? usage.meshes : resourceTab == 1 ? usage.materials : usage.textures;
                var query = resourceQuery.Trim();
                resourceRows = source.FindAll(row => row.Matches(query, sharedOnly));
                page = 0;
            }
            EditorGUILayout.LabelField("上次扫描的活动渲染器，按场景对象去重。编辑后请重新扫描。", EditorStyles.wordWrappedMiniLabel);
            if (resourceRows.Count == 0)
            {
                EditorGUILayout.LabelField("没有匹配的资源。", EditorStyles.miniLabel);
                return;
            }
            int pages = (resourceRows.Count + PageSize - 1) / PageSize;
            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(page == 0))
                if (GUILayout.Button("上一页")) page--;
            GUILayout.Label($"{page + 1} / {pages} 页 · {resourceRows.Count} 项");
            using (new EditorGUI.DisabledScope(page + 1 == pages))
                if (GUILayout.Button("下一页")) page++;
            EditorGUILayout.EndHorizontal();
            int end = Math.Min(resourceRows.Count, (page + 1) * PageSize);
            for (int i = page * PageSize; i < end; i++)
            {
                var row = resourceRows[i];
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                var total = resourceTab == 0 ? $" · 合计 {row.triangles:N0} 三角形" : "";
                EditorGUILayout.LabelField($"{i + 1}. {row.name} · {row.Count} 个对象{total}", EditorStyles.wordWrappedLabel);
                if (row.path != "") EditorGUILayout.LabelField(row.path, EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("选中资源", EditorStyles.miniButton))
                {
                    if (row.asset) SelectAndPing(row.asset);
                    else ShowNotification(new GUIContent("资源已失效，请重新扫描"));
                }
                if (GUILayout.Button("选中引用对象", EditorStyles.miniButton))
                {
                    var targets = row.Targets(scannedScene);
                    if (targets.Length > 0) Selection.objects = targets;
                    if (targets.Length != row.Count) ShowNotification(new GUIContent("部分引用已失效，请重新扫描"));
                }
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.EndVertical();
            }
        }

        void DrawHotspots()
        {
            if (hotspots == null) return;
            showHotspots = EditorGUILayout.Foldout(showHotspots, $"性能热点 / 每类前 {Hotspots.Limit} 项", true);
            if (!showHotspots) return;
            hotspotTab = GUILayout.Toolbar(hotspotTab, HotspotTabs);
            var rows = hotspotTab == 0 ? hotspots.meshes : hotspotTab == 1 ? hotspots.textures : hotspots.lights;
            string hint = hotspotTab == 0 ? "按渲染器实例的三角形数排序，含所有 LOD。百分比为场景统计占比。" :
                hotspotTab == 1 ? $"按最长边排序，贴图去重。预算 {report.settings.maxTextureEdge} px。定位首个引用对象。" :
                "优先检查有阴影的点光源，再看其他有阴影的灯。仅含实时及混合灯，未测量 GPU 耗时。";
            EditorGUILayout.LabelField(hint, EditorStyles.wordWrappedMiniLabel);
            if (rows.Count == 0) EditorGUILayout.LabelField("此类别没有符合条件的对象。", EditorStyles.miniLabel);
            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                string detail = row.detail;
                if (hotspotTab == 0)
                    detail = $"{row.rank:N0} 三角形 · {(double)row.rank / report.metrics.triangles:P1} · {detail}";
                if (hotspotTab == 1 && row.rank > report.settings.maxTextureEdge)
                    detail = "超预算 · " + detail;
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUILayout.LabelField($"{i + 1}. {detail}", EditorStyles.wordWrappedLabel);
                EditorGUILayout.LabelField(row.path, EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("定位对象", EditorStyles.miniButton))
                {
                    if (row.owner && row.owner.scene == scannedScene && scannedScene == SceneManager.GetActiveScene())
                        SelectAndPing(row.owner);
                    else ShowNotification(new GUIContent("对象已失效，请重新扫描"));
                }
                if (hotspotTab == 1 && GUILayout.Button("选中贴图", EditorStyles.miniButton))
                {
                    if (row.texture) SelectAndPing(row.texture);
                    else ShowNotification(new GUIContent("贴图已失效，请重新扫描"));
                }
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.EndVertical();
            }
        }

        static void SelectAndPing(UnityEngine.Object target)
        {
            Selection.activeObject = target;
            EditorGUIUtility.PingObject(target);
        }

        void DrawChanges()
        {
            if (changes == null)
            {
                EditorGUILayout.LabelField("使用相同设置再次扫描，可对比各规则的数量变化。", EditorStyles.wordWrappedMiniLabel);
                return;
            }
            if (changes.Count == 0)
            {
                EditorGUILayout.LabelField("与上次扫描相比，各规则数量不变。", EditorStyles.miniLabel);
                return;
            }
            showChanges = EditorGUILayout.Foldout(showChanges, $"与上次扫描相比 · {changes.Count} 条规则数量变化", true);
            if (!showChanges) return;
            foreach (var change in changes)
            {
                EditorGUILayout.BeginHorizontal();
                GUILayout.Label($"{change.Key}   {change.Value:+0;-0;0}");
                if (GUILayout.Button("查看当前结果", EditorStyles.miniButton, GUILayout.Width(110)))
                {
                    level = 0;
                    filter = change.Key;
                    GUI.FocusControl(null);
                }
                EditorGUILayout.EndHorizontal();
            }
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
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (string.IsNullOrEmpty(SceneManager.GetSceneAt(i).path))
                {
                    Debug.LogWarning("WorldCheck: 请先保存或关闭未命名场景，再打开示例。Save or close untitled scenes first.");
                    return;
                }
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

