using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Unity.Collections;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.Media;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// S25 과제 장면 만들기
//  CG > S25 그래프·재질 만들기 : S25GraphBuilder로 실드 그래프 3개 + 웅덩이 데칼 그래프, 재질, Decal_Puddle 프리팹
//  CG > S25 실드 장면 만들기   : S25_Shield 씬. 원래 실드 / 미션 A / 미션 B 세 개에 Trigger_OnClickPoint → Actor_SetImpactProperty
//  CG > S25 풍경 장면 만들기   : S23_Landscape를 S25_Landscape로 복사, Decal 렌더러 기능, Reflection Probe(Baked) 놓고 Bake,
//                               바닥에 Trigger_OnClickSurface(꺼 둠)/Trigger_OnDragSurface → DecalSpawner(Actor_SpawnDecal)
//  CG > S25 웅덩이 스크린샷    : Play 모드에서 바닥을 자동으로 클릭·드래그해 웅덩이를 찍고 낮은 각도 카메라로 저장
//  CG > S25 실드 영상 녹화     : Play 모드에서 실드를 자동 클릭하고 미션 A 재질 Opacity를 0까지 내리며
//                               Unity 창 전체(Game 뷰 + Inspector)를 mp4로 저장 (Assets 밖 Videos 폴더)
public static class S25SceneBuilder
{
    const string Folder = "Assets/S25";
    const string ShieldGraph = Folder + "/S25_SG_Shield.shadergraph";
    const string ShieldGraphA = Folder + "/S25_SG_Shield_MissionA.shadergraph";
    const string ShieldGraphB = Folder + "/S25_SG_Shield_MissionB.shadergraph";
    const string PuddleGraph = Folder + "/S25_SG_Puddle.shadergraph";
    const string ShieldMat = Folder + "/Mat_S25_Shield.mat";
    const string ShieldMatA = Folder + "/Mat_S25_Shield_MissionA.mat";
    const string ShieldMatB = Folder + "/Mat_S25_Shield_MissionB.mat";
    const string PuddleMat = Folder + "/Mat_S25_Puddle.mat";
    const string PuddlePrefab = Folder + "/Decal_Puddle.prefab";
    const string ShieldScene = Folder + "/S25_Shield.unity";
    const string ShieldVolume = Folder + "/S25_Shield_Volume.asset";
    const string SourceLandscape = "Assets/S23/S23_Landscape.unity";
    const string LandscapeScene = Folder + "/S25_Landscape.unity";
    const string RendererPath = "Assets/Settings/PC_Renderer.asset";
    const string PuddleShotPath = Folder + "/S25_Puddle_LowAngle.png";
    const string ProbeFailShotPath = Folder + "/S25_ProbeLimit.png";
    const string VideoPath = "Videos/S25_Shield.mp4";   // 영상은 Assets 밖에 둠

    const string PuddleCamName = "S25_ShotCamera_Puddle";
    const string ProbeFailCamName = "S25_ShotCamera_ProbeLimit";

    // 실드 세 개 (이름, 재질, x 위치)
    static readonly (string name, string mat, float x)[] Shields =
    {
        ("Shield_Original", ShieldMat, -3.2f),
        ("Shield_MissionA", ShieldMatA, 0f),
        ("Shield_MissionB", ShieldMatB, 3.2f),
    };
    const float ShieldY = 1.5f;
    const float ShieldSize = 2.6f;

    // 웅덩이 자리: 정자 앞 바닥 (S25_ShotCamera_Puddle이 낮게 내려다봄)
    static readonly Vector3 ProbeCenter = new Vector3(1.8f, 1.0f, -4.8f);

