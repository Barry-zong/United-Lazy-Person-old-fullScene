using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Video;

// 展览流程：开始房间（抓手表）-> 随机房间 -> 结束后停住，等工作人员按键回到开始房间。
// 随机房间先加载好，再把玩家抬到房间上空的开始房间里，所以抓起手表后不用等加载。
public class ExhibitionFlow : MonoBehaviour
{
    private const float StartRoomHeight = 200f; // 开始房间离真实房间的高度，互不可见
    private const float GrabRadius = 0.11f;     // 手指离手表多近算碰到（米）
    private const float WornSize = 1.35f;       // 戴在手上时的大小
    private const float PillarSize = 1.9f;      // 摆在柱子上时的大小，更好看见也更好抓
    private const float TouchToGrab = 0.5f;     // 小孩捏不紧时，碰住这么久也算抓起

    [Header("工作人员按键（右手柄）：在开始房间短按直接开始，任何时候长按回到开始房间")]
    [SerializeField] private OVRInput.RawButton staffButton = OVRInput.RawButton.A;
    [SerializeField] private float longPressTime = 1.5f;

    [Header("素材")]
    [SerializeField] private Material domeMaterial;
    [SerializeField] private Material unlitMaterial;
    [SerializeField] private Material tintMaterial;
    [SerializeField] private Texture2D logo;
    [SerializeField] private GameObject watchModel; // 立体手表；留空时用原来的平面手表
    [SerializeField] private Material watchBody;
    [SerializeField] private Material watchScreen;
    [SerializeField] private Material watchDigits;
    [SerializeField] private VideoClip tutorialVideo; // 可留空，留空时只显示文字
    [SerializeField] private AudioClip welcomeVoice;
    [SerializeField] private AudioClip confirmSound;
    [SerializeField, TextArea] private string panelTitle = "Grab the watch to start!";
    [SerializeField, TextArea] private string panelText = "Pick up anything with your hands.\nWatch out for walls.";

    [Header("时间（秒）")]
    [SerializeField] private float startTransition = 1f;
    [SerializeField] private float voiceRepeat = 25f;
    [SerializeField] private float endDimTime = 2.5f;
    [SerializeField, Range(0f, 1f)] private float endDim = 0.7f;
    [SerializeField] private float stillTime = 3f; // 头显不动且看不到手，超过它视为已摘下

    private enum Stage { None, StartRoom, Starting, Playing, Ended }
    private Stage stage = Stage.None;
    private float pressTime = -1f;  // 按住了多久，小于 0 表示没在按
    private bool controllerSeen;

    private AudioSource voice;
    private Material tint;
    private Transform tintSphere;

    // 当前房间里的引用，每次加载后重新查找
    private Transform rig, eye, watch, wristPanel, leftWrist, rightWrist;
    private OVRHand leftHand, rightHand;
    private Vector3 homePosition;
    private float homeFarClip;
    private OutOfSceneReminder boundary;
    private bool reminderWasActive;

    // 开始房间
    private Transform wornWatch; // 手腕上的立体手表，没有时为空
    private Transform room, startWatch;
    private Vector3 watchHome;
    private RenderTexture videoTarget;
    private float touchTimer, voiceTimer, misplacedTimer;
    private bool needsPlacing;

    // 摘下检测
    private bool sensorSaysOff;
    private Vector3 sampledPosition;
    private Quaternion sampledRotation;
    private float nextSample, lastActive;

    private void Awake()
    {
        if (ControllerSceneManager.Instance != null && ControllerSceneManager.Instance.gameObject != gameObject)
        {
            enabled = false; // 重复的 GameManager 会被销毁
            return;
        }
        Screen.sleepTimeout = SleepTimeout.NeverSleep; // 只对戴着时有效；摘下后的休眠由头显设置决定
        voice = gameObject.AddComponent<AudioSource>();
        voice.playOnAwake = false;
        voice.ignoreListenerPause = true;
        tint = new Material(tintMaterial);
        SceneManager.sceneLoaded += OnSceneLoaded;
        OVRManager.HMDMounted += OnMounted;
        OVRManager.HMDUnmounted += OnUnmounted;
    }

