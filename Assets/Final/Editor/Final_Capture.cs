using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.VFX;

// 메뉴 CG > 기말 스크린샷: 카메라 경로의 멈춤 자리마다 한 장씩, 별똥별이 지나가는 하늘, 위에서 본 전경을
// Assets/Final/Screenshots에 1920x1080 PNG로 저장하고, 전경 사진 위 요구 항목의 화면 위치를 items.json에 적음(발표자료 번호 표시용)
public static class Final_Capture
{
    const string ShotFolder = "Assets/Final/Screenshots";
    const int W = 1920, H = 1080;

    // -executeMethod용: 장면을 만들고 찍은 뒤 에디터를 닫음
    public static void BuildCaptureAndQuit()
    {
        try
        {
            Final_SceneBuilder.Build();
            Capture();
        }
        catch (System.Exception e)
        {
            Debug.LogException(e);
            EditorApplication.Exit(1);
            return;
        }
        EditorApplication.Exit(0);
    }

    public static void CaptureAndQuit()
    {
        try { Capture(); }
        catch (System.Exception e) { Debug.LogException(e); EditorApplication.Exit(1); return; }
        EditorApplication.Exit(0);
    }

    [MenuItem("CG/기말 스크린샷")]
    public static void Capture()
    {
        if (EditorSceneManager.GetActiveScene().path != Final_SceneBuilder.ScenePath)
            EditorSceneManager.OpenScene(Final_SceneBuilder.ScenePath);
        Directory.CreateDirectory(ShotFolder);

        Camera cam = Resources.FindObjectsOfTypeAll<Camera>().First(c => c.name == Final_SceneBuilder.TourCameraName && c.gameObject.scene.IsValid());
        Final_CameraTour tour = cam.GetComponent<Final_CameraTour>();

        // 멈춤 자리마다: 그 자리에 도착한 순간 + 머무는 시간의 절반
        float time = 0f;
        for (int i = 0; i < tour.stops.Length; i++)
        {
            tour.Apply(time + tour.stops[i].hold * 0.5f, true);
            if (tour.stops[i].label.Contains("하늘"))
                Meteors(1.0f);
            Render(cam, $"Final_Stop{i}_{Safe(tour.stops[i].label)}.png");
            DumpLabels(cam, $"Stop{i}");
            time += tour.stops[i].hold + tour.stops[i].travel;
        }

        // 위에서 비스듬히 본 전경 + 요구 항목 화면 위치
        GameObject overview = new GameObject("OverviewCam");
        Camera ov = overview.AddComponent<Camera>();
        ov.CopyFrom(cam);
        Transform props = GameObject.Find("Mid_Props").transform;
        overview.transform.position = props.position + new Vector3(-3.2f, 6.5f, -7.5f);
        overview.transform.LookAt(props.position + new Vector3(-0.6f, 0.4f, -0.6f));
        ov.fieldOfView = 50f;
        Render(ov, "Final_Overview.png");
        DumpLabels(ov, "Overview");
        var items = new List<string>();
        foreach (var kv in Final_SceneBuilder.Labels)
        {
            GameObject go = Find(kv.Key);
            if (go == null) continue;
            Renderer r = go.GetComponentInChildren<Renderer>();
            Vector3 p = r != null ? r.bounds.center : go.transform.position;
            Vector3 sp = ov.WorldToViewportPoint(p);
            items.Add($"  {{\"label\": \"{kv.Value}\", \"x\": {sp.x:F3}, \"y\": {1f - sp.y:F3}, \"visible\": {(sp.z > 0 && sp.x > 0 && sp.x < 1 && sp.y > 0 && sp.y < 1).ToString().ToLower()}}}");
        }
        File.WriteAllText(Path.Combine(ShotFolder, "items.json"), "[\n" + string.Join(",\n", items) + "\n]\n");
        Object.DestroyImmediate(overview);

        // 코드 메시 개수 값을 바꾼 두 모습 (보고서용): 4각과 8각, 함을 가까이서
        Final_StarChestMesh chest = Object.FindAnyObjectByType<Final_StarChestMesh>();
        if (chest != null)
        {
            GameObject cc = new GameObject("ChestCam");
            Camera c2 = cc.AddComponent<Camera>();
            c2.CopyFrom(cam);
            c2.fieldOfView = 35f;
            cc.transform.position = chest.transform.position + chest.transform.rotation * new Vector3(0.25f, 0.45f, -0.75f);
            cc.transform.LookAt(chest.transform.position + Vector3.up * 0.15f);
            int keep = chest.sides;
            foreach (int n in new[] { 4, 8, 12 })
            {
                chest.sides = n;
                chest.Build();
                Render(c2, $"Final_Chest_sides{n}.png");
                Debug.Log($"[Final] 함 sides={n}: 삼각형 {chest.TriangleCount}개");
            }
            chest.sides = keep;
            chest.Build();
            Object.DestroyImmediate(cc);
        }

        AssetDatabase.Refresh();
        Debug.Log("[Final] 스크린샷 저장 완료");
    }

