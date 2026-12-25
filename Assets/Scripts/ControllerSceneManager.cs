using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

public class ControllerSceneManager : MonoBehaviour
{
    public static ControllerSceneManager Instance { get; private set; }

    [Header("Scene names must match exactly what's in Build Settings")]
    [SerializeField] private string scene1 = "ShuaiAssets/LazyPplKidsDaySmallScene_1";
    [SerializeField] private string scene2 = "ShuaiAssets/LazyPplKidsDaySmallScene_2";

    [Header("OVR Buttons")]
    [SerializeField] private OVRInput.RawButton sceneButton = OVRInput.RawButton.X;

    [Header("Optional")]
    [SerializeField] private LoadSceneMode loadMode = LoadSceneMode.Single;
    [SerializeField] private float fadeTime = 1f;

    private bool isLoading;

    private void Awake()
    {
        // Singleton guard
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    // Each room has its own camera, so the fade is added after every load; it starts black and fades in.
    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        isLoading = false;
        if (Camera.main != null)
            Camera.main.gameObject.AddComponent<OVRScreenFade>().fadeTime = fadeTime;
    }

    void Update()
    {
        if (OVRInput.GetDown(sceneButton))
        {
            bool inScene1 = scene1.EndsWith(SceneManager.GetActiveScene().name);
            Load(inScene1 ? scene2 : scene1);
        }
    }

    public void ReloadCurrentScene()
    {
        Load(SceneManager.GetActiveScene().name);
    }

    private void Load(string sceneName)
    {
        if (isLoading) return;

        if (string.IsNullOrEmpty(sceneName))
        {
            Debug.LogWarning("Scene name is empty.");
            return;
        }

        isLoading = true;
        StartCoroutine(FadeAndLoad(sceneName));
    }

    private IEnumerator FadeAndLoad(string sceneName)
    {
        if (OVRScreenFade.instance != null)
        {
            OVRScreenFade.instance.FadeOut();
            yield return new WaitForSeconds(fadeTime + 0.1f); // the extra 0.1 s lets the last fade frame render
        }

        SceneManager.LoadSceneAsync(sceneName, loadMode);
    }
}
