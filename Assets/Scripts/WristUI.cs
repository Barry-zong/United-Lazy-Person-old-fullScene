using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

public class WristUI : MonoBehaviour
{
    public static WristUI Instance { get; private set; }

    [SerializeField] private GameObject uiPanel; // UI面板
    [SerializeField] private float smoothSpeed = 10f; // 平滑过渡速度
    [SerializeField] private float autoHideTime = 20f; // 自动隐藏时间（秒）

    private bool isShowing = false;
    public bool IsShowing => isShowing;
    private Vector3 targetScale = Vector3.zero;
    private float lastToggleTime = 0f;

    // 面板相对手表的位置，都是真实的米
    private const float PanelBehind = 0.08f;  // 从眼睛看过去，面板在手表后面多远
    private const float WatchRadius = 0.052f; // 手表连橄榄枝的半径
    private const float PanelBottom = 3f;     // 面板下沿在画布原点下方多少个画布单位
    private Transform watch, eye, board;

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }
        else
        {
            Destroy(gameObject);
        }
    }

    private void Start()
    {
        // 检查必要组件
        if (uiPanel == null)
            Debug.LogError("未设置UI面板！");

        // 初始化UI为隐藏状态
        if (uiPanel != null)
        {
            targetScale = Vector3.zero;
            uiPanel.transform.localScale = Vector3.zero;
            foreach (TMPro.TMP_Text text in uiPanel.GetComponentsInChildren<TMPro.TMP_Text>(true)) ExhibitionWatch.Sharpen(text);
        }
    }

    private void Update()
    {
        if (uiPanel == null) return;

        // 平滑过渡UI的缩放
        uiPanel.transform.localScale = Vector3.Lerp(
            uiPanel.transform.localScale,
            targetScale,
            Time.deltaTime * smoothSpeed
        );

        // 检查是否需要自动隐藏
        if (isShowing && Time.time - lastToggleTime >= autoHideTime)
        {
            HideUI();
        }
    }

    // 让面板跟着手表：摆在表的后上方，不挡住时间，并且始终正对眼睛
    public void Follow(Transform wornWatch, Transform eyes)
    {
        FaceCameraZ face = GetComponentInChildren<FaceCameraZ>(true);
        if (wornWatch == null || face == null) return;
        face.isActive = false; // 朝向改由下面计算
        board = face.transform;
        watch = wornWatch;
        eye = eyes;
    }

    private void LateUpdate()
    {
        if (watch == null || eye == null || board == null || uiPanel.transform.localScale.x < 0.001f) return;
        float scale = eye.lossyScale.x;
        Vector3 toWatch = watch.position - eye.position;
        float distance = toWatch.magnitude;
        if (distance < 0.01f) return;
        toWatch /= distance;

        // 画面里的“上”：平时用竖直方向，低头几乎正对地面时改用头顶方向
        Vector3 up = Vector3.ProjectOnPlane(Vector3.up, toWatch);
        up = (up + Vector3.ProjectOnPlane(eye.up, toWatch) * (1f - up.magnitude)).normalized;

        float behind = PanelBehind * scale;
        float clear = WatchRadius * scale * (distance + behind) / distance; // 放远后仍要从表的上沿露出来
        Vector3 bottom = watch.position + toWatch * behind + up * clear;
        Vector3 origin = bottom + up * (PanelBottom * board.lossyScale.y);
        board.SetPositionAndRotation(origin, Quaternion.LookRotation(origin - eye.position, up));
    }

    public void ToggleUI()
    {
        // 如果在20秒内再次触发，则关闭UI
        if (isShowing && Time.time - lastToggleTime < autoHideTime)
        {
            HideUI();
        }
        else
        {
            ShowUI();
        }
        lastToggleTime = Time.time;
    }

    public void ShowUI()
    {
        lastToggleTime = Time.time;
        if (!isShowing) Debug.Log("[ULP] panel opened");
        isShowing = true;
        targetScale = Vector3.one;
    }

    public void HideUI()
    {
        if (isShowing) Debug.Log("[ULP] panel closed");
        isShowing = false;
        targetScale = Vector3.zero;
    }
} 