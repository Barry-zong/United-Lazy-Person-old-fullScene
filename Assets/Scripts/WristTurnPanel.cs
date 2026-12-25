using System.Linq;
using Oculus.Interaction;
using Oculus.Interaction.HandGrab;
using Oculus.Interaction.Input;
using UnityEngine;

// 翻腕看表：表面朝向眼睛、手基本停住、手里没抓东西时打开进度面板；手放下后关闭
public class WristTurnPanel : MonoBehaviour
{
    public float openAngle = 38f;     // 表面与视线夹角小于它才算在看表
    public float closeAngle = 58f;    // 大于它才算放下，两个角度错开可避免来回闪
    public float maxHandSpeed = 0.25f; // 手的速度上限（米/秒）
    public float openDelay = 0.15f;
    public float closeDelay = 0.2f;

    private Handedness side;
    private OVRHand hand;
    private HandGrabInteractor[] grabbers;
    private Vector3 lastPosition;
    private float speed;
    private float openTimer, closeTimer;
    private bool openedByTurn;
    private bool mustLowerFirst; // 看表时被拍关闭后，要先放下手才会再次打开

    public void Init(bool left, OVRHand ovrHand)
    {
        side = left ? Handedness.Left : Handedness.Right;
        hand = ovrHand;
        grabbers = FindObjectsByType<HandGrabInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        lastPosition = transform.position;
    }

    private bool IsHolding()
    {
        return grabbers.Any(g => g != null && g.isActiveAndEnabled && g.State == InteractorState.Select
                                 && g.Hand != null && g.Hand.Handedness == side);
    }

    void Update()
    {
        WristUI panel = WristUI.Instance;
        Camera eye = Camera.main;
        if (panel == null || eye == null || Time.deltaTime <= 0f) return;

        float size = Mathf.Max(transform.root.lossyScale.x, 0.01f); // 玩家装置有缩放，换算回真实距离
        speed = Mathf.Lerp(speed, Vector3.Distance(transform.position, lastPosition) / size / Time.deltaTime, 0.3f);
        lastPosition = transform.position;

        bool tracked = hand == null || hand.IsTracked;
        float angle = Vector3.Angle(transform.up, eye.transform.position - transform.position);

        if (!panel.IsShowing)
        {
            if (openedByTurn) { openedByTurn = false; mustLowerFirst = true; }
            if (angle > closeAngle || !tracked) mustLowerFirst = false;

            bool looking = tracked && !mustLowerFirst && angle < openAngle && speed < maxHandSpeed && !IsHolding();
            openTimer = looking ? openTimer + Time.deltaTime : 0f;
            if (openTimer >= openDelay)
            {
                openTimer = closeTimer = 0f;
                openedByTurn = true;
                panel.ShowUI();
            }
        }
        else if (openedByTurn) // 拍一拍打开的面板不受放下手影响
        {
            closeTimer = !tracked || angle > closeAngle ? closeTimer + Time.deltaTime : 0f;
            if (closeTimer >= closeDelay)
            {
                closeTimer = 0f;
                openedByTurn = false;
                panel.HideUI();
            }
        }
    }
}
