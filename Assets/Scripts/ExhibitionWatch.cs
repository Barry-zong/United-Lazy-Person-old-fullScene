using TMPro;
using UnityEngine;

// 立体手表：表身加屏幕，屏幕上实时显示剩余时间和分数。
// 橄榄枝平时收起，进度面板打开时沿边框长出来，面板关闭时收回。
// 朝向约定：表面朝 +Y，文字朝 +Z；原点在表带圆环的中心。
public class ExhibitionWatch : MonoBehaviour
{
    private const float ScreenHeight = 0.0291f;           // 屏幕离表带中心的高度（米）
    private const float Pixel = 0.0166f / 512f;           // 屏幕贴图一个像素对应的长度
    private const float TextUnit = 0.01f;
    private const float GrowTime = 1.2f;                  // 长满一圈的秒数
    private const float ShrinkTime = 0.4f;                // 收回的秒数
    private static readonly int GrowId = Shader.PropertyToID("_Grow");

    [HideInInspector] public bool followPanel;            // 只有戴在手上的那块跟着面板变化
    private MeshRenderer wreath;
    private Material wreathMaterial;
    private float grow = -1f;

    private TextMeshPro time, score;
    private int shownSeconds = -1, shownScore = -1;

    public static ExhibitionWatch Create(Transform parent, GameObject model, Material body, Material screen, TMP_FontAsset font)
    {
        Transform root = new GameObject("Watch3D").transform;
        root.SetParent(parent, false);
        ExhibitionWatch w = root.gameObject.AddComponent<ExhibitionWatch>();
        GameObject shape = Instantiate(model, root);
        shape.transform.localRotation = Quaternion.Euler(0f, 180f, 0f) * shape.transform.localRotation;
        foreach (MeshRenderer r in shape.GetComponentsInChildren<MeshRenderer>())
        {
            if (r.name.Contains("Wreath"))
            {
                w.wreath = r;
                r.sharedMaterial = w.wreathMaterial = new Material(body);
                w.wreathMaterial.SetFloat("_Gloss", 0f);   // 橄榄枝是哑光的，不反光
                w.wreathMaterial.SetFloat("_Shade", 0.7f); // 明暗也柔和一些
            }
            else r.sharedMaterials = new[] { body, screen };
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }
        w.SetGrow(0f);
        w.time = w.Digits("Time", font, new Vector2(0f, -26f), 264f, Color.white, TextAlignmentOptions.Center);
        w.score = w.Digits("Score", font, new Vector2(112f, -255f), 132f, new Color(1f, 0.9f, 0.35f), TextAlignmentOptions.Left);
        w.Refresh();
        return w;
    }

    // 字体自带的材质把笔画削得很细，缩小后字会变成半透明的灰色；这里恢复正常粗细
    public static void Sharpen(TMP_Text text)
    {
        text.fontMaterial.SetFloat("_FaceDilate", 0f);
    }

    // 位置和字号都按屏幕贴图的像素来写
    private TextMeshPro Digits(string label, TMP_FontAsset font, Vector2 pixel, float size, Color color, TextAlignmentOptions align)
    {
        TextMeshPro t = new GameObject(label).AddComponent<TextMeshPro>();
        t.transform.SetParent(transform, false);
        t.transform.localPosition = new Vector3(pixel.x * Pixel, ScreenHeight, pixel.y * Pixel);
        t.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        t.transform.localScale = Vector3.one * TextUnit;
        t.rectTransform.pivot = new Vector2(align == TextAlignmentOptions.Left ? 0f : 0.5f, 0.5f);
        t.rectTransform.sizeDelta = new Vector2(4f, 1.5f);
        t.font = font;
        Sharpen(t);
        t.fontSize = size * Pixel / TextUnit * 10f; // TextMeshPro 的 10 号字高 1 个单位
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.color = color;
        t.alignment = align;
        return t;
    }

    void Update()
    {
        Refresh();
        if (!followPanel) return;
        bool open = WristUI.Instance != null && WristUI.Instance.IsShowing;
        SetGrow(Mathf.MoveTowards(grow, open ? 1f : 0f, Time.deltaTime / (open ? GrowTime : ShrinkTime)));
    }

    // 0 是没有橄榄枝，1 是长满一圈
    public void SetGrow(float value)
    {
        if (wreath == null || value == grow) return;
        grow = value;
        wreath.enabled = grow > 0f;
        wreathMaterial.SetFloat(GrowId, grow);
    }

    void OnDestroy()
    {
        Destroy(wreathMaterial);
    }

    // 数字变了才改文字，避免每帧重建
    private void Refresh()
    {
        int seconds = CountdownTimer.Instance != null ? Mathf.Max(0, Mathf.CeilToInt(CountdownTimer.Instance.GetRemainingTime())) : 180;
        if (seconds != shownSeconds)
        {
            shownSeconds = seconds;
            time.text = $"{seconds / 60}:{seconds % 60:00}";
        }
        int points = ScoreSystem.Instance != null ? ScoreSystem.Instance.GetCurrentScore() : 0;
        if (points != shownScore)
        {
            shownScore = points;
            score.text = points.ToString();
        }
    }
}
