using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Recorder;
using UnityEditor.Recorder.Input;
using UnityEditor.SceneManagement;
using UnityEditor.VFX;
using UnityEditor.VFX.Block;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.VFX;
using Object = UnityEngine.Object;

// 메뉴 CG > S27 장면 만들기: S23_Landscape를 S27_Landscape로 복사하고
//  1) S27_Dust    : Simple Loop 템플릿에서 시작, 슬라이드 먼지 표(1/4~4/4) 그대로
//  2) S27_Firefly : S27_Dust를 복제해 반딧불 표(1/2, 2/2)의 값만 바꿈
//  3) 두 효과를 정자 바닥 가운데에 놓고, 정자 안을 보는 S27_ShotCamera를 둠
// 메뉴 CG > S27 영상 녹화: Play 모드에서 S27_ShotCamera로 Game 뷰를 12초 mp4로 녹화한 뒤 S27_Firefly 그래프 창을 엶
//
// 이 폴더의 어셈블리 이름(Unity.Testing.VisualEffectGraph.Editor)은 VFX Graph 패키지가
// internal 모델(VFXGraph, 블록, 슬롯)을 열어 주는 이름 중 하나. 그래프 창에서 손으로 하는 일을 코드로 하려고 씀.
public static class S27SceneBuilder
{
    const string Folder = "Assets/S27";
    const string SourceScenePath = "Assets/S23/S23_Landscape.unity";
    const string ScenePath = Folder + "/S27_Landscape.unity";
    const string TemplatePath = "Packages/com.unity.visualeffectgraph/Editor/Templates/02_Simple_Loop.vfx";
    const string DustPath = Folder + "/S27_Dust.vfx";
    const string FireflyPath = Folder + "/S27_Firefly.vfx";
    const string ShotCameraName = "S27_ShotCamera";
    const string VideoPath = Folder + "/S27_Dust_Firefly";   // 확장자(.mp4)는 Recorder가 붙임

