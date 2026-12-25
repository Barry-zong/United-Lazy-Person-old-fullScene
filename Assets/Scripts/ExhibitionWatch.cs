using TMPro;
using UnityEngine;

// 立体手表：表身加屏幕，屏幕上实时显示剩余时间和分数。
// 橄榄枝平时收起，进度面板打开时沿边框长出来，面板关闭时收回。
// 朝向约定：表面朝 +Y，文字朝 +Z；原点在表带圆环的中心。
public class ExhibitionWatch : MonoBehaviour
{
    private const float ScreenHeight = 0.0291f;           // 屏幕离表带中心的高度（米）
    private const float Pixel = 0.0166f / 512f;           // 屏幕贴图一个像素对应的长度
    private const float DigitWidth = 0.914f, ColonWidth = 0.35f; // 相对字号的字宽，和数字贴图一致
    private const float DigitTall = 1.25f;                // 数字拉高一些，小屏幕上更容易看清
    private const float GrowTime = 1.2f;                  // 长满一圈的秒数
    private const float ShrinkTime = 0.4f;                // 收回的秒数
    private static readonly int GrowId = Shader.PropertyToID("_Grow");

    [HideInInspector] public bool followPanel;            // 只有戴在手上的那块跟着面板变化
    private MeshRenderer wreath;
    private Material wreathMaterial;
    private float grow = -1f;

    private Mesh time, score;
    private int shownSeconds = -1, shownScore = -1;

    public static ExhibitionWatch Create(Transform parent, GameObject model, Material body, Material screen, Material digits)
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
        w.time = w.Digits("Time", digits, new Vector2(0f, 50f), Color.white);
        w.score = w.Digits("Score", digits, new Vector2(171f, -282f), new Color(1f, 0.86f, 0.2f));
        w.Refresh();
        return w;
    }

    // 字体自带的材质把笔画削得很细，缩小后字会变成半透明的灰色；这里恢复正常粗细
    public static void Sharpen(TMP_Text text)
    {
        text.fontMaterial.SetFloat("_FaceDilate", 0f);
    }

    // 数字用带多级缩小图的贴图拼成。字体的距离场缩得很小时，会在笔画外面留下一圈圈同色的光边。
    // 位置和字号都按屏幕贴图的像素来写
    private Mesh Digits(string label, Material material, Vector2 pixel, Color color)
    {
        GameObject go = new GameObject(label, typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(pixel.x * Pixel, ScreenHeight, pixel.y * Pixel);
        go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        go.transform.localScale = Vector3.one * Pixel;
        MeshRenderer r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = material;
        MaterialPropertyBlock block = new MaterialPropertyBlock();
        block.SetColor("_Color", color);
        r.SetPropertyBlock(block);
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        Mesh mesh = new Mesh { name = label };
        mesh.MarkDynamic();
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        return mesh;
    }

    // 贴图是 4x4 格，依次为 0-9 和冒号，每格边长是字号的 256/220
    private static void Write(Mesh mesh, string text, float size, bool centered)
    {
        int n = text.Length;
        var v = new Vector3[n * 4];
        var normals = new Vector3[n * 4];
        var uv = new Vector2[n * 4];
        var t = new int[n * 6];
        float width = 0f;
        foreach (char c in text) width += (c == ':' ? ColonWidth : DigitWidth) * size;
        float x = centered ? -width * 0.5f : 0f, half = size * 128f / 220f;
        for (int i = 0; i < n; i++)
        {
            int cell = text[i] == ':' ? 10 : text[i] - '0';
            float step = (text[i] == ':' ? ColonWidth : DigitWidth) * size;
            float mid = x + step * 0.5f, u = (cell % 4) * 0.25f, w = 1f - (cell / 4) * 0.25f;
            x += step;
            for (int k = 0; k < 4; k++)
            {
                bool right = k == 1 || k == 2, top = k > 1;
                v[i * 4 + k] = new Vector3(mid + (right ? half : -half), (top ? half : -half) * DigitTall, 0f);
                normals[i * 4 + k] = Vector3.back;
                uv[i * 4 + k] = new Vector2(right ? u + 0.25f : u, top ? w : w - 0.25f);
            }
            int b = i * 4, q = i * 6;
            t[q] = b; t[q + 1] = b + 3; t[q + 2] = b + 2; t[q + 3] = b; t[q + 4] = b + 2; t[q + 5] = b + 1;
        }
        mesh.Clear();
        mesh.vertices = v; mesh.normals = normals; mesh.uv = uv; mesh.triangles = t;
        mesh.RecalculateBounds();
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
        Destroy(time);
        Destroy(score);
    }

    // 数字变了才改文字，避免每帧重建
    private void Refresh()
    {
        int seconds = CountdownTimer.Instance != null ? Mathf.Max(0, Mathf.CeilToInt(CountdownTimer.Instance.GetRemainingTime())) : 180;
        if (seconds != shownSeconds)
        {
            shownSeconds = seconds;
            Write(time, $"{seconds / 60}:{seconds % 60:00}", 285f, true);
        }
        int points = ScoreSystem.Instance != null ? ScoreSystem.Instance.GetCurrentScore() : 0;
        if (points != shownScore)
        {
            shownScore = points;
            Write(score, points.ToString(), 200f, false);
        }
    }
}