    // ───────────── 1) 그래프·재질 ─────────────
    [MenuItem("CG/S25 그래프·재질 만들기")]
    public static void BuildGraphs()
    {
        S25GraphBuilder.BuildShield(ShieldGraph, S25GraphBuilder.Shield.Original);
        S25GraphBuilder.BuildShield(ShieldGraphA, S25GraphBuilder.Shield.MissionA);
        S25GraphBuilder.BuildShield(ShieldGraphB, S25GraphBuilder.Shield.MissionB);
        S25GraphBuilder.BuildPuddle(PuddleGraph);

        MakeMaterial(ShieldMat, ShieldGraph);
        MakeMaterial(ShieldMatA, ShieldGraphA);
        MakeMaterial(ShieldMatB, ShieldGraphB);
        Material puddle = MakeMaterial(PuddleMat, PuddleGraph);

        // Decal_Puddle 프리팹: Decal Projector 하나 (크기는 Width·Height, 깊이 0.5, Pivot 0)
        GameObject go = new GameObject("Decal_Puddle");
        DecalProjector dp = go.AddComponent<DecalProjector>();
        dp.material = puddle;
        dp.size = new Vector3(1.5f, 1.5f, 0.5f);
        dp.pivot = Vector3.zero;
        dp.fadeFactor = 1f;
        PrefabUtility.SaveAsPrefabAsset(go, PuddlePrefab);
        Object.DestroyImmediate(go);

        AssetDatabase.SaveAssets();
        Debug.Log("[S25] 그래프·재질·프리팹 완료");
    }

