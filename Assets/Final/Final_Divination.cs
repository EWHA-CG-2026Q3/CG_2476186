// Final_Divination.cs
// 기말 프로젝트 / 중간 코멘트(C-666) 반영: "점괘가 나오는 순간 거울의 소용돌이가 잠깐 밝아진 뒤 바깥 하늘에 별똥별이 지나가도록"
// 점괘 한 번 = 세 박자
//   1) 모으기 (0 ~ gatherTime): 거울의 빛(Emission)과 자수정 불빛이 점점 밝아짐 (C-807: 자수정도 거울에 반응)
//   2) 번쩍 (gatherTime): 가장 밝아진 뒤 meteorDelay초에 하늘의 별똥별 VFX를 터뜨림 (VisualEffect.SendEvent, 두 번)
//   3) 가라앉기: 원래 밝기로 천천히 돌아옴
// interval초마다 저절로 점을 치고, Play 중 Space 키로도 칠 수 있음
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.VFX;

public class Final_Divination : MonoBehaviour
{
    [Header("반응하는 것")]
    public Renderer mirror;
    [ColorUsage(false, true)] public Color mirrorEmission = new Color(1.3f, 1.3f, 1.3f);
    public Light[] crystalLights;
    public VisualEffect meteors;
    public string meteorEvent = "OnPlay";

    [Header("박자 (초)")]
    public float interval = 16f;
    public float firstDelay = 6f;
    public float gatherTime = 2.2f;
    public float fadeTime = 2.5f;
    public float meteorDelay = 0.6f;  // 거울이 가장 밝아진 뒤 별똥별까지
    [Min(1)] public int meteorWaves = 2;
    public float waveGap = 0.8f;

    [Header("세기")]
    public float mirrorPeak = 3.5f;   // 거울 빛 배수
    public float lightPeak = 4f;      // 자수정 불빛 배수

    MaterialPropertyBlock block;
    float[] baseIntensity;
    float startTime = -999f;
    public float timeScale = 1f;      // 시간 배수: 카메라 경로를 빠르게 돌 때 같은 비율로 빨라짐
    public bool autoCast = true;      // 카메라 경로가 점괘 시각을 정할 때는 끔
    float nextTime;
    int wavesFired;

    void Start()
    {
        block = new MaterialPropertyBlock();
        baseIntensity = new float[crystalLights.Length];
        for (int i = 0; i < crystalLights.Length; i++)
            baseIntensity[i] = crystalLights[i] != null ? crystalLights[i].intensity : 0f;
        nextTime = Time.time + firstDelay;
    }

    public void Cast()
    {
        startTime = Time.time;
        wavesFired = 0;
        nextTime = Time.time + interval;
    }

    void Update()
    {
        Keyboard kb = Keyboard.current;
        if ((kb != null && kb.spaceKey.wasPressedThisFrame) || (autoCast && Time.time >= nextTime))
            Cast();

        float e = (Time.time - startTime) * timeScale;
        float k;   // 0 = 평소, 1 = 가장 밝을 때
        if (e < 0f) k = 0f;
        else if (e < gatherTime) k = Mathf.SmoothStep(0f, 1f, e / gatherTime);
        else k = Mathf.Clamp01(1f - (e - gatherTime) / fadeTime);
        k = k * k;   // 끝에서 확 밝아지게

        // 거울이 가장 밝아진 뒤 meteorDelay초에 첫 별똥별, waveGap초마다 한 번 더
        if (startTime > 0f && wavesFired < meteorWaves && e >= gatherTime + meteorDelay + wavesFired * waveGap)
        {
            wavesFired++;
            if (meteors != null) meteors.SendEvent(meteorEvent);
        }

        if (mirror != null)
        {
            mirror.GetPropertyBlock(block);   // 래스터라이저가 넣어 둔 텍스처는 그대로 두고 Emission 색만 바꿈
            block.SetColor("_EmissionColor", mirrorEmission * Mathf.Lerp(1f, mirrorPeak, k));
            mirror.SetPropertyBlock(block);
        }
        for (int i = 0; i < crystalLights.Length; i++)
            if (crystalLights[i] != null)
                crystalLights[i].intensity = baseIntensity[i] * Mathf.Lerp(1f, lightPeak, k);
    }
}
