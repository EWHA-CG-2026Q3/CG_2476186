using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Recorder;
using UnityEditor.Recorder.Input;
using UnityEditor.SceneManagement;
using UnityEngine;

// 메뉴 CG > 기말 영상 녹화: 2분 장면 영상(1920x1080, 30fps, mp4)을 Recorder로 찍음
//   0 ~ 약 29초 (확인 구간): 이름표를 켜고 카메라 경로를 2배 빠르기로 한 바퀴 → 채점 대상을 하나씩 이름표와 함께 보여 줌
//   그 뒤 ~ 120초: 이름표를 끄고 처음부터 0.75배 빠르기로 천천히 한 바퀴, 마지막 전경에서 멈춤
// 이름표(OnGUI)까지 찍히도록 Game 뷰를 녹화함. 파일: 프로젝트 폴더의 Final_Presentation/
public static class Final_VideoRecorder
{
    const string ScenePath = "Assets/Final/Final_StarWitchPavilion.unity";
    const string Flag = "Final_VideoRecorder";
    const string QuitFlag = "Final_VideoRecorder_Quit";
    const float Length = 120f;
    const float FastSpeed = 2f, SlowSpeed = 0.75f;
    static string OutputFile => Path.GetFullPath("Final_Presentation/CG_Final_2476186_유지우_영상");   // .mp4는 Recorder가 붙임

    [MenuItem("CG/기말 영상 녹화")]
    public static void Record()
    {
        // VFX Graph 창이 열린 채 Play하면 에디터가 멈춘 적이 있어 먼저 닫음
        foreach (EditorWindow w in Resources.FindObjectsOfTypeAll<EditorWindow>().Where(w => w.GetType().Name.Contains("VFXViewWindow")).ToArray())
            w.Close();
        if (EditorSceneManager.GetActiveScene().path != ScenePath)
            EditorSceneManager.OpenScene(ScenePath);
        SessionState.SetBool(Flag, true);
        EditorApplication.EnterPlaymode();
    }

    // 명령줄용: 녹화가 끝나면 에디터를 닫음
    public static void RecordAndQuit()
    {
        SessionState.SetBool(QuitFlag, true);
        Record();
    }

    [InitializeOnLoadMethod]
    static void Hook()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (!SessionState.GetBool(Flag, false)) return;
            if (state == PlayModeStateChange.EnteredPlayMode) Begin();
            else if (state == PlayModeStateChange.EnteredEditMode)
            {
                SessionState.SetBool(Flag, false);
                Debug.Log($"[Final] 영상 저장: {OutputFile}.mp4");
                if (SessionState.GetBool(QuitFlag, false)) { SessionState.SetBool(QuitFlag, false); EditorApplication.Exit(0); }
            }
        };
    }

    static RecorderController controller;
    static Final_CameraTour tour;
    static float lapEnd;
    static bool slowLap;

    static void Begin()
    {
        tour = Object.FindAnyObjectByType<Final_CameraTour>();
        tour.loop = false;
        tour.speed = FastSpeed;
        tour.Restart();
        SetLabels(true);
        lapEnd = tour.TotalDuration / FastSpeed;
        slowLap = false;

        var settings = ScriptableObject.CreateInstance<RecorderControllerSettings>();
        var movie = ScriptableObject.CreateInstance<MovieRecorderSettings>();
        movie.name = "Final Movie";
        movie.Enabled = true;
        movie.OutputFormat = MovieRecorderSettings.VideoRecorderOutputFormat.MP4;
        movie.ImageInputSettings = new GameViewInputSettings { OutputWidth = 1920, OutputHeight = 1080 };
        movie.OutputFile = OutputFile;
        settings.AddRecorderSettings(movie);
        settings.SetRecordModeToTimeInterval(0f, Length);
        settings.FrameRate = 30f;
        settings.CapFrameRate = true;

        controller = new RecorderController(settings);
        controller.PrepareRecording();
        controller.StartRecording();
        EditorApplication.update += Tick;
        Debug.Log($"[Final] 녹화 시작: 확인 구간 {lapEnd:F1}초, 전체 {Length}초");
    }

    static void Tick()
    {
        if (EditorApplication.isPaused) EditorApplication.isPaused = false;   // Error Pause로 멈추지 않게
        if (!EditorApplication.isPlaying) { EditorApplication.update -= Tick; return; }

        // 확인 구간이 끝나면 이름표를 끄고 처음부터 천천히 다시
        if (!slowLap && Time.time >= lapEnd)
        {
            slowLap = true;
            SetLabels(false);
            tour.speed = SlowSpeed;
            tour.Restart();
            Debug.Log($"[Final] {Time.time:F1}초: 이름표 끔, 천천히 한 바퀴 ({tour.TotalDuration / SlowSpeed:F1}초)");
        }

        if (controller != null && !controller.IsRecording() && Time.time > Length + 0.5f)
        {
            EditorApplication.update -= Tick;
            controller = null;
            EditorApplication.ExitPlaymode();
        }
    }

    // 수업 이름표 스크립트(FinalLabel)는 고치지 않고, L 키가 바꾸는 값(show)을 그대로 씀
    static void SetLabels(bool on)
    {
        FieldInfo show = typeof(FinalLabel).GetField("show", BindingFlags.NonPublic | BindingFlags.Static);
        if (show != null) show.SetValue(null, on);
        else Debug.LogWarning("[Final] FinalLabel.show를 찾지 못함");
    }
}
