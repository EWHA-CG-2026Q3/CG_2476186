using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;

// 실드가 클릭되면 클릭한 지점(월드 좌표)을 이벤트로 알림.
// 그 지점으로 무엇을 할지는 모름: On Click에 연결한 Actor가 정함.
[RequireComponent(typeof(Collider))]
public class Trigger_OnClickPoint : MonoBehaviour
{
    public UnityEvent<Vector3> OnClick = new UnityEvent<Vector3>();

    Collider myCollider;

    void Awake()
    {
        myCollider = GetComponent<Collider>();
    }

    private void Update()
    {
        // 포인터(마우스·터치·펜)가 없거나, 이번 프레임에 누르지 않았으면 처리하지 않음
        if (Pointer.current == null || !Pointer.current.press.wasPressedThisFrame) return;
        ClickAt(Pointer.current.position.ReadValue());
    }

    // 화면 좌표 한 점을 클릭한 것으로 처리 (녹화용 자동 클릭도 이 함수를 지남)
    public bool ClickAt(Vector2 screenPosition)
    {
        if (myCollider == null) myCollider = GetComponent<Collider>();

        // 포인터의 화면 좌표에서 카메라가 보는 방향으로 광선을 만듦
        Ray ray = Camera.main.ScreenPointToRay(screenPosition);

        // 광선이 처음 맞은 물체를 찾음. 아무것도 맞지 않았으면 처리하지 않음
        if (!Physics.Raycast(ray, out RaycastHit hit, 1000f)) return false;

        // 처음 맞은 물체가 이 오브젝트일 때만 반응
        if (hit.collider != myCollider) return false;

        // 클릭한 지점(월드 좌표)을 이벤트로 보냄
        OnClick?.Invoke(hit.point);
        return true;
    }
}