    [MenuItem("CG/S27 장면 만들기")]
    public static void Build()
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogError("[S27] Play 모드를 끄고 실행하세요.");
            return;
        }

        BuildDust();
        BuildFirefly();

        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
                AssetDatabase.CopyAsset(SourceScenePath, ScenePath);
            scene = EditorSceneManager.OpenScene(ScenePath);
        }

        Vector3 floor = PavilionFloorCenter();
        Debug.Log($"[S27] 정자 바닥 가운데: {floor}");
        PlaceEffect("S27_Dust", DustPath, floor);
        PlaceEffect("S27_Firefly", FireflyPath, floor);
        PlaceShotCamera(floor);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("[S27] 장면 구성 완료.");
    }

    // ───────────── 먼지: 슬라이드 먼지 설정 (1/4)~(4/4) ─────────────
    static void BuildDust()
    {
        AssetDatabase.DeleteAsset(DustPath);
        AssetDatabase.CopyAsset(TemplatePath, DustPath);
        AssetDatabase.ImportAsset(DustPath, ImportAssetOptions.ForceUpdate);
        VFXGraph graph = Graph(DustPath);

        VFXBasicSpawner spawn = Context<VFXBasicSpawner>(graph);
        VFXBasicInitialize init = Context<VFXBasicInitialize>(graph);
        VFXBasicUpdate update = Context<VFXBasicUpdate>(graph);
        VFXContext output = graph.children.OfType<VFXContext>().First(c => c.contextType == VFXContextType.Output);

        // (1/4) Spawn, 공간, Capacity, Bounds
        SetSlot(Block<VFXSpawnerConstantRate>(spawn), "Rate", 20f);
        init.space = VFXSpace.Local;
        init.SetSettingValue("capacity", 300u);
        init.SetSettingValue("boundsMode", BoundsSettingMode.Manual);
        SetSlot(init, "bounds", new AABox { center = new Vector3(0f, 1.5f, 0f), size = new Vector3(3.5f, 4f, 3.5f) });

        // (2/4) 수명, 위치, 속도, 크기
        SetAttribute lifetime = init.children.OfType<SetAttribute>().First(b => b.attribute == "lifetime");
        lifetime.SetSettingValue("Random", RandomMode.Uniform);
        SetSlot(lifetime, "A", 8f);
        SetSlot(lifetime, "B", 12f);

        PositionShape position = Block<PositionShape>(init);
        position.SetSettingValue("shape", PositionShapeBase.Type.OrientedBox);
        position.SetSettingValue("positionMode", PositionBase.PositionMode.Volume);
        SetSlot(position, "Box", new OrientedBox { center = new Vector3(0f, 1.5f, 0f), angles = Vector3.zero, size = new Vector3(3f, 3f, 3f) });

        VelocityDirection velocity = Block<VelocityDirection>(init);
        velocity.SetSettingValue("speedMode", VelocityBase.SpeedMode.Random);
        SetSlot(velocity, "MinSpeed", 0f);
        SetSlot(velocity, "MaxSpeed", 0.02f);

        SetAttribute size = init.children.OfType<SetAttribute>().FirstOrDefault(b => b.attribute == "size");
        if (size == null)
        {
            size = ScriptableObject.CreateInstance<SetAttribute>();
            size.SetSettingValue("attribute", "size");
            init.AddChild(size);
        }
        size.SetSettingValue("Random", RandomMode.Uniform);
        SetSlot(size, "A", 0.001f);
        SetSlot(size, "B", 0.01f);

        // (3/4) Gravity 끔, Linear Drag 그대로, Turbulence 추가
        Block<Gravity>(update).activationSlot.value = false;   // 제목 왼쪽 체크 해제
        Turbulence turbulence = ScriptableObject.CreateInstance<Turbulence>();
        update.AddChild(turbulence);
        SetSlot(turbulence, "Intensity", 0.1f);
        SetSlot(turbulence, "frequency", 0.5f);
        SetSlot(turbulence, "Drag", 1f);

        // (4/4) Output: Blend Alpha·DefaultDot·Face Camera Plane 그대로, Size over Life 끔, 알파 0→80→0
        output.SetSettingValue("blendMode", VFXAbstractRenderedOutput.BlendMode.Alpha);
        output.children.OfType<AttributeFromCurve>().First(b => b.attribute == "size").activationSlot.value = false;
        AttributeFromCurve colorOverLife = output.children.OfType<AttributeFromCurve>().First(b => b.attribute == "color");
        SetSlot(colorOverLife, "Color", AlphaGradient(0f, 80f / 255f, 0f));

        Save(graph, DustPath);
    }

    // ───────────── 반딧불: 먼지를 복제해 값만 바꿈 ─────────────
    static void BuildFirefly()
    {
        AssetDatabase.DeleteAsset(FireflyPath);
        AssetDatabase.CopyAsset(DustPath, FireflyPath);
        AssetDatabase.ImportAsset(FireflyPath, ImportAssetOptions.ForceUpdate);
        VFXGraph graph = Graph(FireflyPath);

        VFXBasicSpawner spawn = Context<VFXBasicSpawner>(graph);
        VFXBasicInitialize init = Context<VFXBasicInitialize>(graph);
        VFXBasicUpdate update = Context<VFXBasicUpdate>(graph);
        VFXContext output = graph.children.OfType<VFXContext>().First(c => c.contextType == VFXContextType.Output);

        // (1/2)
        SetSlot(Block<VFXSpawnerConstantRate>(spawn), "Rate", 0.5f);
        init.SetSettingValue("capacity", 10u);

        SetAttribute lifetime = init.children.OfType<SetAttribute>().First(b => b.attribute == "lifetime");
        SetSlot(lifetime, "A", 4f);
        SetSlot(lifetime, "B", 6f);

        SetAttribute size = init.children.OfType<SetAttribute>().First(b => b.attribute == "size");
        SetSlot(size, "A", 0.03f);
        SetSlot(size, "B", 0.05f);

        // HDR 노랑-초록 (91, 191, 0), Intensity 4.7 = 선형 색 × 2^4.7
        SetAttribute color = ScriptableObject.CreateInstance<SetAttribute>();
        color.SetSettingValue("attribute", "color");
        init.AddChild(color);
        Color hdr = new Color(91f / 255f, 191f / 255f, 0f).linear * Mathf.Pow(2f, 4.7f);
        SetSlot(color, "_Color", new Vector3(hdr.r, hdr.g, hdr.b));

        Turbulence turbulence = Block<Turbulence>(update);
        SetSlot(turbulence, "Intensity", 0.6f);
        SetSlot(turbulence, "frequency", 0.4f);

        // (2/2) Additive, Multiply Color Over Life 그대로 두고 알파 봉우리 3개
        output.SetSettingValue("blendMode", VFXAbstractRenderedOutput.BlendMode.Additive);
        AttributeFromCurve colorOverLife = output.children.OfType<AttributeFromCurve>().First(b => b.attribute == "color");
        SetSlot(colorOverLife, "Color", AlphaGradient(0f, 1f, 0f, 1f, 0f, 1f, 0f));

        Save(graph, FireflyPath);
    }

    // 알파 키를 0~1 위치에 고르게, 색 키는 흰색
    static Gradient AlphaGradient(params float[] alphas)
    {
        Gradient g = new Gradient();
        GradientAlphaKey[] keys = new GradientAlphaKey[alphas.Length];
        for (int i = 0; i < alphas.Length; i++)
            keys[i] = new GradientAlphaKey(alphas[i], (float)i / (alphas.Length - 1));
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, keys);
        return g;
    }

    // ───────────── 장면 ─────────────
    static Vector3 PavilionFloorCenter()
    {
        GameObject pavilion = GameObject.Find("Pavilion");
        if (pavilion == null)
            return new Vector3(0f, 0.86f, 0f);
        Bounds b = new Bounds();
        bool first = true;
        foreach (Renderer r in pavilion.GetComponentsInChildren<Renderer>())
        {
            if (first) { b = r.bounds; first = false; }
            else b.Encapsulate(r.bounds);
        }
        Debug.Log($"[S27] Pavilion bounds: {b}");
        // 바닥 높이는 S23에서 잰 기둥 아래 높이(0.86)
        return new Vector3(b.center.x, 0.86f, b.center.z);
    }

    static void PlaceEffect(string name, string assetPath, Vector3 position)
    {
        GameObject old = GameObject.Find(name);
        if (old != null)
            Object.DestroyImmediate(old);
        GameObject go = new GameObject(name);
        go.transform.position = position;
        VisualEffect vfx = go.AddComponent<VisualEffect>();
        vfx.visualEffectAsset = AssetDatabase.LoadAssetAtPath<VisualEffectAsset>(assetPath);
    }

    static void PlaceShotCamera(Vector3 floor)
    {
        GameObject old = Resources.FindObjectsOfTypeAll<Camera>().FirstOrDefault(c => c.name == ShotCameraName && c.gameObject.scene.IsValid())?.gameObject;
        if (old != null)
            Object.DestroyImmediate(old);
        GameObject go = new GameObject(ShotCameraName);
        Camera cam = go.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.03f, 0.04f, 0.09f);
        cam.allowHDR = true;
        cam.fieldOfView = 50f;
        cam.nearClipPlane = 0.05f;
        cam.depth = 10f;   // 켜면 Player 카메라 대신 Game 뷰에 나옴
        cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
        go.transform.position = floor + new Vector3(-1.0f, 1.6f, -4.4f);   // 정자는 z로 긴 모양: 앞쪽 끝, 트인 왼쪽 통로에서 가운데를 봄
        go.transform.LookAt(floor + new Vector3(-0.2f, 1.3f, 0f));
        go.SetActive(false);
    }

    // ───────────── 영상 녹화 (Play 모드, Recorder) ─────────────
    const string RecordFlag = "S27_Record";

    [MenuItem("CG/S27 영상 녹화")]
    public static void Record()
    {
        if (SceneManager.GetActiveScene().path != ScenePath)
            EditorSceneManager.OpenScene(ScenePath);
        SessionState.SetBool(RecordFlag, true);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    static void HookPlayMode()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (!SessionState.GetBool(RecordFlag, false))
                return;
            if (state == PlayModeStateChange.EnteredPlayMode)
                StartRecording();
            else if (state == PlayModeStateChange.EnteredEditMode)
            {
                SessionState.SetBool(RecordFlag, false);
                Debug.Log($"[S27] 영상 저장: {VideoPath}.mp4");
                AssetDatabase.Refresh();
                OpenFireflyGraph();
            }
        };
    }

    static RecorderController controller;

    static void StartRecording()
    {
        Camera shot = Resources.FindObjectsOfTypeAll<Camera>().First(c => c.name == ShotCameraName && c.gameObject.scene.IsValid());
        shot.gameObject.SetActive(true);
        // Game 뷰 탭이 가려져 있어도 녹화되도록, Game 뷰에 나오는 카메라(MainCamera 태그)를 직접 녹화
        foreach (Camera c in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None))
            if (c != shot && c.CompareTag("MainCamera"))
                c.tag = "Untagged";
        shot.tag = "MainCamera";

        RecorderControllerSettings settings = ScriptableObject.CreateInstance<RecorderControllerSettings>();
        MovieRecorderSettings movie = ScriptableObject.CreateInstance<MovieRecorderSettings>();
        movie.name = "S27 Movie";
        movie.Enabled = true;
        movie.OutputFormat = MovieRecorderSettings.VideoRecorderOutputFormat.MP4;
        movie.ImageInputSettings = new CameraInputSettings { Source = ImageSource.MainCamera, OutputWidth = 1920, OutputHeight = 1080, RecordTransparency = false };
        movie.OutputFile = Path.GetFullPath(VideoPath);
        settings.AddRecorderSettings(movie);
        // 먼지는 8~12초 살아서 처음엔 비어 있음: 정자가 먼지로 찬 8초부터 12초 동안 녹화
        settings.SetRecordModeToTimeInterval(8f, 20f);
        settings.FrameRate = 30f;
        settings.CapFrameRate = true;

        controller = new RecorderController(settings);
        controller.PrepareRecording();
        controller.StartRecording();
        EditorApplication.update += WaitForRecording;
        Debug.Log("[S27] 녹화 시작");
    }

    static void WaitForRecording()
    {
        // 씬의 경고로 Console의 Error Pause가 Play를 멈추면 녹화가 진행되지 않음
        if (EditorApplication.isPaused)
            EditorApplication.isPaused = false;
        if (controller == null || controller.IsRecording() || Time.time < 20.5f)
            return;
        EditorApplication.update -= WaitForRecording;
        controller = null;
        EditorApplication.ExitPlaymode();
    }

    [MenuItem("CG/S27 반딧불 그래프 열기")]
    public static void OpenFireflyGraph()
    {
        AssetDatabase.OpenAsset(AssetDatabase.LoadAssetAtPath<VisualEffectAsset>(FireflyPath));
    }

    // 배치 모드 확인용: 효과를 15초 돌린 뒤 S27_ShotCamera로 한 장 찍음
    public static void Preview()
    {
        EditorSceneManager.OpenScene(ScenePath);
        foreach (VisualEffect v in Object.FindObjectsByType<VisualEffect>(FindObjectsSortMode.None))
        {
            v.Reinit();
            v.Simulate(1f / 30f, 450);
        }
        Camera cam = Resources.FindObjectsOfTypeAll<Camera>().First(c => c.name == ShotCameraName && c.gameObject.scene.IsValid());
        cam.gameObject.SetActive(true);
        RenderTexture rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
        cam.targetTexture = rt;
        for (int i = 0; i < 3; i++)
            cam.Render();
        foreach (VisualEffect v in Object.FindObjectsByType<VisualEffect>(FindObjectsSortMode.None))
            Debug.Log($"[S27] {v.name} alive={v.aliveParticleCount} culled={v.culled} pos={v.transform.position}");
        RenderTexture.active = rt;
        Texture2D img = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        img.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
        RenderTexture.active = null;
        cam.targetTexture = null;
        File.WriteAllBytes(Path.Combine(Path.GetTempPath(), "S27_Preview.png"), img.EncodeToPNG());
        Debug.Log("[S27] 미리보기 저장");
    }

    // ───────────── 그래프 도우미 ─────────────
    static VFXGraph Graph(string path)
    {
        VisualEffectResource resource = VisualEffectResource.GetResourceAtPath(path);
        return resource.GetOrCreateGraph();
    }

    static T Context<T>(VFXGraph graph) where T : VFXContext => graph.children.OfType<T>().First();

    static T Block<T>(VFXContext context) where T : VFXBlock => context.children.OfType<T>().First();

    static void SetSlot(IVFXSlotContainer model, string name, object value)
    {
        VFXSlot slot = model.inputSlots.FirstOrDefault(s => string.Equals(s.property.name, name, StringComparison.OrdinalIgnoreCase));
        if (slot == null)
            throw new Exception($"[S27] {((VFXModel)model).name}에 {name} 칸이 없음: {string.Join(", ", model.inputSlots.Select(s => s.property.name))}");
        slot.value = value;
    }

    static void Save(VFXGraph graph, string path)
    {
        // 그래프 창에서 Initialize와 Output이 한 화면에 보이도록 Output을 Initialize 오른쪽으로 옮김
        VFXContext initCtx = Context<VFXBasicInitialize>(graph);
        VFXContext outCtx = graph.children.OfType<VFXContext>().First(c => c.contextType == VFXContextType.Output);
        outCtx.position = initCtx.position + new Vector2(480f, 0f);
        graph.SetExpressionGraphDirty();
        graph.GetResource().WriteAssetWithSubAssets();
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        Dump(graph, path);
    }

    static void Dump(VFXGraph graph, string path)
    {
        System.Text.StringBuilder sb = new System.Text.StringBuilder($"[S27] {path}\n");
        foreach (VFXContext c in graph.children.OfType<VFXContext>())
        {
            sb.AppendLine($"  {c.GetType().Name} space={c.space}");
            foreach (VFXSlot s in c.inputSlots)
                sb.AppendLine($"     · {s.property.name} = {s.value}");
            foreach (VFXBlock b in c.children.OfType<VFXBlock>())
            {
                sb.AppendLine($"    {(b.enabled ? "[x]" : "[ ]")} {b.name}");
                foreach (VFXSlot s in b.inputSlots)
                    sb.AppendLine($"       · {s.property.name} = {s.value}");
            }
        }
        Debug.Log(sb.ToString());
    }
}
