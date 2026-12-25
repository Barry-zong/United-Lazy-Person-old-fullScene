using UnityEngine;

// 头离开活动范围时，画面慢慢变暗并显示提醒；走回来后再慢慢变亮
public class OutOfSceneReminder : MonoBehaviour
{
    public GameObject reminder;
    public GameObject playerBlack;
    [SerializeField] private float fadeOutTime = 1.5f; // 变暗所需时间（秒）
    [SerializeField] private float fadeInTime = 0.5f;  // 变亮所需时间（秒）

    private Material blackMaterial;
    private Color blackColor;
    private float darkness = 1f; // 0 为全亮，1 为全暗
    private bool isHeadInTrigger = false;

    void Start()
    {
        if (reminder == null || playerBlack == null)
        {
            Debug.LogError("Reminder or PlayerBlack reference is missing!");
            enabled = false;
            return;
        }

        blackMaterial = playerBlack.GetComponent<Renderer>().material; // 独立副本，不改共用材质
        blackColor = blackMaterial.color;
        darkness = playerBlack.activeSelf ? 1f : 0f;
    }

    void Update()
    {
        float target = isHeadInTrigger ? 0f : 1f;
        if (Mathf.Approximately(darkness, target)) return;

        float duration = isHeadInTrigger ? fadeInTime : fadeOutTime;
        darkness = Mathf.MoveTowards(darkness, target, Time.deltaTime / Mathf.Max(duration, 0.01f));

        Color color = blackColor;
        color.a *= darkness;
        blackMaterial.color = color;
        playerBlack.SetActive(darkness > 0f); // 全亮时关闭，不占 GPU
    }

    void OnDestroy()
    {
        if (blackMaterial != null) Destroy(blackMaterial);
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Head")) SetHeadInside(true);
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Head")) SetHeadInside(false);
    }

    private void SetHeadInside(bool inside)
    {
        isHeadInTrigger = inside;
        if (reminder != null) reminder.SetActive(!inside);
    }
}
