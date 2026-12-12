// Final_CameraTour.cs
// 기말 프로젝트 / [기말] ⑥ 카메라 경로: 정자 둘레를 도는 관측 경로
// SplineContainer(곡선 경로) 위를 카메라가 따라가며 요구 항목을 차례로 비춤.
//   - stops: 경로 위의 멈춤 자리(t, 0~1)와 그때 바라볼 물체. 멈춤 사이는 smoothstep으로 천천히 출발해 천천히 도착함
//   - 멈춘 동안(hold) 카메라는 바라보는 물체를 중심으로 아주 조금씩 계속 다가감(정지 화면처럼 보이지 않게)
//   - 바라보는 점도 다음 멈춤의 물체 쪽으로 같은 비율로 옮겨 감
// Play 중 T 키: 경로 따라가기 켜고 끔 (끄면 Player 카메라로 돌아감), R 키: 처음부터 다시
using System;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Splines;

[RequireComponent(typeof(Camera))]
public class Final_CameraTour : MonoBehaviour
{
    [Serializable]
    public struct Stop
    {
        public string label;          // 무엇을 보여 주는 자리인지 (Inspector 표시용)
        [Range(0f, 1f)] public float t;
        public Transform target;
        public Vector3 targetOffset;  // 물체 기준으로 바라볼 점을 조금 옮김
        [Min(0f)] public float hold;  // 이 자리에서 머무는 시간(초)
        [Min(0.1f)] public float travel; // 이 자리에서 다음 자리까지 가는 시간(초)
        public bool castDivination;   // 이 자리에 도착하면 점괘를 침 (거울이 밝아진 뒤 별똥별)
    }

    public SplineContainer path;
    public Stop[] stops = Array.Empty<Stop>();
    public bool playOnStart = true;
    public Final_Divination divination;
    public bool loop = true;
    [Min(0.1f)] public float speed = 1f;   // 경로를 도는 빠르기 (영상 앞 30초 확인 구간은 2배)
    [Min(0f)] public float lookSmoothing = 4f;

    Camera cam;
    float clock;
    bool playing;
    Quaternion currentLook;
    bool hasLook;
    int lastStop = -1;
    public int CurrentStop { get; private set; }

    public float TotalDuration
    {
        get
        {
            float sum = 0f;
            for (int i = 0; i < stops.Length; i++) sum += stops[i].hold + (i < stops.Length - 1 ? stops[i].travel : 0f);
            return sum;
        }
    }

    void Awake() => cam = GetComponent<Camera>();

    // 처음 자리로 돌아가 다시 시작
    public void Restart()
    {
        clock = 0f;
        lastStop = -1;
        Apply(0f, true);
    }

    void Start()
    {
        foreach (Camera c in FindObjectsByType<Camera>(FindObjectsSortMode.None))
            if (c != cam && c.CompareTag("MainCamera")) { playerCam = c; break; }
        playing = playOnStart;
        SetPlaying(playing);
        Apply(0f, true);
    }

    // 이름표(FinalLabel)는 Camera.main 기준으로 그려짐 → 화면에 보이는 카메라가 MainCamera 태그를 갖게 함
    Camera playerCam;
    void SetPlaying(bool on)
    {
        cam.enabled = on;
        gameObject.tag = on ? "MainCamera" : "Untagged";
        if (playerCam != null) playerCam.gameObject.tag = on ? "Untagged" : "MainCamera";
    }

    void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb != null && kb.tKey.wasPressedThisFrame)
        {
            playing = !playing;
            SetPlaying(playing);
        }
        if (kb != null && kb.rKey.wasPressedThisFrame) { clock = 0f; lastStop = -1; }
        if (!playing) return;

        clock += Time.deltaTime * speed;
        float total = TotalDuration;
        if (clock > total) { clock = loop ? clock - total : total; lastStop = -1; }
        Apply(clock, false);

        // 멈춤 자리에 막 도착했을 때 한 번: 점괘
        if (CurrentStop != lastStop)
        {
            lastStop = CurrentStop;
            if (stops[CurrentStop].castDivination && divination != null) { divination.timeScale = speed; divination.Cast(); }   // 경로가 빠르면 점괘도 같은 비율로 빠르게
        }
    }

    // 시각 time에서 (경로 위의 t, 바라볼 점)을 구함
    public void Evaluate(float time, out float t, out Vector3 lookPoint)
    {
        t = 0f;
        lookPoint = transform.position + transform.forward;
        if (stops.Length == 0) return;

        for (int i = 0; i < stops.Length; i++)
        {
            Stop s = stops[i];
            if (time <= s.hold || i == stops.Length - 1)
            {
                CurrentStop = i;
                // 머무는 동안: 같은 자리에서 다음 자리 쪽으로 아주 조금(전체 구간의 6%)만 움직임
                float next = i < stops.Length - 1 ? stops[i + 1].t : s.t;
                float creep = s.hold > 0f ? Mathf.Clamp01(time / s.hold) : 1f;
                t = Mathf.Lerp(s.t, next, 0.06f * creep);
                lookPoint = Target(s);
                return;
            }
            time -= s.hold;
            if (time <= s.travel)
            {
                CurrentStop = i;
                Stop n = stops[i + 1];
                float k = Mathf.SmoothStep(0f, 1f, time / s.travel);   // 천천히 출발해 천천히 도착
                float start = Mathf.Lerp(s.t, n.t, 0.06f);
                t = Mathf.Lerp(start, n.t, k);
                lookPoint = Vector3.Lerp(Target(s), Target(n), k);
                return;
            }
            time -= s.travel;
        }
    }

    static Vector3 Target(Stop s) => s.target != null ? s.target.position + s.targetOffset : s.targetOffset;

    // 에디터 스크린샷용으로도 씀 (instant = 바라보는 방향을 부드럽게 따라가지 않고 바로 맞춤)
    public void Apply(float time, bool instant)
    {
        if (path == null) return;
        Evaluate(time, out float t, out Vector3 lookPoint);
        float3 p = path.EvaluatePosition(t);
        transform.position = p;
        Vector3 dir = lookPoint - transform.position;
        if (dir.sqrMagnitude < 1e-6f) return;
        Quaternion want = Quaternion.LookRotation(dir, Vector3.up);
        if (instant || !hasLook)
            currentLook = want;
        else
            currentLook = Quaternion.Slerp(currentLook, want, 1f - Mathf.Exp(-lookSmoothing * Time.deltaTime));
        hasLook = true;
        transform.rotation = currentLook;
    }
}
