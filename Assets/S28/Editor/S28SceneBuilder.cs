using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Recorder;
using UnityEditor.Recorder.Input;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using UnityEngine.VFX;
using Object = UnityEngine.Object;

// 메뉴 CG > S28 장면 만들기: S27_Landscape를 S28_Landscape로 복사하고
//  1) Global Volume의 Profile을 새 S28_Profile로 (Bloom, Tonemapping, Color Adjustments, Vignette, 더 많은 효과 6개)
//  2) 정자를 감싸는 Pavilion Volume(Box, Local)과 S28_Local_Profile (따뜻한 Color Filter, Post Exposure)
// 메뉴 CG > S28 영상 녹화: Play 모드에서 Main Camera로 12초 mp4
//  0~3.5초 Post Processing 끔 → 켬, 6.5초부터 정자 안으로 걸어 들어감
// 메뉴 CG > S28 Inspector 캡처: Global Volume, Pavilion Volume의 Inspector를 여러 장 PNG로
public static class S28SceneBuilder
{
    const string Folder = "Assets/S28";
    const string SourceScenePath = "Assets/S27/S27_Landscape.unity";
    const string ScenePath = Folder + "/S28_Landscape.unity";
    const string ProfilePath = Folder + "/S28_Profile.asset";
    const string LocalProfilePath = Folder + "/S28_Local_Profile.asset";
    const string VideoPath = Folder + "/S28_PostProcessing";   // 확장자(.mp4)는 Recorder가 붙임
    const string PavilionVolumeName = "Pavilion Volume";

    // 정자 바닥 높이(S23에서 잰 값)
    const float FloorY = 0.86f;