    // 打开游戏时总是先加载客厅，这里让第一局也随机
    private void Start()
    {
        if (Random.value < 0.5f) ControllerSceneManager.Instance.LoadOtherRoom();
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        OVRManager.HMDMounted -= OnMounted;
        OVRManager.HMDUnmounted -= OnUnmounted;
        if (tint != null) Destroy(tint);
    }

    private void OnMounted() { sensorSaysOff = false; lastActive = Time.unscaledTime; needsPlacing = true; }
    private void OnUnmounted() { sensorSaysOff = true; }
    private void OnApplicationPause(bool paused) { if (!paused) needsPlacing = true; }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        StopAllCoroutines();
        voice.Stop();
        stage = Stage.None;
        room = null; // 随旧场景一起销毁
        ReleaseVideo();
        if (ControllerSceneManager.Instance == null || !ControllerSceneManager.Instance.IsGameRoom(scene.name)) return;

        OVRCameraRig cameraRig = FindFirstObjectByType<OVRCameraRig>();
        EndingEvent ending = FindFirstObjectByType<EndingEvent>(FindObjectsInactive.Include);
        if (cameraRig == null || ending == null) return;

        rig = cameraRig.transform;
        eye = cameraRig.centerEyeAnchor;
        homePosition = rig.position;
        watch = ending.transform;
        ending.restartDelay = float.PositiveInfinity; // 结束后停住，只有工作人员按键才重开
        leftWrist = watch.parent;
        BuildWornWatch();
        WristUI wristUI = FindFirstObjectByType<WristUI>(FindObjectsInactive.Include);
        wristPanel = wristUI != null ? wristUI.transform : null;
        GameObject rightTap = GameObject.FindWithTag("RightHand");
        rightWrist = rightTap != null ? rightTap.transform.parent : null;
        HandFingerDetect hands = FindFirstObjectByType<HandFingerDetect>(FindObjectsInactive.Include);
        leftHand = hands != null ? hands.leftHand : null;
        rightHand = hands != null ? hands.rightHand : null;
        boundary = FindFirstObjectByType<OutOfSceneReminder>(FindObjectsInactive.Include);

        tintSphere = Primitive(PrimitiveType.Sphere, eye, tint).transform;
        tintSphere.localScale = Vector3.one * 0.8f;
        tintSphere.gameObject.SetActive(false);

