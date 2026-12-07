using UnityEngine;

// 받은 지점과 시각을 셰이더의 _ImpactPosition, _ImpactTime에 넣음.
// MaterialPropertyBlock을 써서 재질 원본은 그대로 두고 이 Renderer에만 덮어씀.
public class Actor_SetImpactProperty : MonoBehaviour
{
    public Renderer targetRenderer;
    public string positionProperty = "_ImpactPosition";
    public string timeProperty = "_ImpactTime";

    MaterialPropertyBlock block;

    void Awake()
    {
        if (targetRenderer == null) targetRenderer = GetComponent<Renderer>();
        block = new MaterialPropertyBlock();

        // Play 직후에는 링이 생기지 않도록 아주 오래전에 맞은 것으로 둠
        targetRenderer.GetPropertyBlock(block);
        block.SetFloat(timeProperty, -1000f);
        targetRenderer.SetPropertyBlock(block);
    }

    // 맞은 위치와 현재 시각을 셰이더에 전달
    public void Actor_SetImpact(Vector3 worldPoint)
    {
        targetRenderer.GetPropertyBlock(block);
        block.SetVector(positionProperty, worldPoint);              // _ImpactPosition
        block.SetFloat(timeProperty, Time.timeSinceLevelLoad);      // _ImpactTime
        targetRenderer.SetPropertyBlock(block);
    }
}