    [MenuItem("CG/S28 장면 만들기")]
    public static void Build()
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogError("[S28] Play 모드를 끄고 실행하세요.");
            return;
        }

        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
                AssetDatabase.CopyAsset(SourceScenePath, ScenePath);
            scene = EditorSceneManager.OpenScene(ScenePath);
        }

        VolumeProfile global = BuildGlobalProfile();
        VolumeProfile local = BuildLocalProfile();

        // Global Volume: 새 Profile, 컴포넌트 켬, Weight 1
        Volume globalVolume = Object.FindObjectsByType<Volume>(FindObjectsInactive.Include, FindObjectsSortMode.None).First(v => v.isGlobal);
        globalVolume.enabled = true;
        globalVolume.weight = 1f;
        globalVolume.priority = 0f;
        globalVolume.sharedProfile = global;

        // Pavilion Volume: Hierarchy > Volume > Box Volume 과 같은 구성 (Volume + BoxCollider)
        GameObject old = GameObject.Find(PavilionVolumeName);
        if (old != null)
            Object.DestroyImmediate(old);
        Bounds pav = PavilionBounds();
        GameObject go = new GameObject(PavilionVolumeName);
        go.transform.position = pav.center;
        BoxCollider box = go.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = pav.size;
        Volume volume = go.AddComponent<Volume>();
        volume.isGlobal = false;
        volume.blendDistance = 3f;
        volume.priority = 1f;
        volume.sharedProfile = local;
        Debug.Log($"[S28] Pavilion Volume 상자: center={pav.center} size={pav.size}");

        // Main Camera: Post Processing 켬, HDR은 URP Asset 따름
        Camera main = MainCamera();
        UniversalAdditionalCameraData data = main.GetUniversalAdditionalCameraData();
        data.renderPostProcessing = true;
        main.allowHDR = true;

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("[S28] 장면 구성 완료.");
    }

    // ───────────── S28_Profile: 장면 전체 ─────────────
    static VolumeProfile BuildGlobalProfile()
    {
        VolumeProfile p = NewProfile(ProfilePath);

        // Bloom: Threshold 1, Intensity 1 (Scatter 0.7, Tint 흰색은 그대로)
        Bloom bloom = Add<Bloom>(p);
        bloom.threshold.Override(1f);
        bloom.intensity.Override(1f);

        // Tonemapping: ACES
        Tonemapping tone = Add<Tonemapping>(p);
        tone.mode.Override(TonemappingMode.ACES);

        // Color Adjustments: Contrast 15, Color Filter (200, 220, 255), Saturation -15
        ColorAdjustments color = Add<ColorAdjustments>(p);
        color.contrast.Override(15f);
        color.colorFilter.Override(Rgb(200, 220, 255));
        color.saturation.Override(-15f);
        // 장면이 너무 어두우면 Post Exposure 0.5 (슬라이드 23). ACES와 Contrast로 이 장면은 0.5로도 어두워 1로 올림
        color.postExposure.Override(1f);

        // Vignette: Intensity 0.35, Smoothness 0.4 (Color 검정, Center (0.5, 0.5), Rounded 끔은 그대로)
        Vignette vignette = Add<Vignette>(p);
        vignette.intensity.Override(0.35f);
        vignette.smoothness.Override(0.4f);

        // ── 더 많은 효과 ──
        DepthOfField dof = Add<DepthOfField>(p);
        dof.mode.Override(DepthOfFieldMode.Gaussian);
        dof.gaussianStart.Override(8f);
        dof.gaussianEnd.Override(20f);
        dof.gaussianMaxRadius.Override(1f);

        WhiteBalance wb = Add<WhiteBalance>(p);
        wb.temperature.Override(-20f);

        SplitToning split = Add<SplitToning>(p);
        split.shadows.Override(Rgb(70, 110, 160));
        split.highlights.Override(Rgb(255, 170, 90));

        FilmGrain grain = Add<FilmGrain>(p);
        grain.type.Override(FilmGrainLookup.Medium1);
        grain.intensity.Override(0.3f);

        ChromaticAberration ca = Add<ChromaticAberration>(p);
        ca.intensity.Override(0.2f);

        MotionBlur blur = Add<MotionBlur>(p);
        blur.intensity.Override(0.4f);

        Finish(p);
        return p;
    }

    // ───────────── S28_Local_Profile: 정자 안 ─────────────
    static VolumeProfile BuildLocalProfile()
    {
        VolumeProfile p = NewProfile(LocalProfilePath);
        ColorAdjustments color = Add<ColorAdjustments>(p);
        color.colorFilter.Override(Rgb(255, 210, 170));
        color.postExposure.Override(0.3f);
        Finish(p);
        return p;
    }

    static Color Rgb(int r, int g, int b) => new Color(r / 255f, g / 255f, b / 255f, 1f);

    static VolumeProfile NewProfile(string path)
    {
        // 다시 만들 때 GUID가 바뀌지 않도록 있던 에셋의 Override만 지움
        VolumeProfile p = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
        if (p == null)
        {
            p = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(p, path);
        }
        foreach (VolumeComponent c in p.components.ToList())
        {
            p.components.Remove(c);
            Object.DestroyImmediate(c, true);
        }
        return p;
    }

    static T Add<T>(VolumeProfile p) where T : VolumeComponent
    {
        T c = p.Add<T>(false);
        c.name = typeof(T).Name;
        c.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
        AssetDatabase.AddObjectToAsset(c, p);
        return c;
    }

    static void Finish(VolumeProfile p)
    {
        p.isDirty = true;
        EditorUtility.SetDirty(p);
        foreach (VolumeComponent c in p.components)
            EditorUtility.SetDirty(c);
        AssetDatabase.SaveAssets();
    }

    // ───────────── 장면 도우미 ─────────────
    static Bounds PavilionBounds()
    {
        GameObject pavilion = GameObject.Find("Pavilion");
        Bounds b = new Bounds(new Vector3(0f, 2f, 0f), new Vector3(4f, 4f, 9f));
        if (pavilion == null)
            return b;
        bool first = true;
        foreach (Renderer r in pavilion.GetComponentsInChildren<Renderer>())
        {
            if (first) { b = r.bounds; first = false; }
            else b.Encapsulate(r.bounds);
        }
        // 땅 아래는 필요 없음: 바닥부터 지붕까지
        float bottom = FloorY - 0.9f;
        b.SetMinMax(new Vector3(b.min.x, bottom, b.min.z), b.max);
        return b;
    }

    static Camera MainCamera() =>
        Resources.FindObjectsOfTypeAll<Camera>().First(c => c.name == "Main Camera" && c.gameObject.scene.IsValid());

    // ───────────── 카메라 길: 정자 밖(푸른 밤) → 정자 안(따뜻한 등불) ─────────────
    public const float ClipLength = 12f;
    const float PostOnAt = 3.5f;     // 이 시각부터 Post Processing 켬
    const float WalkStart = 6.5f;    // 이 시각부터 정자 안으로 걸어감
    const float WalkEnd = 10.5f;

    static Vector3 startPos, endPos, startLook, endLook;

    static void SetupPath()
    {
        Bounds b = PavilionBounds();
        Vector3 c = b.center;
        // 정자는 z로 긴 모양, 앞(-z) 끝의 트인 통로로 들어감. 상자 밖 Blend Distance(3m)보다 더 떨어진 곳에서 시작
        startPos = new Vector3(c.x - 1.0f, 1.7f, b.min.z - 3.9f);
        endPos = new Vector3(c.x - 0.5f, FloorY + 1.45f, c.z - 3.4f);
        startLook = new Vector3(c.x - 0.2f, 1.6f, c.z);
        endLook = new Vector3(c.x - 0.1f, FloorY + 1.2f, c.z + 1.5f);
    }

    static void Pose(Camera cam, float t)
    {
        float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(WalkStart, WalkEnd, t));
        // 밖에 서 있는 동안에도 조금씩 다가감
        float drift = Mathf.Clamp01(t / WalkStart) * 0.5f;
        Vector3 pos = Vector3.Lerp(startPos + Vector3.forward * drift, endPos, k);
        Vector3 look = Vector3.Lerp(startLook, endLook, k);
        cam.transform.position = pos;
        cam.transform.rotation = Quaternion.LookRotation(look - pos, Vector3.up);
        cam.GetUniversalAdditionalCameraData().renderPostProcessing = t >= PostOnAt;
    }

    // ───────────── 영상 녹화 (Play 모드, Recorder) ─────────────
    const string RecordFlag = "S28_Record";
    const string ChainFlag = "S28_Chain";   // 녹화 뒤 캡처하고 종료 (명령줄 실행용)
    const float Warmup = 8f;                 // 먼지와 반딧불이 정자를 채울 때까지 기다림

    [MenuItem("CG/S28 영상 녹화")]
    public static void Record()
    {
        if (SceneManager.GetActiveScene().path != ScenePath)
            EditorSceneManager.OpenScene(ScenePath);
        SessionState.SetBool(RecordFlag, true);
        EditorApplication.EnterPlaymode();
    }

    // 명령줄: 장면 만들기 → 녹화 → Inspector 캡처 → 종료
    public static void BuildRecordCaptureAndQuit()
    {
        Build();
        SessionState.SetBool(ChainFlag, true);
        Record();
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
                Debug.Log($"[S28] 영상 저장: {VideoPath}.mp4");
                AssetDatabase.Refresh();
                if (SessionState.GetBool(ChainFlag, false))
                {
                    SessionState.SetBool(ChainFlag, false);
                    quitAfterCapture = true;
                    EditorApplication.delayCall += CaptureInspector;
                }
            }
        };
    }

    static RecorderController controller;
    static Camera recordCam;

    static void StartRecording()
    {
        recordCam = MainCamera();
        // 걷기 스크립트를 끄고 카메라를 길을 따라 움직임
        foreach (MonoBehaviour mb in recordCam.GetComponentsInParent<MonoBehaviour>())
            if (mb.GetType().Name == "SceneWalker")
                mb.enabled = false;
        CharacterController cc = recordCam.GetComponentInParent<CharacterController>();
        if (cc != null)
            cc.enabled = false;
        SetupPath();
        RenderPipelineManager.beginContextRendering += DrivePose;

        RecorderControllerSettings settings = ScriptableObject.CreateInstance<RecorderControllerSettings>();
        MovieRecorderSettings movie = ScriptableObject.CreateInstance<MovieRecorderSettings>();
        movie.name = "S28 Movie";
        movie.Enabled = true;
        movie.OutputFormat = MovieRecorderSettings.VideoRecorderOutputFormat.MP4;
        // MainCamera 입력은 후처리 전 이미지를 잡아서, 후처리가 끝난 Game 뷰를 그대로 녹화
        movie.ImageInputSettings = new GameViewInputSettings { OutputWidth = 1920, OutputHeight = 1080 };
        movie.OutputFile = Path.GetFullPath(VideoPath);
        settings.AddRecorderSettings(movie);
        settings.SetRecordModeToTimeInterval(Warmup, Warmup + ClipLength);
        settings.FrameRate = 30f;
        settings.CapFrameRate = true;

        controller = new RecorderController(settings);
        controller.PrepareRecording();
        controller.StartRecording();
        EditorApplication.update += WaitForRecording;
        Debug.Log("[S28] 녹화 시작");
    }

    static void DrivePose(ScriptableRenderContext ctx, List<Camera> cams)
    {
        if (recordCam == null)
            return;
        bool before = recordCam.GetUniversalAdditionalCameraData().renderPostProcessing;
        Pose(recordCam, Time.time - Warmup);
        if (before != recordCam.GetUniversalAdditionalCameraData().renderPostProcessing)
            Debug.Log($"[S28] t={Time.time - Warmup:0.00} Post Processing {(before ? "끔" : "켬")}");
    }

    static void WaitForRecording()
    {
        if (EditorApplication.isPaused)
            EditorApplication.isPaused = false;
        if (controller == null || controller.IsRecording() || Time.time < Warmup + ClipLength + 0.5f)
            return;
        EditorApplication.update -= WaitForRecording;
        RenderPipelineManager.beginContextRendering -= DrivePose;
        controller = null;
        recordCam = null;
        EditorApplication.ExitPlaymode();
    }

    // ───────────── Inspector 캡처 ─────────────
    static bool quitAfterCapture;
    static readonly Queue<(string target, string prefix)> captureQueue = new Queue<(string, string)>();
    static double waitUntil;
    static EditorWindow inspector;
    static ScrollView scroll;
    static string currentPrefix;
    static int page;

    [MenuItem("CG/S28 Inspector 캡처")]
    public static void CaptureInspector()
    {
        if (SceneManager.GetActiveScene().path != ScenePath)
            EditorSceneManager.OpenScene(ScenePath);
        captureQueue.Clear();
        captureQueue.Enqueue(("Global Volume", "S28_Inspector_Profile"));
        captureQueue.Enqueue((PavilionVolumeName, "S28_Inspector_Local_Profile"));

        System.Type inspType = typeof(Editor).Assembly.GetType("UnityEditor.InspectorWindow");
        // 떠 있는 Inspector 창을 크게 하나 더 엶 (화면 1536x864 point 기준)
        inspector = (EditorWindow)ScriptableObject.CreateInstance(inspType);
        inspector.Show();
        inspector.position = new Rect(80f, 40f, 560f, 780f);
        inspector.Focus();
        NextTarget();
        EditorApplication.update -= CaptureUpdate;
        EditorApplication.update += CaptureUpdate;
    }

    static void NextTarget()
    {
        (string target, string prefix) = captureQueue.Dequeue();
        Selection.activeGameObject = GameObject.Find(target);
        currentPrefix = prefix;
        page = 0;
        scroll = null;
        waitUntil = EditorApplication.timeSinceStartup + 2.0;
    }

    static void CaptureUpdate()
    {
        inspector.Repaint();
        if (EditorApplication.timeSinceStartup < waitUntil)
            return;

        scroll ??= inspector.rootVisualElement.Q<ScrollView>();
        Rect r = inspector.position;
        int w = Mathf.RoundToInt(r.width), h = Mathf.RoundToInt(r.height);
        Color[] px = InternalEditorUtility.ReadScreenPixel(new Vector2(r.x, r.y), w, h);
        Texture2D img = new Texture2D(w, h, TextureFormat.RGB24, false);
        img.SetPixels(px);
        img.Apply();
        string path = $"{Folder}/{currentPrefix}_{page + 1}.png";
        File.WriteAllBytes(path, img.EncodeToPNG());
        Object.DestroyImmediate(img);
        Debug.Log($"[S28] Inspector 저장: {path} ({w}x{h})");

        // 다음 쪽: 보이는 높이의 90%만큼 내림. 끝까지 봤으면 다음 대상
        float viewH = scroll.contentViewport.layout.height;
        float maxY = Mathf.Max(0f, scroll.contentContainer.layout.height - viewH);
        if (scroll.scrollOffset.y < maxY - 1f && page < 8)
        {
            scroll.scrollOffset = new Vector2(0f, Mathf.Min(maxY, scroll.scrollOffset.y + viewH * 0.9f));
            page++;
            waitUntil = EditorApplication.timeSinceStartup + 0.8;
            return;
        }
        if (captureQueue.Count > 0)
        {
            scroll.scrollOffset = Vector2.zero;
            NextTarget();
            return;
        }

        EditorApplication.update -= CaptureUpdate;
        inspector.Close();
        AssetDatabase.Refresh();
        Debug.Log("[S28] Inspector 캡처 완료.");
        if (quitAfterCapture)
            EditorApplication.Exit(0);
    }

    // ───────────── 배치 모드 확인용: 길 위 몇 시각을 한 장씩 ─────────────
    public static void Preview()
    {
        Build();
        foreach (VisualEffect v in Object.FindObjectsByType<VisualEffect>(FindObjectsSortMode.None))
        {
            v.Reinit();
            v.Simulate(1f / 30f, 300);
        }
        Camera cam = MainCamera();
        foreach (MonoBehaviour mb in cam.GetComponentsInParent<MonoBehaviour>())
            if (mb.GetType().Name == "SceneWalker")
                mb.enabled = false;
        SetupPath();
        string dir = Path.Combine(Path.GetTempPath(), "S28_Preview");
        Directory.CreateDirectory(dir);
        foreach (float t in new[] { 1f, 5f, 8.5f, 11.5f })
        {
            Pose(cam, t);
            RenderTexture rt = new RenderTexture(960, 540, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            for (int i = 0; i < 3; i++)
                cam.Render();
            RenderTexture.active = rt;
            Texture2D img = new Texture2D(960, 540, TextureFormat.RGB24, false);
            img.ReadPixels(new Rect(0, 0, 960, 540), 0, 0);
            RenderTexture.active = null;
            cam.targetTexture = null;
            File.WriteAllBytes(Path.Combine(dir, $"t{t:0.0}.png"), img.EncodeToPNG());
            Debug.Log($"[S28] 미리보기 t={t} pos={cam.transform.position}");
        }
    }
}