        EnterStartRoom();
    }

    // ---------- 开始房间 ----------

    private void EnterStartRoom()
    {
        stage = Stage.StartRoom;
        Debug.Log("[ULP] start room");
        AudioListener.pause = true; // 房间里的电视、水声先不响
        SetBoundary(false);
        SetWatchVisible(false);
        rig.position = homePosition + Vector3.up * StartRoomHeight;
        Camera cam = eye.GetComponent<Camera>();
        homeFarClip = cam.farClipPlane;
        cam.farClipPlane = 30f; // 不画下方的真实房间
        BuildStartRoom();
        PlaceStartRoom();
        needsPlacing = true; // 头部位置刚加载时可能还不准，稍后再摆一次
        voiceTimer = 1.5f;
        touchTimer = misplacedTimer = 0f;
    }

    private void BuildStartRoom()
    {
        room = new GameObject("StartRoom").transform;
        room.localScale = rig.lossyScale; // 按玩家装置的缩放换算，下面都用真实的米

        Transform dome = Primitive(PrimitiveType.Sphere, room, domeMaterial).transform;
        dome.localScale = Vector3.one * 7f;
        Transform floor = Shape("Floor", room, DrumMesh(), Unlit(new Color(1f, 1f, 1f, 0.6f), 0f));
        floor.localScale = new Vector3(3f, 0.005f, 3f);

        Material white = Unlit(Color.white, 1f);
        Material accent = Unlit(new Color(0.42f, 0.70f, 0.93f), 1f);
        Mesh drum = DrumMesh();
        Shape("Pillar", room, drum, white);
        Shape("PillarTop", room, drum, accent);

        startWatch = new GameObject("StartWatch").transform;
        startWatch.SetParent(room, false);
        BuildWatch(startWatch);

        Transform panel = new GameObject("Panel").transform;
        panel.SetParent(room, false);
        if (logo != null)
        {
            Material m = Unlit(Color.white, 0f);
            m.mainTexture = logo;
            Transform q = Primitive(PrimitiveType.Quad, panel, m).transform;
            q.localPosition = new Vector3(0f, 0.62f, 0f);
            q.localScale = new Vector3(0.45f * logo.width / logo.height, 0.45f, 1f);
        }
        Transform back = Shape("Back", panel, RoundedMesh(1f, 0.78f, 0.06f), Unlit(new Color(1f, 1f, 1f, 0.92f), 0f));
        back.localPosition = new Vector3(0f, 0f, 0.01f);
        back.GetComponent<Renderer>().sharedMaterial.renderQueue = 2950; // 底板先画，否则会盖住小字
        bool hasVideo = tutorialVideo != null;
        if (hasVideo) BuildVideo(panel);
        Color ink = new Color(0.10f, 0.30f, 0.48f);
        Label(panel, panelTitle, new Vector3(0f, hasVideo ? -0.20f : 0.10f, -0.01f), hasVideo ? 0.62f : 0.9f, ink, FontStyles.Bold);
        Label(panel, panelText, new Vector3(0f, hasVideo ? -0.31f : -0.14f, -0.01f), hasVideo ? 0.36f : 0.5f, ink, FontStyles.Normal);
    }

    // 摆在玩家正前方：柱子伸手可及，高度跟着玩家身高走
    private void PlaceStartRoom()
    {
        float scale = rig.lossyScale.x;
        Vector3 head = eye.position;
        Vector3 forward = Vector3.ProjectOnPlane(eye.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.01f) forward = Vector3.ProjectOnPlane(eye.up, Vector3.up);
        room.SetPositionAndRotation(new Vector3(head.x, rig.position.y, head.z), Quaternion.LookRotation(forward.normalized));

        float headHeight = Mathf.Clamp((head.y - rig.position.y) / scale, 0.8f, 1.8f);
        float top = Mathf.Clamp(headHeight * 0.62f, 0.5f, 0.85f);
        Set("Pillar", new Vector3(0f, top * 0.5f, 0.45f), new Vector3(0.24f, top * 0.5f, 0.24f));
        Set("PillarTop", new Vector3(0f, top, 0.45f), new Vector3(0.28f, 0.012f, 0.28f));
        watchHome = new Vector3(0f, top + 0.08f, 0.45f);
        startWatch.localPosition = watchHome;
        startWatch.localRotation = Quaternion.Euler(-35f, 0f, 0f);
        room.Find("Panel").localPosition = new Vector3(0f, headHeight + 0.05f, 1.5f);
        needsPlacing = false;
    }

    // 挂在原手表旁边：原手表的物体被压扁过，挂在它下面会变形
    private void BuildWornWatch()
    {
        wornWatch = null;
        if (watchModel == null) return;
        ExhibitionWatch worn = ExhibitionWatch.Create(leftWrist, watchModel, watchBody, watchScreen, watchDigits);
        worn.followPanel = true;
        wornWatch = worn.transform;
        wornWatch.localRotation = watch.localRotation * Quaternion.Euler(0f, -90f, 0f); // 文字朝向和原手表一致
        wornWatch.localScale = Vector3.one * (rig.lossyScale.x / leftWrist.lossyScale.x * WornSize);
    }

    // 没有立体手表时，直接复制手腕上那块表的表盘，保证柱子上和手上看到的是同一块
    private void BuildWatch(Transform parent)
    {
        if (watchModel != null)
        {
            ExhibitionWatch.Create(parent, watchModel, watchBody, watchScreen, watchDigits);
            return;
        }
        Canvas original = watch.GetComponentInChildren<Canvas>(true);
        Canvas copy = Instantiate(original, parent);
        copy.enabled = true;
        copy.transform.localPosition = Vector3.zero;
        copy.transform.localRotation = Quaternion.Euler(0f, 90f, 0f); // 原表的文字朝向手背方向，这里转成朝上
        copy.transform.localScale = Vector3.one * (original.transform.lossyScale.x / parent.lossyScale.x);
    }

    private void BuildVideo(Transform panel)
    {
        videoTarget = new RenderTexture(960, 540, 0) { name = "TutorialVideo" };
        videoTarget.Create();
        RenderTexture before = RenderTexture.active; // 视频第一帧出来之前先铺底色
        RenderTexture.active = videoTarget;
        GL.Clear(false, true, new Color(0.98f, 0.85f, 0.80f));
        RenderTexture.active = before;
        Material m = Unlit(Color.white, 0f);
        m.mainTexture = videoTarget;
        Transform screen = Primitive(PrimitiveType.Quad, panel, m).transform;
        screen.localPosition = new Vector3(0f, 0.12f, 0f);
        screen.localScale = new Vector3(0.80f, 0.45f, 1f);
        VideoPlayer player = screen.gameObject.AddComponent<VideoPlayer>();
        player.clip = tutorialVideo;
        player.isLooping = true;
        player.audioOutputMode = VideoAudioOutputMode.None;
        player.renderMode = VideoRenderMode.RenderTexture;
        player.targetTexture = videoTarget;
        player.Play();
    }

    private void ReleaseVideo()
    {
        if (videoTarget == null) return;
        videoTarget.Release();
        Destroy(videoTarget);
        videoTarget = null;
    }

    // ---------- 每帧 ----------

    void Update()
    {
        UpdateStaffButton();

        switch (stage)
        {
            case Stage.StartRoom:
                UpdateStartRoom();
                break;
            case Stage.Playing:
                UpdatePresence();
                if (GameStateCenter.Instance != null && GameStateCenter.Instance.IsState(GameState.GameOver))
                {
                    stage = Stage.Ended;
                    Debug.Log("[ULP] game ended");
                    StartCoroutine(DimForEnding());
                }
                break;
        }
    }

    // 只读右手柄。孩子用双手玩时，默认的“当前输入”是手，会漏掉手柄按键；
    // 也不读“两只手柄合起来”的状态，那样会受没连上的左手柄影响，手的捏合也不会被当成 A 键。
    private void UpdateStaffButton()
    {
        bool connected = OVRInput.IsControllerConnected(OVRInput.Controller.RTouch);
        if (connected != controllerSeen)
        {
            controllerSeen = connected;
            Debug.Log("[ULP] right controller " + (connected ? "connected" : "disconnected"));
        }

        if (OVRInput.GetDown(staffButton, OVRInput.Controller.RTouch)) pressTime = 0f;
        if (pressTime < 0f) return;

        if (OVRInput.Get(staffButton, OVRInput.Controller.RTouch))
        {
            pressTime += Time.unscaledDeltaTime;
            if (pressTime < longPressTime) return;
            pressTime = -1f; // 已按长按处理，松开时不再算短按
            StaffHold();
        }
        else
        {
            pressTime = -1f;
            StaffPress();
        }
    }

    // 短按只在开始房间有用，游戏中误碰不会打断孩子
    private void StaffPress()
    {
        Debug.Log("[ULP] button " + staffButton + " short, stage " + stage);
        if (stage != Stage.StartRoom) return;
        Confirm();
        StartCoroutine(StartGame());
    }

    private void StaffHold()
    {
        Debug.Log("[ULP] button " + staffButton + " long, stage " + stage);
        if (ControllerSceneManager.Instance.LoadRandomRoom()) Confirm();
    }

    private void Confirm()
    {
        if (confirmSound != null) voice.PlayOneShot(confirmSound);
    }

    private void UpdateStartRoom()
    {
        float scale = rig.lossyScale.x;
        Vector3 offset = Vector3.ProjectOnPlane(eye.position - room.position, Vector3.up) / scale;
        misplacedTimer = offset.magnitude > 0.9f ? misplacedTimer + Time.deltaTime : 0f;
        if (needsPlacing && Time.timeSinceLevelLoad > 0.5f || misplacedTimer > 2f)
        {
            misplacedTimer = 0f;
            PlaceStartRoom();
        }

        voiceTimer -= Time.deltaTime;
        if (voiceTimer <= 0f && welcomeVoice != null && !sensorSaysOff)
        {
            voice.clip = welcomeVoice;
            voice.Play();
            voiceTimer = welcomeVoice.length + voiceRepeat;
        }

        startWatch.localPosition = watchHome + Vector3.up * (Mathf.Sin(Time.time * 2f) * 0.008f);
        startWatch.localScale = Vector3.one * (PillarSize + Mathf.Sin(Time.time * 4f) * 0.05f);

        bool touching = false;
        foreach (OVRHand hand in new[] { leftHand, rightHand })
        {
            if (hand == null || !hand.IsTracked) continue;
            if (!TryGetGrip(hand, out Vector3 grip)) continue;
            if (Vector3.Distance(grip, startWatch.position) / scale > GrabRadius) continue;
            touching = true;
            float pinch = Mathf.Max(hand.GetFingerPinchStrength(OVRHand.HandFinger.Index), hand.GetFingerPinchStrength(OVRHand.HandFinger.Middle));
            if (pinch > 0.6f || touchTimer > TouchToGrab)
            {
                StartCoroutine(StartGame());
                return;
            }
        }
        touchTimer = touching ? touchTimer + Time.deltaTime : 0f;
    }

    // 拇指和食指指尖的中点
    private static bool TryGetGrip(OVRHand hand, out Vector3 grip)
    {
        grip = hand.transform.position;
        OVRSkeleton skeleton = hand.GetComponent<OVRSkeleton>();
        if (skeleton == null || !skeleton.IsInitialized || !skeleton.IsDataValid) return false;
        bool xr = skeleton.GetSkeletonType() == OVRSkeleton.SkeletonType.XRHandLeft || skeleton.GetSkeletonType() == OVRSkeleton.SkeletonType.XRHandRight;
        OVRBone thumb = FindBone(skeleton, xr ? OVRSkeleton.BoneId.XRHand_ThumbTip : OVRSkeleton.BoneId.Hand_ThumbTip);
        OVRBone index = FindBone(skeleton, xr ? OVRSkeleton.BoneId.XRHand_IndexTip : OVRSkeleton.BoneId.Hand_IndexTip);
        if (thumb == null || index == null) return false;
        grip = (thumb.Transform.position + index.Transform.position) * 0.5f;
        return true;
    }

    private static OVRBone FindBone(OVRSkeleton skeleton, OVRSkeleton.BoneId id)
    {
        foreach (OVRBone bone in skeleton.Bones)
            if (bone != null && bone.Id == id) return bone;
        return null;
    }

    // ---------- 开始与结束 ----------

    private IEnumerator StartGame()
    {
        stage = Stage.Starting;
        Debug.Log("[ULP] game starting");
        voice.Stop();

        // 默认戴左手；只识别到右手时戴右手
        bool leftSeen = leftHand != null && leftHand.IsTracked;
        bool rightSeen = rightHand != null && rightHand.IsTracked;
        bool useLeft = leftSeen || !rightSeen || rightWrist == null;
        WearWatch(useLeft);

        Transform target = wornWatch != null ? wornWatch : watch;
        Quaternion targetTurn = wornWatch != null ? Quaternion.identity : Quaternion.Euler(0f, -90f, 0f);
        float targetSize = wornWatch != null ? WornSize : 1f;
        Vector3 from = startWatch.position;
        Quaternion fromRotation = startWatch.rotation;
        Vector3 fromScale = startWatch.localScale;
        tint.color = Color.white;
        tint.renderQueue = 5000;
        tintSphere.gameObject.SetActive(true);
        for (float t = 0f; t < 1f; t += Time.deltaTime / startTransition)
        {
            float fly = Mathf.SmoothStep(0f, 1f, t / 0.75f);
            startWatch.position = Vector3.Lerp(from, target.position, fly) + Vector3.up * (Mathf.Sin(fly * Mathf.PI) * 0.08f * rig.lossyScale.x);
            startWatch.rotation = Quaternion.Slerp(fromRotation, target.rotation * targetTurn, fly);
            startWatch.localScale = Vector3.Lerp(fromScale, Vector3.one * targetSize, fly);
            tint.SetVector("_Center", startWatch.position);
            tint.SetFloat("_Spread", Mathf.Clamp01((t - 0.35f) / 0.6f));
            yield return null;
        }
        tint.SetFloat("_Spread", 1.4f);
        yield return null; // 全白的一帧里换房间

        Destroy(room.gameObject);
        room = null;
        ReleaseVideo();
        rig.position = homePosition;
        eye.GetComponent<Camera>().farClipPlane = homeFarClip;
        SetWatchVisible(true);
        AudioListener.pause = false;
        SetBoundary(true);
        WristTurnPanel turn = watch.gameObject.AddComponent<WristTurnPanel>();
        turn.Init(useLeft, useLeft ? leftHand : rightHand);
        if (WristUI.Instance != null) WristUI.Instance.Follow(wornWatch, eye);
        yield return new WaitForSeconds(0.3f); // 让边界检测先认出玩家在房间里

        lastActive = Time.unscaledTime;
        stage = Stage.Playing;
        GameStateCenter.Instance.SetGameState(GameState.Playing);
        for (float t = 1f; t > 0f; t -= Time.deltaTime / 0.7f)
        {
            tint.color = new Color(1f, 1f, 1f, t);
            yield return null;
        }
        tintSphere.gameObject.SetActive(false);
    }

    // 手表和面板默认挂在左腕；戴右腕时整体搬过去，并把“拍一拍”的感应换到左手
    private void WearWatch(bool left)
    {
        if (left || rightWrist == null) return;
        GameObject rightTap = GameObject.FindWithTag("RightHand");
        if (rightTap != null) Instantiate(rightTap, leftWrist, false);
        watch.SetParent(rightWrist, false);
        if (wornWatch != null) wornWatch.SetParent(rightWrist, false);
        if (wristPanel != null) wristPanel.SetParent(rightWrist, false);
    }

    private IEnumerator DimForEnding()
    {
        tint.renderQueue = 2999; // 在结算面板之前画，面板保持清楚
        tint.SetFloat("_Spread", 1.4f);
        tint.color = Color.clear;
        tintSphere.gameObject.SetActive(true);
        for (float t = 0f; t < 1f; t += Time.deltaTime / endDimTime)
        {
            tint.color = new Color(0f, 0f, 0f, Mathf.SmoothStep(0f, endDim, t));
            yield return null;
        }
    }

    // ---------- 摘下头显时暂停 ----------

    private void UpdatePresence()
    {
        CountdownTimer timer = CountdownTimer.Instance;
        if (timer == null) return;
        float now = Time.unscaledTime;
        if (now >= nextSample)
        {
            nextSample = now + 0.25f;
            Vector3 p = eye.localPosition;
            Quaternion r = eye.localRotation;
            bool moved = (p - sampledPosition).sqrMagnitude > 0.002f * 0.002f || Quaternion.Angle(r, sampledRotation) > 0.3f;
            bool handsSeen = leftHand != null && leftHand.IsTracked || rightHand != null && rightHand.IsTracked;
            if (moved || handsSeen) lastActive = now;
            sampledPosition = p;
            sampledRotation = r;
        }

        bool still = now - lastActive > stillTime;
        bool away = sensorSaysOff || still;
        if (away && !timer.IsPaused && still && !sensorSaysOff)
            timer.AddTime(now - lastActive); // 3S 不一定马上报告摘下，把多走的时间补回来
        timer.IsPaused = away;
    }

    // ---------- 小工具 ----------

    private void SetBoundary(bool on)
    {
        if (boundary == null) return;
        if (!on) reminderWasActive = boundary.reminder != null && boundary.reminder.activeSelf;
        boundary.gameObject.SetActive(on);
        if (boundary.playerBlack != null) boundary.playerBlack.SetActive(on);
        if (boundary.reminder != null) boundary.reminder.SetActive(on && reminderWasActive);
    }

    private void SetWatchVisible(bool visible)
    {
        foreach (Canvas canvas in watch.GetComponentsInChildren<Canvas>(true)) canvas.enabled = visible && wornWatch == null;
        if (wornWatch != null) wornWatch.gameObject.SetActive(visible);
        foreach (Collider c in watch.GetComponents<Collider>()) c.enabled = visible;
    }

    private static Transform Shape(string shapeName, Transform parent, Mesh mesh, Material material)
    {
        GameObject go = new GameObject(shapeName, typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(parent, false);
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return go.transform;
    }

    // 和自带圆柱同尺寸（直径 1、高 2），但边更圆滑；没有底面
    private static Mesh DrumMesh()
    {
        const int n = 64;
        var v = new Vector3[n * 3 + 1];
        var normals = new Vector3[v.Length];
        var t = new int[n * 9];
        v[n * 3] = Vector3.up;
        normals[n * 3] = Vector3.up;
        for (int i = 0, k = 0; i < n; i++)
        {
            float a = i * Mathf.PI * 2f / n;
            Vector3 r = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * 0.5f;
            v[i] = r + Vector3.up; normals[i] = Vector3.up;
            v[n + i] = r + Vector3.up; normals[n + i] = r.normalized;
            v[n * 2 + i] = r - Vector3.up; normals[n * 2 + i] = r.normalized;
            int j = (i + 1) % n;
            t[k++] = n * 3; t[k++] = i; t[k++] = j;
            t[k++] = n + i; t[k++] = n * 2 + i; t[k++] = n + j;
            t[k++] = n + j; t[k++] = n * 2 + i; t[k++] = n * 2 + j;
        }
        var mesh = new Mesh { name = "Drum", vertices = v, normals = normals, triangles = t };
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh RoundedMesh(float width, float height, float radius)
    {
        const int n = 32; // 四个角共用的分段数
        var v = new Vector3[n + 5];
        var t = new int[(n + 4) * 3];
        for (int i = 0; i < n + 4; i++)
        {
            int corner = i / (n / 4 + 1);
            float a = (corner + (i % (n / 4 + 1)) / (n / 4f)) * Mathf.PI * 0.5f;
            float cx = corner == 0 || corner == 3 ? 1f : -1f, cy = corner < 2 ? 1f : -1f;
            v[i] = new Vector3(cx * (width * 0.5f - radius) + Mathf.Cos(a) * radius, cy * (height * 0.5f - radius) + Mathf.Sin(a) * radius, 0f);
            t[i * 3] = n + 4; t[i * 3 + 1] = (i + 1) % (n + 4); t[i * 3 + 2] = i;
        }
        var mesh = new Mesh { name = "Rounded", vertices = v, triangles = t };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private void Set(string partName, Vector3 position, Vector3 scale)
    {
        Transform t = room.Find(partName);
        t.localPosition = position;
        t.localScale = scale;
    }

    private static GameObject Primitive(PrimitiveType type, Transform parent, Material material)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        Renderer r = go.GetComponent<Renderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return go;
    }

    private Material Unlit(Color color, float shade)
    {
        Material m = new Material(unlitMaterial) { color = color };
        m.SetFloat("_Shade", shade);
        if (color.a >= 1f) m.renderQueue = 2900; // 实心物件先画
        return m;
    }

    private static TextMeshPro Label(Transform parent, string text, Vector3 position, float size, Color color, FontStyles style)
    {
        TextMeshPro label = new GameObject("Label").AddComponent<TextMeshPro>();
        label.transform.SetParent(parent, false);
        label.transform.localPosition = position;
        label.rectTransform.sizeDelta = new Vector2(0.95f, 0.2f);
        label.text = text;
        label.fontSize = size;
        label.fontStyle = style;
        label.color = color;
        label.alignment = TextAlignmentOptions.Center;
        return label;
    }
}