    static void Meteors(float seconds)
    {
        foreach (VisualEffect v in Object.FindObjectsByType<VisualEffect>(FindObjectsSortMode.None))
        {
            v.Reinit();
            v.SendEvent("OnPlay");
            v.Simulate(1f / 60f, (uint)(seconds * 60f * 0.3f));
            Debug.Log($"[Final] {v.name} 입자 {v.aliveParticleCount}개");
        }
    }

    // FinalLabel 이름표가 이 카메라 화면 어디에 뜨는지 (OnGUI는 Render로 찍히지 않아 위치만 적어 둠, 미리보기용)
    static void DumpLabels(Camera cam, string name)
    {
        string dir = Path.Combine(Path.GetTempPath(), "Final_Labels");
        Directory.CreateDirectory(dir);
        var rows = new List<string>();
        foreach (FinalLabel l in Object.FindObjectsByType<FinalLabel>(FindObjectsSortMode.None))
        {
            var so = new SerializedObject(l);
            Vector3 w = l.transform.position + so.FindProperty("offset").vector3Value;
            Vector3 sp = cam.WorldToViewportPoint(w);
            if (sp.z <= 0f) continue;
            string text = so.FindProperty("label").stringValue.Replace("\"", "'");
            float top = 1f - sp.y;   // 그림 좌표는 위에서 아래로
            rows.Add($"  {{\"label\": \"{text}\", \"x\": {sp.x:F4}, \"y\": {top:F4}" + "}");
        }
        File.WriteAllText(Path.Combine(dir, name + ".json"), "[\n" + string.Join(",\n", rows) + "\n]\n");
    }

    static GameObject Find(string path)
    {
        string[] parts = path.Split('/');
        GameObject root = EditorSceneManager.GetActiveScene().GetRootGameObjects().FirstOrDefault(g => g.name == parts[0]);
        if (root == null) return GameObject.Find(parts.Last());
        Transform t = root.transform;
        for (int i = 1; i < parts.Length && t != null; i++) t = t.Find(parts[i]);
        return t != null ? t.gameObject : null;
    }

    static string Safe(string s) => new string(s.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());

    static void Render(Camera cam, string file)
    {
        RenderTexture rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
        cam.targetTexture = rt;
        for (int i = 0; i < 3; i++) cam.Render();
        RenderTexture.active = rt;
        Texture2D img = new Texture2D(W, H, TextureFormat.RGB24, false);
        img.ReadPixels(new Rect(0, 0, W, H), 0, 0);
        img.Apply();
        RenderTexture.active = null;
        cam.targetTexture = null;
        File.WriteAllBytes(Path.Combine(ShotFolder, file), img.EncodeToPNG());
        Object.DestroyImmediate(img);
        Object.DestroyImmediate(rt);
    }
}