    static Material MakeMaterial(string path, string graphPath)
    {
        Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(graphPath);
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(shader);
            AssetDatabase.CreateAsset(m, path);
        }
        else
        {
            m.shader = shader;
        }
        EditorUtility.SetDirty(m);
        return m;
    }

    // ───────────── 2) 실드 장면 ─────────────
    [MenuItem("CG/S25 실드 장면 만들기")]
    public static void BuildShieldScene()
    {
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

        Camera cam = Camera.main;
        cam.transform.position = new Vector3(0f, 2.1f, -8.2f);
        cam.transform.LookAt(new Vector3(0f, 1.35f, 0f));
        cam.fieldOfView = 45f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.035f, 0.04f, 0.075f);
        cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;

        Light sun = Object.FindFirstObjectByType<Light>();
        sun.intensity = 0.8f;
        sun.transform.rotation = Quaternion.Euler(40f, -30f, 0f);
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.18f, 0.2f, 0.28f);
        RenderSettings.skybox = null;

        Material floorMat = LitMaterial(Folder + "/Mat_S25_Floor.mat", new Color(0.12f, 0.13f, 0.16f), 0.35f);
        Material coreMat = LitMaterial(Folder + "/Mat_S25_Core.mat", new Color(0.95f, 0.6f, 0.25f), 0.5f);

        GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.name = "Floor";
        floor.transform.localScale = new Vector3(2f, 1f, 1.2f);
        floor.GetComponent<MeshRenderer>().sharedMaterial = floorMat;

        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        string[] labels = { "Original", "Mission A: edge at Opacity 0", "Mission B: ring fades" };

        for (int i = 0; i < Shields.Length; i++)
        {
            var (name, matPath, x) = Shields[i];

            // 실드 안에 보이는 물체 (투명한지 확인용)
            GameObject core = GameObject.CreatePrimitive(PrimitiveType.Cube);
            core.name = name + "_Core";
            core.transform.position = new Vector3(x, 0.6f, 0f);
            core.transform.rotation = Quaternion.Euler(0f, 35f, 0f);
            core.transform.localScale = Vector3.one * 1.2f;
            core.GetComponent<MeshRenderer>().sharedMaterial = coreMat;
            Object.DestroyImmediate(core.GetComponent<Collider>());

            // 실드 (기본 Sphere: Sphere Collider가 이미 있어 Raycast에 맞음)
            GameObject shield = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            shield.name = name;
            shield.transform.position = new Vector3(x, ShieldY, 0f);
            shield.transform.localScale = Vector3.one * ShieldSize;
            MeshRenderer mr = shield.GetComponent<MeshRenderer>();
            mr.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            mr.shadowCastingMode = ShadowCastingMode.Off;

            var trigger = shield.AddComponent<Trigger_OnClickPoint>();
            var actor = shield.AddComponent<Actor_SetImpactProperty>();
            actor.targetRenderer = mr;
            // On Click(Vector3) → Actor_SetImpactProperty.Actor_SetImpact (Dynamic Vector3)
            UnityEventTools.AddPersistentListener(trigger.OnClick, actor.Actor_SetImpact);

            // 이름표
            GameObject label = new GameObject(name + "_Label");
            label.transform.position = new Vector3(x, 0.02f, -1.75f);
            label.transform.rotation = Quaternion.Euler(60f, 0f, 0f);
            TextMesh tm = label.AddComponent<TextMesh>();
            tm.text = labels[i];
            tm.font = font;
            tm.fontSize = 64;
            tm.characterSize = 0.035f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = new Color(0.85f, 0.9f, 1f);
            label.GetComponent<MeshRenderer>().sharedMaterial = font.material;
        }

        // HDR 테두리·링이 번져 보이도록 Bloom
        VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ShieldVolume);
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, ShieldVolume);
            Bloom bloom = profile.Add<Bloom>(true);
            bloom.intensity.Override(0.9f);
            bloom.threshold.Override(0.95f);
            bloom.scatter.Override(0.6f);
            AssetDatabase.AddObjectToAsset(bloom, profile);
            EditorUtility.SetDirty(profile);
        }
        GameObject vol = new GameObject("Global Volume");
        Volume v = vol.AddComponent<Volume>();
        v.isGlobal = true;
        v.sharedProfile = profile;

        EditorSceneManager.SaveScene(scene, ShieldScene);
        AssetDatabase.SaveAssets();
        Debug.Log("[S25] 실드 장면 저장: " + ShieldScene);
    }

    static Material LitMaterial(string path, Color color, float smoothness)
    {
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(m, path);
        }
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Smoothness", smoothness);
        EditorUtility.SetDirty(m);
        return m;
    }

    // ───────────── 3) 풍경 장면: Reflection Probe + 데칼 웅덩이 ─────────────
    [MenuItem("CG/S25 풍경 장면 만들기")]
    public static void BuildLandscape()
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogError("[S25] Play 모드를 끄고 실행하세요.");
            return;
        }

        AddDecalRendererFeature();

        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(LandscapeScene) == null)
            AssetDatabase.CopyAsset(SourceLandscape, LandscapeScene);
        Scene scene = EditorSceneManager.OpenScene(LandscapeScene);

        // 다시 실행할 때 지난번 S25 물체를 지움
        foreach (string n in new[] { "S25", PuddleCamName, ProbeFailCamName })
        {
            GameObject old = GameObject.Find(n);
            if (old != null) Object.DestroyImmediate(old);
        }
        GameObject root = new GameObject("S25");

        // ── Reflection Probe (Baked, Box Projection, 512)
        GameObject probeGo = new GameObject("S25_ReflectionProbe");
        probeGo.transform.SetParent(root.transform);
        probeGo.transform.position = ProbeCenter;
        ReflectionProbe probe = probeGo.AddComponent<ReflectionProbe>();
        probe.mode = ReflectionProbeMode.Baked;
        probe.resolution = 512;
        probe.boxProjection = true;
        probe.size = new Vector3(16f, 12f, 20f);
        probe.center = new Vector3(-1.8f, 1.0f, 2.8f);   // 상자가 정자와 그 앞마당을 덮도록. 바닥(y=0)이 블렌드 경계에 걸리지 않게 아래로 2m 더 내림
        probe.blendDistance = 0.5f;
        // 밤 장면: 하늘 대신 카메라 배경색(어두운 남색)을 찍음
        Camera sceneCam = Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).FirstOrDefault(x => x.CompareTag("MainCamera"));
        if (sceneCam != null && sceneCam.clearFlags == CameraClearFlags.SolidColor)
        {
            probe.clearFlags = ReflectionProbeClearFlags.SolidColor;
            probe.backgroundColor = sceneCam.backgroundColor;
        }
        probe.importance = 2;
        probe.hdr = true;
        probe.intensity = 1f;

        // 반사될 물체: 장면의 메시 렌더러에 Reflection Probe Static 표시
        int marked = 0;
        foreach (MeshRenderer r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
        {
            if (r.GetComponent<TextMesh>() != null) continue;
            GameObject go = r.gameObject;
            StaticEditorFlags flags = GameObjectUtility.GetStaticEditorFlags(go);
            GameObjectUtility.SetStaticEditorFlags(go, flags | StaticEditorFlags.ReflectionProbeStatic);
            marked++;
        }
        Debug.Log($"[S25] Reflection Probe Static 표시: {marked}개");

        // ── 데칼 웅덩이: DecalSpawner(Actor_SpawnDecal) ← 바닥 Trigger
        GameObject spawnerGo = new GameObject("DecalSpawner");
        spawnerGo.transform.SetParent(root.transform);
        Actor_SpawnDecal spawner = spawnerGo.AddComponent<Actor_SpawnDecal>();
        spawner.decalPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PuddlePrefab);
        spawner.alignToPath = true;

        GameObject ground = GameObject.Find("Ground");
        foreach (var c in ground.GetComponents<Trigger_OnClickSurface>()) Object.DestroyImmediate(c);
        foreach (var c in ground.GetComponents<Trigger_OnDragSurface>()) Object.DestroyImmediate(c);

        // 클릭으로 찍기 (슬라이드: 드래그를 쓰면 이것은 끔)
        Trigger_OnClickSurface click = ground.AddComponent<Trigger_OnClickSurface>();
        UnityEventTools.AddPersistentListener(click.OnClick, spawner.SpawnAt);
        click.enabled = false;

        // 드래그로 물길 그리기 (누르는 순간 하나 찍히므로 클릭도 됨)
        Trigger_OnDragSurface drag = ground.AddComponent<Trigger_OnDragSurface>();
        drag.spacing = 0.35f;
        UnityEventTools.AddPersistentListener(drag.OnDrag, spawner.SpawnAt);
        UnityEventTools.AddPersistentListener(drag.OnDragEnd, spawner.EndPath);

        // ── 스크린샷용 카메라 (꺼 둠: Play 중 평소 카메라로 클릭·드래그)
        MakeShotCamera(PuddleCamName, new Vector3(2.2f, 0.28f, -10.6f), new Vector3(1.0f, 1.1f, -2.0f), 40f);
        MakeShotCamera(ProbeFailCamName, new Vector3(4.6f, 0.4f, -9.6f), new Vector3(2.2f, 0.7f, -3.0f), 34f);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        // ── Bake (Generate Lighting: 프로브 큐브맵을 S25_Landscape 폴더의 LightingData에 저장)
        bool ok = Lightmapping.Bake();
        Debug.Log($"[S25] Bake {(ok ? "완료" : "실패")}, 프로브 텍스처 = {(probe.bakedTexture != null ? probe.bakedTexture.name : "없음")}");
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
    }

    static Camera MakeShotCamera(string name, Vector3 pos, Vector3 lookAt, float fov)
    {
        GameObject go = new GameObject(name);
        go.transform.position = pos;
        go.transform.LookAt(lookAt);
        Camera c = go.AddComponent<Camera>();
        c.fieldOfView = fov;
        c.nearClipPlane = 0.05f;
        Camera main = Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).FirstOrDefault(x => x.CompareTag("MainCamera"));
        if (main != null)
        {
            c.clearFlags = main.clearFlags;
            c.backgroundColor = main.backgroundColor;
        }
        var data = c.GetUniversalAdditionalCameraData();
        data.renderPostProcessing = true;
        data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        go.SetActive(false);
        return c;
    }

    // PC_Renderer에 Decal 렌더러 기능 추가 (Technique: DBuffer). 이게 없으면 데칼이 보이지 않음
    static void AddDecalRendererFeature()
    {
        UniversalRendererData data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
        if (data.rendererFeatures.Any(f => f is DecalRendererFeature))
            return;

        DecalRendererFeature feature = ScriptableObject.CreateInstance<DecalRendererFeature>();
        feature.name = "Decal";
        object settings = typeof(DecalRendererFeature).GetField("m_Settings", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(feature);
        FieldInfo technique = settings.GetType().GetField("technique", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        technique.SetValue(settings, Enum.Parse(technique.FieldType, "DBuffer"));

        AssetDatabase.AddObjectToAsset(feature, data);
        data.rendererFeatures.Add(feature);
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out string _, out long localId);
        var map = (List<long>)typeof(ScriptableRendererData).GetField("m_RendererFeatureMap", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(data);
        map.Add(localId);
        data.SetDirty();
        EditorUtility.SetDirty(data);
        AssetDatabase.SaveAssets();
        Debug.Log("[S25] PC_Renderer에 Decal 기능 추가");
    }

    // ───────────── 배치 모드: 한 번에 만들고 정지 화면 확인 ─────────────
    public static void LandscapeBatch()
    {
        BuildGraphs();
        BuildLandscape();
        PreviewLandscapeBatch();
    }

    public static void BuildAllBatch()
    {
        BuildGraphs();
        BuildShieldScene();
        BuildLandscape();
        PreviewShieldBatch();
        PreviewLandscapeBatch();
    }

    // 배치 모드 확인용: 실드 장면을 링이 퍼진 상태로 한 장
    public static void PreviewShieldBatch()
    {
        EditorSceneManager.OpenScene(ShieldScene);
        Shader.SetGlobalFloat("_S25_Dummy", 0f);
        foreach (var (name, _, x) in Shields)
        {
            GameObject s = GameObject.Find(name);
            MeshRenderer mr = s.GetComponent<MeshRenderer>();
            var block = new MaterialPropertyBlock();
            block.SetVector("_ImpactPosition", new Vector3(x - 0.6f, ShieldY + 0.5f, -ShieldSize * 0.45f));
            // 에디터의 셰이더 Time은 에디터 시작 뒤 시간: 0.6초 전에 맞은 것으로
            block.SetFloat("_ImpactTime", Time.realtimeSinceStartup - 0.6f);
            mr.SetPropertyBlock(block);
        }
        Material a = AssetDatabase.LoadAssetAtPath<Material>(ShieldMatA);
        float keep = a.GetFloat("_Opacity");
        a.SetFloat("_Opacity", 0f);
        RenderCamera(Camera.main, Path.Combine(Path.GetTempPath(), "S25_ShieldPreview.png"), 1600, 900);
        a.SetFloat("_Opacity", keep);
    }

    // 배치 모드 확인용: 웅덩이를 몇 개 미리 놓고 두 카메라로 한 장씩 (씬은 저장하지 않음)
    public static void PreviewLandscapeBatch()
    {
        EditorSceneManager.OpenScene(LandscapeScene);
        Actor_SpawnDecal spawner = Object.FindFirstObjectByType<Actor_SpawnDecal>();
        foreach (Vector3 p in PuddlePoints())
            SpawnEditMode(spawner, p);
        foreach (string camName in new[] { PuddleCamName, ProbeFailCamName })
        {
            Camera c = FindSceneCamera(camName);
            c.gameObject.SetActive(true);
            RenderCamera(c, Path.Combine(Path.GetTempPath(), camName + ".png"), 1600, 900);
        }
    }

    static void SpawnEditMode(Actor_SpawnDecal spawner, Vector3 p)
    {
        GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(spawner.decalPrefab);
        go.transform.SetPositionAndRotation(p, Quaternion.Euler(90f, UnityEngine.Random.Range(0f, 360f), 0f));
    }

    // 웅덩이를 찍을 바닥 지점 (클릭 3번 + 드래그 물길 1줄)
    static Vector3[] PuddlePoints() => new[]
    {
        new Vector3(1.2f, 0f, -7.4f), new Vector3(2.7f, 0f, -8.1f), new Vector3(3.6f, 0f, -6.6f),
        new Vector3(-0.6f, 0f, -8.8f), new Vector3(2.0f, 0f, -9.3f),
    };

    static Camera FindSceneCamera(string name) =>
        Resources.FindObjectsOfTypeAll<Camera>().First(c => c.name == name && c.gameObject.scene.IsValid());

    static void RenderCamera(Camera cam, string path, int width, int height)
    {
        RenderTexture rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
        RenderTexture prev = cam.targetTexture;
        cam.targetTexture = rt;
        cam.Render();
        cam.Render();
        RenderTexture.active = rt;
        Texture2D image = new Texture2D(width, height, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        image.Apply();
        RenderTexture.active = null;
        cam.targetTexture = prev;
        File.WriteAllBytes(path, image.EncodeToPNG());
        Object.DestroyImmediate(image);
        Object.DestroyImmediate(rt);
        Debug.Log($"[S25] 저장: {path}");
    }

    // ───────────── 4) Play 모드 자동 진행 (스크린샷 / 영상) ─────────────
    const string ModeKey = "S25_PlayMode";
    static bool quitWhenDone;
    static double startTime;
    static Action<float> step;

    [MenuItem("CG/S25 웅덩이 스크린샷")]
    public static void CapturePuddles() => StartPlay(LandscapeScene, "puddle");

    [MenuItem("CG/S25 실드 영상 녹화")]
    public static void RecordShield() => StartPlay(ShieldScene, "video");

    public static void CapturePuddlesAndQuit() { quitWhenDone = true; SessionState.SetBool("S25_Quit", true); CapturePuddles(); }
    public static void RecordShieldAndQuit() { quitWhenDone = true; SessionState.SetBool("S25_Quit", true); RecordShield(); }

    static void StartPlay(string scenePath, string mode)
    {
        if (SceneManager.GetActiveScene().path != scenePath)
            EditorSceneManager.OpenScene(scenePath);
        SessionState.SetString(ModeKey, mode);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    static void HookPlayMode()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            string mode = SessionState.GetString(ModeKey, "");
            if (mode == "")
                return;
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                startTime = EditorApplication.timeSinceStartup;
                step = mode == "puddle" ? PuddleStep() : VideoStep();
                EditorApplication.update += Tick;
            }
            else if (state == PlayModeStateChange.EnteredEditMode)
            {
                SessionState.SetString(ModeKey, "");
                FinishVideo();
                AssetDatabase.Refresh();
                Debug.Log("[S25] Play 모드 작업 끝");
                if (SessionState.GetBool("S25_Quit", false))
                    EditorApplication.Exit(0);
            }
        };
    }

    static void Tick()
    {
        if (EditorApplication.isPaused)
            EditorApplication.isPaused = false;
        if (!EditorApplication.isPlaying)
        {
            EditorApplication.update -= Tick;
            return;
        }
        step?.Invoke((float)(EditorApplication.timeSinceStartup - startTime));
    }

    static void Stop()
    {
        EditorApplication.update -= Tick;
        step = null;
        EditorApplication.ExitPlaymode();
    }

    // 스크린샷용 카메라를 Camera.main으로 (Trigger가 Camera.main으로 광선을 쏨)
    static Camera UseShotCamera(string name)
    {
        Camera shot = FindSceneCamera(name);
        foreach (Camera c in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None))
            if (c != shot && c.CompareTag("MainCamera"))
            {
                c.tag = "Untagged";
                c.gameObject.SetActive(false);
            }
        shot.gameObject.SetActive(true);
        shot.tag = "MainCamera";
        return shot;
    }

    static Action<float> PuddleStep()
    {
        int stage = 0;
        Camera cam = null;
        return t =>
        {
            if (stage == 0 && t > 1.0f)
            {
                cam = UseShotCamera(PuddleCamName);
                Trigger_OnDragSurface drag = Object.FindFirstObjectByType<Trigger_OnDragSurface>();
                Vector3[] pts = PuddlePoints();
                // 클릭 3번
                for (int i = 0; i < 3; i++)
                {
                    drag.DragBegin(cam.WorldToScreenPoint(pts[i]));
                    drag.DragEnd();
                }
                // 드래그 한 줄 (물길)
                drag.DragBegin(cam.WorldToScreenPoint(pts[3]));
                for (int k = 1; k <= 20; k++)
                    drag.DragMove(cam.WorldToScreenPoint(Vector3.Lerp(pts[3], pts[4], k / 20f)));
                drag.DragEnd();
                Debug.Log($"[S25] 찍힌 웅덩이: {Object.FindObjectsByType<DecalProjector>(FindObjectsSortMode.None).Length}개");
                stage = 1;
            }
            else if (stage == 1 && t > 2.0f)
            {
                // Game 뷰 화면 그대로 저장
                ScreenCapture.CaptureScreenshot(PuddleShotPath, 2);
                stage = 2;
            }
            else if (stage == 2 && t > 3.5f)
            {
                UseShotCamera(ProbeFailCamName);
                stage = 3;
            }
            else if (stage == 3 && t > 4.5f)
            {
                ScreenCapture.CaptureScreenshot(ProbeFailShotPath, 2);
                stage = 4;
            }
            else if (stage == 4 && t > 6.0f)
            {
                stage = 5;
                Stop();
            }
        };
    }

    // ── 영상: Unity 창 전체를 읽어 mp4로 (Game 뷰 + Inspector가 함께 보이게)
    static MediaEncoder encoder;
    static Texture2D frameTex;
    static int framesWritten;
    const int VideoFps = 20;

    static Action<float> VideoStep()
    {
        Material orig = AssetDatabase.LoadAssetAtPath<Material>(ShieldMat);
        Material a = AssetDatabase.LoadAssetAtPath<Material>(ShieldMatA);
        Material b = AssetDatabase.LoadAssetAtPath<Material>(ShieldMatB);
        float aOpacity = a.GetFloat("_Opacity");
        var clicks = new (float t, int shield, Vector2 offset)[]
        {
            (2.0f, 0, new Vector2(-0.45f, 0.35f)), (4.2f, 0, new Vector2(0.4f, -0.1f)), (6.4f, 0, new Vector2(0.05f, -0.5f)),
            (15.5f, 1, new Vector2(-0.3f, 0.3f)),
            (19.5f, 2, new Vector2(0.4f, 0.35f)), (22.0f, 2, new Vector2(-0.45f, -0.05f)), (24.5f, 2, new Vector2(0.1f, -0.45f)),
        };
        int nextClick = 0;
        int stage = 0;
        const float End = 29f;

        return t =>
        {
            if (stage == 0)
            {
                Selection.activeObject = orig;
                StartVideo();
                stage = 1;
            }
            if (stage == 1 && t > 8.5f) { Selection.activeObject = a; stage = 2; }
            if (stage == 2 && t > 9.5f)
            {
                // 미션 A 재질 Opacity를 4초 동안 0까지 내림 (Inspector 슬라이더가 따라 움직임)
                float k = Mathf.Clamp01((t - 9.5f) / 4f);
                a.SetFloat("_Opacity", Mathf.Lerp(aOpacity, 0f, k));
                if (k >= 1f) stage = 3;
            }
            if (stage == 3 && t > 18.5f) { Selection.activeObject = b; stage = 4; }

            while (nextClick < clicks.Length && t >= clicks[nextClick].t)
            {
                var c = clicks[nextClick++];
                var (name, _, x) = Shields[c.shield];
                Trigger_OnClickPoint trig = GameObject.Find(name).GetComponent<Trigger_OnClickPoint>();
                Vector3 world = new Vector3(x + c.offset.x * ShieldSize * 0.5f, ShieldY + c.offset.y * ShieldSize * 0.5f, -ShieldSize * 0.3f);
                bool hit = trig.ClickAt(Camera.main.WorldToScreenPoint(world));
                Debug.Log($"[S25] 클릭 {name} hit={hit} t={t:F1}");
            }

            InternalEditorUtility.RepaintAllViews();
            WriteVideoFrames(t);

            if (t > End)
            {
                a.SetFloat("_Opacity", aOpacity);
                Stop();
            }
        };
    }

    static Rect captureRect;

    static void StartVideo()
    {
        Rect win = EditorGUIUtility.GetMainWindowPosition();
        float ppp = EditorGUIUtility.pixelsPerPoint;
        int w = Mathf.RoundToInt(win.width * ppp) & ~1;
        int h = Mathf.RoundToInt(win.height * ppp) & ~1;
        captureRect = new Rect(win.x * ppp, win.y * ppp, w, h);
        Directory.CreateDirectory(Path.GetDirectoryName(VideoPath));
        if (File.Exists(VideoPath)) File.Delete(VideoPath);
        var attrs = new VideoTrackAttributes
        {
            frameRate = new MediaRational(VideoFps),
            width = (uint)w,
            height = (uint)h,
            includeAlpha = false,
            bitRateMode = VideoBitrateMode.High,
        };
        encoder = new MediaEncoder(VideoPath, attrs);
        frameTex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        framesWritten = 0;
        Debug.Log($"[S25] 녹화 시작 {w}x{h} (창 {win}, ppp {ppp})");
    }

    static void WriteVideoFrames(float t)
    {
        if (encoder == null) return;
        int due = Mathf.FloorToInt(t * VideoFps);
        if (framesWritten >= due) return;
        Color[] px = InternalEditorUtility.ReadScreenPixel(new Vector2(captureRect.x, captureRect.y), (int)captureRect.width, (int)captureRect.height);
        frameTex.SetPixels(px);
        frameTex.Apply(false);
        // 화면 읽기가 느려 밀린 만큼은 같은 장면을 반복해 실제 시간과 맞춤
        while (framesWritten < due)
        {
            encoder.AddFrame(frameTex);
            framesWritten++;
        }
    }

    static void FinishVideo()
    {
        if (encoder == null) return;
        encoder.Dispose();
        encoder = null;
        Object.DestroyImmediate(frameTex);
        Debug.Log($"[S25] 영상 저장: {Path.GetFullPath(VideoPath)} ({framesWritten} 프레임)");
    }
}
