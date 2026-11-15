using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// 메뉴 CG > S17 장면 만들기: S16_Landscape를 S17_Landscape로 저장하고 텍스처 실습 물체(Quad, Sphere, 다이아몬드)를 놓음.
// 다시 실행해도 됨: S17_Texture 묶음은 새로 만듦.
public static class S17SceneBuilder
{
    const string Folder = "Assets/S17";
    const string S16ScenePath = "Assets/S16/S16_Landscape.unity";
    const string ScenePath = Folder + "/S17_Landscape.unity";
    const string GridTexturePath = Folder + "/Checker Texture 512x512 Texel Density Texture 1.png";
    const string GroupName = "S17_Texture";
    const string ScreenshotPath = Folder + "/S17_GameView.png";

    [MenuItem("CG/S17 장면 만들기")]
    public static void Build()
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogError("[S17] Play 모드를 끄고 실행하세요.");
            return;
        }

        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            if (scene.isDirty)
            {
                Debug.LogError("[S17] 지금 씬을 Ctrl+S로 저장한 뒤 다시 실행하세요.");
                return;
            }
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
                AssetDatabase.CopyAsset(S16ScenePath, ScenePath);
            scene = EditorSceneManager.OpenScene(ScenePath);
        }

        GameObject props = GameObject.Find("S14_Props");
        if (props == null)
        {
            Debug.LogError("[S17] 씬에 S14_Props가 없습니다.");
            return;
        }

        // S16 실습 물체는 이 씬에서 꺼 둠 (같은 자리에 S17 물체를 놓음)
        Transform s16 = props.transform.Find("S16_Shader");
        if (s16 != null)
            s16.gameObject.SetActive(false);

        BuildGroup(props.transform);

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[S17] 장면 구성 완료.");
    }

    // 배치 모드용: 장면 만들기 + Generate Lighting + Game view 스크린샷
    public static void BuildBakeAndCapture()
    {
        EditorSceneManager.OpenScene(S16ScenePath);
        Build();
        Lightmapping.Bake();
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
        Capture();
    }

    [MenuItem("CG/S17 스크린샷 찍기")]
    public static void Capture()
    {
        Transform cameraTransform = GameObject.Find(GroupName)?.transform.Find("S17_ShotCamera");
        if (cameraTransform == null)
        {
            Debug.LogError("[S17] S17_ShotCamera가 없습니다. 먼저 장면을 만드세요.");
            return;
        }

        // 배치 모드에서는 프레임이 돌지 않아 우리 메시의 Start가 아직 안 불렸을 수 있음
        foreach (MeshFilter filter in cameraTransform.parent.GetComponentsInChildren<MeshFilter>())
            if (filter.sharedMesh == null)
                filter.SendMessage("Start", SendMessageOptions.DontRequireReceiver);

        GameObject go = cameraTransform.gameObject;
        bool wasActive = go.activeSelf;
        go.SetActive(true);
        Camera cam = go.GetComponent<Camera>();

        const int width = 1920, height = 1080;
        RenderTexture rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
        cam.targetTexture = rt;
        cam.Render();

        RenderTexture.active = rt;
        Texture2D image = new Texture2D(width, height, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        image.Apply();
        RenderTexture.active = null;
        cam.targetTexture = null;
        go.SetActive(wasActive);

        File.WriteAllBytes(ScreenshotPath, image.EncodeToPNG());
        Object.DestroyImmediate(image);
        Object.DestroyImmediate(rt);
        AssetDatabase.ImportAsset(ScreenshotPath);
        Debug.Log($"[S17] 스크린샷 저장: {ScreenshotPath}");
    }

    static void BuildGroup(Transform props)
    {
        Transform old = props.Find(GroupName);
        if (old != null)
            Object.DestroyImmediate(old.gameObject);

        Transform group = new GameObject(GroupName).transform;
        group.SetParent(props, false);

        // 재질: 우리 셰이더 + Base Map에 격자 텍스처
        Material mat = TextureMaterial("Mat_S17_MyTexture", "CG/S17_MyTexture");

        // 테이블 앞 바닥에 왼쪽부터 Quad, Sphere, 우리 메시(다이아몬드)
        GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.name = "Quad_S17";
        Place(quad, group, new Vector3(-0.6f, 0.3f, -0.8f), Vector3.one * 0.5f, mat);

        GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        sphere.name = "Sphere_S17";
        Place(sphere, group, new Vector3(0f, 0.25f, -0.8f), Vector3.one * 0.5f, mat);

        GameObject diamond = new GameObject("Mesh_Diamond_S17");
        diamond.AddComponent<S04_CustomDiamondMesh>();
        Place(diamond, group, new Vector3(0.45f, 0.25f, -0.93f), Vector3.one * 0.25f, mat);
        diamond.transform.localRotation = Quaternion.Euler(0f, 20f, 0f);

        BuildShotCamera(group);
    }

    // 스크린샷용 카메라. 평소에는 꺼 둠
    static void BuildShotCamera(Transform group)
    {
        GameObject go = new GameObject("S17_ShotCamera");
        go.transform.SetParent(group, false);
        Camera cam = go.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.03f, 0.04f, 0.09f);
        cam.allowHDR = true;
        cam.fieldOfView = 40f;
        cam.nearClipPlane = 0.05f;
        cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;

        Vector3 target = group.TransformPoint(new Vector3(0f, 0.3f, -0.8f));
        go.transform.position = group.TransformPoint(new Vector3(0f, 0.6f, -2.6f));
        go.transform.LookAt(target);
        go.SetActive(false);
    }

    static Material TextureMaterial(string name, string shaderName)
    {
        string path = $"{Folder}/{name}.mat";
        Shader shader = Shader.Find(shaderName);
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.shader = shader;
        mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(GridTexturePath));
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static void Place(GameObject go, Transform parent, Vector3 position, Vector3 scale, Material mat)
    {
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        go.transform.localScale = scale;
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
    }
}
