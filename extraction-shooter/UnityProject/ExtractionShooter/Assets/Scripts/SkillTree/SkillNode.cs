using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using DG.Tweening;

[System.Serializable]
public class PrerequisiteData
{
    public SkillNode node;  // 前置节点
}

[System.Serializable]
public class SkillLevelCost
{
    public ResourceType costType;
    public int costAmount;
}

[System.Serializable]
public class SkillNodeData
{
    public string skillID;
    public string skillName;
    [TextArea(3, 5)]
    public string description;
    public Sprite icon;

    public List<SkillLevelCost> levelCosts = new List<SkillLevelCost>();
    public int maxLevel = 1;
    public int currentLevel = 0;
    public bool isLearned = false;

    [Header("技能效果（可选）")]
    public UnityEvent onSkillLearned;
    internal Action<int> syncMeleeBuffLevel;

    [Header("技能属性加成")]
    public float attackMultiplier = 1f;
    public float defenseMultiplier = 1f;
    public float speedMultiplier = 1f;
    public bool isRare = false;

    public bool CanLearn()
    {
        return !isLearned && currentLevel < maxLevel;
    }

    public void Learn()
    {
        if (currentLevel < maxLevel)
        {
            currentLevel++;
            if (currentLevel == maxLevel)
            {
                isLearned = true;
            }
            onSkillLearned?.Invoke();
        }
    }

    public SkillNodeData Clone()
    {
        return new SkillNodeData
        {
            skillID = this.skillID,
            skillName = this.skillName,
            description = this.description,
            icon = this.icon,
            maxLevel = this.maxLevel,
            currentLevel = this.currentLevel,
            isLearned = this.isLearned,
            attackMultiplier = this.attackMultiplier,
            defenseMultiplier = this.defenseMultiplier,
            speedMultiplier = this.speedMultiplier
        };
    }

    public SkillLevelCost GetCurrentUpgradeCost()
    {
        if (currentLevel > maxLevel) return null;
        if (levelCosts == null || levelCosts.Count == 0) return null;

        // 当前等级升级到下一等级所需消耗
        return levelCosts[Mathf.Clamp(currentLevel, 0, levelCosts.Count - 1)];
    }
}

public enum SkillNodeState
{
    Locked,     // 锁定（前置技能未满足条件）
    Unlocked,   // 解锁但未学习
    Learned     // 已学习
}

public class SkillNode : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
{
    [Header("技能数据")]
    public SkillNodeData skillData;

    [Header("前置条件")]
    public List<PrerequisiteData> prerequisites = new List<PrerequisiteData>();

    [Header("连线点")]
    public Transform[] connectionPoints;

    [Header("UI引用")]
    public Image iconImage;
    public Image frameImage;
    public Text levelText;
    public GameObject lockIcon;
    public GameObject unlockIcon;
    public Button learnButton;
    public SkillNodeInfoPanel infoPanel; // 新增：信息面板引用

    [Header("颜色配置")]
    public Color lockedColor = Color.gray;
    public Color unlockedColor = Color.white;
    public Color learnedColor = Color.green;

    [Header("动态效果")]
    public float hoverScale = 1.2f;
    public float animationDuration = 0.3f;
    public float revealAnimationDuration = 0.5f;
    public float revealScale = 1.2f;
    public Ease revealEase = Ease.OutBack;

    [Header("旋转晃动效果")]
    public float rotationShakeStrength = 10f;  // 旋转晃动强度
    public int rotationShakeVibrato = 5;       // 旋转震动次数
    public float rotationShakeRandomness = 90f; // 旋转随机性

    [Header("状态粒子特效（常驻）")]
    public GameObject lockedStateVfx;
    public GameObject unlockedStateVfx;
    public GameObject learnableStateVfx;
    public GameObject learnedStateVfx;

    [Header("状态切换粒子特效（一次性，预制体）")]
    public GameObject unlockTransitionVfxPrefab;
    public GameObject learnedTransitionVfxPrefab;
    public Transform stateTransitionVfxSpawnPoint;
    public float stateTransitionVfxDestroyDelay = 2f;

    [Header("悬停动效")]
    public float hoverLoopScaleStrength = 0.08f;
    public float hoverLoopScaleDuration = 0.35f;
    public float hoverTiltAmount = 8f;
    public float hoverTiltFollowSpeed = 16f;
    public float hoverAutoFloatAmount = 2.5f;

    [Header("点击动效")]
    public float clickScaleAmount = 0.08f;
    public float clickPunchDuration = 0.16f;
    public float clickRotatePunch = 8f;

    [Header("动效层级（可选）")]
    public Transform shakePivot;
    public Transform tiltPivot;

    [Header("信息面板设置")]
    public Vector2 infoPanelOffset = new Vector2(0, 120f); // 面板偏移位置
    public float infoPanelShowDelay = 0.1f; // 鼠标进入后显示面板的延迟
    public float infoPanelHideDelay = 0.1f; // 鼠标离开后隐藏面板的延迟

    [Header("事件")]
    public UnityEvent<SkillNode> onNodeClicked;
    public UnityEvent<SkillNode> onNodeLearned;

    private SkillNodeState currentState = SkillNodeState.Locked;
    private SkillTree skillTree;
    private CanvasGroup canvasGroup;
    private bool isVisible = false;
    private bool isRevealing = false;
    private Coroutine showInfoPanelCoroutine;
    private Coroutine hideInfoPanelCoroutine;
    private bool isMouseOver = false;
    private Tween hoverScaleTween;
    private Vector3 defaultLocalScale = Vector3.one;
    private Quaternion defaultLocalRotation = Quaternion.identity;
    private bool isPointerDown = false;
    private Quaternion defaultTiltLocalRotation = Quaternion.identity;
    private Quaternion defaultShakeLocalRotation = Quaternion.identity;
    private bool unlockVfxPlayedSinceVisible = false;

    public SkillNodeState State => currentState;
    public bool IsVisible => isVisible;
    public bool IsRevealing => isRevealing;

    private void Awake()
    {
        skillTree = GetComponentInParent<SkillTree>();

        canvasGroup = GetComponent<CanvasGroup>();
        if (canvasGroup == null)
        {
            canvasGroup = gameObject.AddComponent<CanvasGroup>();
        }

        if (learnButton != null)
        {
            learnButton.onClick.AddListener(OnLearnButtonClicked);
        }

        var button = GetComponent<Button>();
        if (button != null)
        {
            button.onClick.AddListener(() => onNodeClicked?.Invoke(this));
        }

        defaultLocalScale = transform.localScale;
        defaultLocalRotation = transform.localRotation;

        if (shakePivot == null) shakePivot = transform;
        if (tiltPivot == null) tiltPivot = transform;
        defaultShakeLocalRotation = shakePivot.localRotation;
        defaultTiltLocalRotation = tiltPivot.localRotation;

        // 初始化信息面板
        if (infoPanel != null)
        {
            infoPanel.gameObject.SetActive(false);
        }
    }

    private void Start()
    {
        UpdateVisuals(true);
    }

    private void Update()
    {
        UpdateHoverTilt();
    }

    public void SetState(SkillNodeState newState, bool forceUpdate = false)
    {
        if (!forceUpdate && currentState == newState)
        {
            UpdateVisuals(false);
            return;
        }

        SkillNodeState previousState = currentState;
        currentState = newState;
        if (newState == SkillNodeState.Locked)
        {
            unlockVfxPlayedSinceVisible = false;
        }

        bool shouldPlayAnimation = (previousState == SkillNodeState.Locked && newState == SkillNodeState.Unlocked) ||
                                  (previousState == SkillNodeState.Unlocked && newState == SkillNodeState.Learned);

        UpdateVisuals(true);
        PlayStateTransitionVfx(previousState, newState);

        if (shouldPlayAnimation && isVisible)
        {
            transform.DOScale(1f, animationDuration)
                .From(1.2f)
                .SetEase(Ease.OutBack);
        }
    }

    public bool ArePrerequisitesMet()
    {
        if (prerequisites == null || prerequisites.Count == 0)
            return true;

        foreach (var prereq in prerequisites)
        {
            if (prereq.node == null)
                continue;

            if (prereq.node.skillData.currentLevel < 1)
                return false;
        }

        return true;
    }

    public void UpdateVisibility()
    {
        if (isRevealing) return;

        if (skillData.isLearned)
        {
            SetVisibility(true);
            return;
        }

        bool prerequisitesMet = ArePrerequisitesMet();
        SetVisibility(prerequisitesMet);
    }

    public void RevealWithAnimation()
    {
        if (isRevealing || isVisible) return;

        isRevealing = true;
        SetVisibility(true, true);

        Sequence revealSequence = DOTween.Sequence();

        revealSequence.Append(transform.DOScale(revealScale, revealAnimationDuration)
            .From(0f)
            .SetEase(revealEase));

        revealSequence.Join(transform.DOShakeRotation(
            revealAnimationDuration * 0.8f,
            new Vector3(0, 0, rotationShakeStrength),
            rotationShakeVibrato,
            rotationShakeRandomness,
            false,
            ShakeRandomnessMode.Harmonic
        ).SetEase(Ease.OutElastic));

        if (canvasGroup != null)
        {
            canvasGroup.alpha = 0f;
            revealSequence.Join(canvasGroup.DOFade(1f, revealAnimationDuration * 0.6f));
        }

        revealSequence.OnComplete(() =>
        {
            isRevealing = false;
            if (canvasGroup != null)
            {
                canvasGroup.alpha = 1f;
                canvasGroup.interactable = true;
                canvasGroup.blocksRaycasts = true;
            }
        });

        PlayRevealSound();
    }

    public IEnumerator RevealWithAnimationCoroutine()
    {
        if (isRevealing || isVisible) yield break;

        isRevealing = true;
        SetVisibility(true, true);

        Sequence revealSequence = DOTween.Sequence();

        revealSequence.Append(transform.DOScale(revealScale, revealAnimationDuration)
            .From(0f)
            .SetEase(revealEase));

        revealSequence.Join(transform.DOShakeRotation(
            revealAnimationDuration * 0.8f,
            new Vector3(0, 0, rotationShakeStrength),
            rotationShakeVibrato,
            rotationShakeRandomness,
            false,
            ShakeRandomnessMode.Harmonic
        ).SetEase(Ease.OutElastic));

        if (canvasGroup != null)
        {
            canvasGroup.alpha = 0f;
            revealSequence.Join(canvasGroup.DOFade(1f, revealAnimationDuration * 0.6f));
        }

        yield return revealSequence.WaitForCompletion();

        isRevealing = false;
        if (canvasGroup != null)
        {
            canvasGroup.alpha = 1f;
            canvasGroup.interactable = true;
            canvasGroup.blocksRaycasts = true;
        }

        transform.DOShakeScale(0.2f, 0.1f, 2, 90f, false);
    }

    private void PlayRevealSound()
    {
        // 在这里添加播放声音的代码
        // AudioManager.Instance.PlayOneShot("skill_unlock");
    }

    public void SetVisibility(bool visible, bool immediate = false)
    {
        bool wasVisible = isVisible;
        isVisible = visible;

        if (canvasGroup != null)
        {
            if (visible)
            {
                if (immediate)
                {
                    canvasGroup.alpha = 1f;
                    canvasGroup.interactable = true;
                    canvasGroup.blocksRaycasts = true;
                }
                else
                {
                    canvasGroup.alpha = 0f;
                    canvasGroup.DOFade(1f, 0.3f);
                    canvasGroup.interactable = true;
                    canvasGroup.blocksRaycasts = true;
                }
            }
            else
            {
                if (immediate)
                {
                    canvasGroup.alpha = 0f;
                }
                else
                {
                    canvasGroup.DOFade(0f, 0.3f);
                }
                canvasGroup.interactable = false;
                canvasGroup.blocksRaycasts = false;
            }
        }

        if (visible && !gameObject.activeSelf)
        {
            gameObject.SetActive(true);
        }
        else if (!visible && gameObject.activeSelf)
        {
            if (immediate)
            {
                gameObject.SetActive(false);
            }
        }

        // 如果隐藏节点，也隐藏信息面板
        if (!visible && infoPanel != null)
        {
            HideInfoPanel();
        }

        // 节点从不可见 -> 可见 且当前就是解锁态时，补播一次解锁特效（避免状态早于显示导致漏播）
        if (!wasVisible && visible && currentState == SkillNodeState.Unlocked && !unlockVfxPlayedSinceVisible)
        {
            SpawnOneShotStateTransitionVfx(unlockTransitionVfxPrefab);
            unlockVfxPlayedSinceVisible = true;
        }
    }

    private void UpdateVisuals(bool forceUpdate = false)
    {
        if (skillData == null) return;

        if (iconImage != null && skillData.icon != null && (forceUpdate || iconImage.sprite != skillData.icon))
        {
            iconImage.sprite = skillData.icon;
        }

        string currentLevelText = $"Lv.{skillData.currentLevel}/{skillData.maxLevel}";
        if (levelText != null && levelText.text != currentLevelText)
        {
            levelText.text = currentLevelText;
        }

        // 根据状态设置颜色和图标
        switch (currentState)
        {
            case SkillNodeState.Locked:
                SetNodeColor(lockedColor);
                ApplyStateVfx(SkillNodeState.Locked, false);

                if (lockIcon != null && lockIcon.activeSelf != true)
                {
                    lockIcon.SetActive(true);
                }
                if (unlockIcon != null && unlockIcon.activeSelf != false)
                {
                    unlockIcon.SetActive(false);
                }
                if (learnButton != null && learnButton.interactable != false)
                {
                    learnButton.interactable = false;
                }
                break;

            case SkillNodeState.Unlocked:
                SetNodeColor(unlockedColor);

                bool resourceEnough = true;
                if (GameValManager.Instance != null)
                {
                    //print(skillData.levelCosts.Count);
                    var cost = skillData.GetCurrentUpgradeCost();
                    //print(cost.costType + " : " + cost.costAmount);
                    resourceEnough = GameValManager.Instance.HasEnoughResource(
                        cost.costType,
                        cost.costAmount
                    );
                }

                if (resourceEnough)
                {
                    // 资源足够：显示解锁图标
                    if (lockIcon != null) lockIcon.SetActive(false);
                    if (unlockIcon != null) unlockIcon.SetActive(true);
                }
                else
                {
                    // 资源不足：显示锁定图标
                    if (lockIcon != null) lockIcon.SetActive(true);
                    if (unlockIcon != null) unlockIcon.SetActive(false);
                }

                // 按资源状态决定学习按钮是否可点
                bool canLearn = resourceEnough && CanLearn();
                ApplyStateVfx(SkillNodeState.Unlocked, canLearn);
                if (learnButton != null) learnButton.interactable = canLearn;
                break;

            case SkillNodeState.Learned:
                SetNodeColor(learnedColor);
                ApplyStateVfx(SkillNodeState.Learned, false);

                if (lockIcon != null && lockIcon.activeSelf != false)
                {
                    lockIcon.SetActive(false);
                }
                if (unlockIcon != null && unlockIcon.activeSelf != false)
                {
                    unlockIcon.SetActive(false);
                }
                if (learnButton != null && learnButton.interactable != false)
                {
                    learnButton.interactable = false;
                }
                break;
        }
    }

    private void ApplyStateVfx(SkillNodeState state, bool isLearnable)
    {
        if (lockedStateVfx != null) lockedStateVfx.SetActive(state == SkillNodeState.Locked);
        if (unlockedStateVfx != null) unlockedStateVfx.SetActive(state == SkillNodeState.Unlocked && !isLearnable);
        if (learnableStateVfx != null) learnableStateVfx.SetActive(state == SkillNodeState.Unlocked && isLearnable);
        if (learnedStateVfx != null) learnedStateVfx.SetActive(state == SkillNodeState.Learned);
    }

    private void PlayStateTransitionVfx(SkillNodeState previousState, SkillNodeState newState)
    {
        if (previousState == newState) return;

        if (previousState == SkillNodeState.Locked && newState == SkillNodeState.Unlocked)
        {
            SpawnOneShotStateTransitionVfx(unlockTransitionVfxPrefab);
            unlockVfxPlayedSinceVisible = true;
        }

        if (newState == SkillNodeState.Learned)
        {
            SpawnOneShotStateTransitionVfx(learnedTransitionVfxPrefab);
        }
    }

    private void SpawnOneShotStateTransitionVfx(GameObject vfxPrefab)
    {
        if (vfxPrefab == null) return;

        Transform spawnPoint = stateTransitionVfxSpawnPoint != null ? stateTransitionVfxSpawnPoint : transform;
        GameObject vfxInstance = Instantiate(vfxPrefab, spawnPoint.position, spawnPoint.rotation, spawnPoint);
        vfxInstance.transform.localPosition = Vector3.zero;
        vfxInstance.transform.localRotation = Quaternion.identity;
        float destroyDelay = Mathf.Max(0.1f, stateTransitionVfxDestroyDelay);
        Destroy(vfxInstance, destroyDelay);
    }

    private void SetNodeColor(Color color)
    {
        if (frameImage != null)
        {
            Color finalColor = isVisible ? color : color * 0.7f;
            finalColor.a = frameImage.color.a;
            frameImage.color = finalColor;
        }
    }

    public bool CanLearn()
    {
        if (!isVisible) return false;
        if (skillData.isLearned) return false;

        foreach (var prereq in prerequisites)
        {
            if (prereq.node == null || prereq.node.skillData.currentLevel < 1)
                return false;
        }

        if (GameValManager.Instance != null)
        {
            var cost = skillData.GetCurrentUpgradeCost();
            return GameValManager.Instance.HasEnoughResource(cost.costType, cost.costAmount);
        }

        return false;
    }

    public void TryLearn()
    {
        transform.DOKill(true);
        transform.localRotation = defaultLocalRotation;
        if (!isVisible) return;
        var cost = skillData.GetCurrentUpgradeCost();
        if (CanLearn() && GameValManager.Instance.TryConsumeResource(cost.costType, cost.costAmount))
        {
            skillData.Learn();
            SetState(SkillNodeState.Learned, true);
            onNodeLearned?.Invoke(this);

            // ✅ 先杀掉现有动画并重置
            transform.DOKill(true);
            transform.localRotation = defaultLocalRotation;
            print("恢复旋转");
            transform.localScale = defaultLocalScale;

            Sequence learnSequence = DOTween.Sequence();
            learnSequence.Append(transform.DOScale(1.2f, 0.1f).SetEase(Ease.OutCubic));
            learnSequence.Append(transform.DOShakeRotation(0.2f, new Vector3(0, 0, 15f), 3, 45f, false, ShakeRandomnessMode.Harmonic));
            learnSequence.Append(transform.DOScale(1f, 0.1f).SetEase(Ease.InCubic));
            learnSequence.OnComplete(() =>
            {
                transform.localRotation = defaultLocalRotation; // 强制归位
            });

            if (skillTree != null)
                skillTree.UpdateAllNodes();

            SkillTree.Instance.learnedSkillNum++;
            print("当期等级" + skillData.currentLevel);
            print("最大等级" + skillData.maxLevel);
            AudioManager.Instance.PlayAudio("3");
            if (skillData.currentLevel >= skillData.maxLevel)
            {
                print("触发隐藏面板");
                HideInfoPanel();  // 满级时隐藏面板
            }
            else
            {
                // 不要先隐藏！直接更新并显示
                // HideInfoPanel();  // ❌ 删除这行！
                ShowInfoPanel();  // ✅ 直接显示
            }

            //HideInfoPanel();
        }
    }

    public void UpdateAvailability(bool forceUpdate = false)
    {
        if (skillData.isLearned)
        {
            SetState(SkillNodeState.Learned, forceUpdate);
        }
        else
        {
            bool prerequisitesMet = ArePrerequisitesMet();
            SetState(prerequisitesMet ? SkillNodeState.Unlocked : SkillNodeState.Locked, forceUpdate);
        }
    }

    private void OnLearnButtonClicked()
    {
        TryLearn();
    }

    // 鼠标进入时显示信息面板
    public void OnPointerEnter(PointerEventData eventData)
    {
        isMouseOver = true;

        if (currentState != SkillNodeState.Locked && isVisible)
        {
            StartHoverMotion();
        }

        // 延迟显示信息面板
        if (showInfoPanelCoroutine != null)
        {
            StopCoroutine(showInfoPanelCoroutine);
        }

        if (hideInfoPanelCoroutine != null)
        {
            StopCoroutine(hideInfoPanelCoroutine);
        }

        showInfoPanelCoroutine = StartCoroutine(ShowInfoPanelDelayed());
    }

    // 鼠标离开时隐藏信息面板
    public void OnPointerExit(PointerEventData eventData)
    {
        isMouseOver = false;

        if (isVisible && currentState != SkillNodeState.Locked)
        {
            StopHoverMotion(true);
        }

        // 延迟隐藏信息面板
        if (showInfoPanelCoroutine != null)
        {
            StopCoroutine(showInfoPanelCoroutine);
        }

        if (hideInfoPanelCoroutine != null)
        {
            StopCoroutine(hideInfoPanelCoroutine);
        }

        hideInfoPanelCoroutine = StartCoroutine(HideInfoPanelDelayed());
    }

    private IEnumerator ShowInfoPanelDelayed()
    {
        yield return new WaitForSeconds(infoPanelShowDelay);

        if (isMouseOver && infoPanel != null && isVisible)
        {
            ShowInfoPanel();
        }
    }

    private IEnumerator HideInfoPanelDelayed()
    {
        yield return new WaitForSeconds(infoPanelHideDelay);

        if (!isMouseOver && infoPanel != null)
        {
            HideInfoPanel();
        }
    }

    private void StartHoverMotion()
    {
        StopHoverMotion(false);

        ResetMotionToDefaultInstant();

        float targetScaleFactor = Mathf.Max(1f, hoverScale) + hoverLoopScaleStrength;
        Vector3 targetScale = defaultLocalScale * targetScaleFactor;

        hoverScaleTween = transform.DOScale(targetScale, hoverLoopScaleDuration)
            .SetEase(Ease.InOutSine)
            .SetLoops(-1, LoopType.Yoyo);

        if (shakePivot != null)
        {
            shakePivot.DOPunchRotation(
                Vector3.forward * 6f,
                0.16f,
                10,
                0.8f
            );
        }
    }

    private void StopHoverMotion(bool resetTransform)
    {
        hoverScaleTween?.Kill();
        hoverScaleTween = null;

        if (!resetTransform) return;

        transform.DOScale(defaultLocalScale, 0.2f).SetEase(Ease.OutCubic);
        if (tiltPivot != null)
            tiltPivot.DOLocalRotateQuaternion(defaultTiltLocalRotation, 0.2f).SetEase(Ease.OutCubic);
        if (shakePivot != null)
            shakePivot.DOLocalRotateQuaternion(defaultShakeLocalRotation, 0.2f).SetEase(Ease.OutCubic);
    }

    private void ResetMotionToDefaultInstant()
    {
        transform.DOKill(true);
        if (tiltPivot != null) tiltPivot.DOKill(true);
        if (shakePivot != null) shakePivot.DOKill(true);

        transform.localScale = defaultLocalScale;
        transform.localRotation = defaultLocalRotation;
        if (tiltPivot != null) tiltPivot.localRotation = defaultTiltLocalRotation;
        if (shakePivot != null) shakePivot.localRotation = defaultShakeLocalRotation;
    }

    private void UpdateHoverTilt()
    {
        if (!isMouseOver || !isVisible || currentState == SkillNodeState.Locked)
            return;

        if (Camera.main == null)
            return;

        Transform tiltTarget = tiltPivot != null ? tiltPivot : transform;
        Vector3 screenPos = RectTransformUtility.WorldToScreenPoint(Camera.main, tiltTarget.position);
        Vector2 delta = (Vector2)Input.mousePosition - (Vector2)screenPos;
        float normalizedX = Mathf.Clamp(delta.x / 180f, -1f, 1f);
        float normalizedY = Mathf.Clamp(delta.y / 180f, -1f, 1f);

        // 统一相位：不依赖 siblingIndex，避免同一节点在不同布局/刷新后相位漂移
        float autoWaveX = Mathf.Sin(Time.unscaledTime * 2.4f) * hoverAutoFloatAmount;
        float autoWaveY = Mathf.Cos(Time.unscaledTime * 2.1f) * hoverAutoFloatAmount;

        Vector3 baseEuler = defaultTiltLocalRotation.eulerAngles;
        Vector3 targetEuler = new Vector3(
            baseEuler.x + (-normalizedY * hoverTiltAmount) + autoWaveX,
            baseEuler.y + (normalizedX * hoverTiltAmount) + autoWaveY,
            baseEuler.z
        );

        Quaternion targetRotation = Quaternion.Euler(targetEuler);
        tiltTarget.localRotation = Quaternion.Lerp(
            tiltTarget.localRotation,
            targetRotation,
            hoverTiltFollowSpeed * Time.unscaledDeltaTime
        );
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (!isVisible || currentState == SkillNodeState.Locked)
            return;

        if (eventData.button != PointerEventData.InputButton.Left)
            return;

        isPointerDown = true;
        transform.DOScale(defaultLocalScale * (Mathf.Max(1f, hoverScale) - clickScaleAmount), 0.08f).SetEase(Ease.OutQuad);
        if (shakePivot != null)
            shakePivot.DOPunchRotation(Vector3.forward * -clickRotatePunch, clickPunchDuration, 10, 1f);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left)
            return;

        if (!isPointerDown)
            return;

        isPointerDown = false;

        if (isMouseOver && isVisible && currentState != SkillNodeState.Locked)
        {
            transform.DOScale(defaultLocalScale * Mathf.Max(1f, hoverScale), 0.12f).SetEase(Ease.OutBack);
            if (shakePivot != null)
                shakePivot.DOPunchRotation(Vector3.forward * (clickRotatePunch * 0.6f), 0.12f, 8, 0.8f);
        }
        else
        {
            StopHoverMotion(true);
        }
    }

    private void ShowInfoPanel()
    {
        infoPanel.transform.SetParent(transform, true);
        if (infoPanel == null || skillData == null) return;
        infoPanel.InitializeResourceIconDictionary();
        // 更新面板信息
        infoPanel.UpdateInfo(skillData);

        // 计算面板位置
        Vector2 panelPosition = CalculateInfoPanelPosition();
        infoPanel.SetPosition(panelPosition);
        infoPanel.transform.SetParent(transform.parent, true);
        // 加这行：让面板显示在最前面
        infoPanel.transform.SetAsLastSibling();
        // 显示面板
        infoPanel.Show();
    }

    private void HideInfoPanel()
    {
        if (infoPanel == null) return;

        infoPanel.Hide();
    }

    private Vector2 CalculateInfoPanelPosition()
    {
        if (infoPanel == null) return Vector2.zero;

        RectTransform nodeRect = GetComponent<RectTransform>();
        RectTransform panelRect = infoPanel.GetComponent<RectTransform>();
        RectTransform canvasRect = GetComponentInParent<Canvas>().GetComponent<RectTransform>();

        if (nodeRect == null || panelRect == null || canvasRect == null)
            return infoPanelOffset;

        // 1. 获取节点在世界空间中的位置
        Vector3 nodeWorldPosition = nodeRect.position;

        // 2. 计算面板的世界位置（添加偏移）
        Vector3 panelWorldPosition = nodeWorldPosition;

        // 将屏幕偏移转换为世界空间偏移
        // 这里假设Canvas的Scale是1:1，如果有缩放需要调整
        panelWorldPosition += new Vector3(infoPanelOffset.x, infoPanelOffset.y, 0) * canvasRect.localScale.x;

        // 3. 边界检查（世界空间）
        Vector3[] canvasCorners = new Vector3[4];
        canvasRect.GetWorldCorners(canvasCorners);

        Vector3[] panelCorners = new Vector3[4];
        panelRect.GetWorldCorners(panelCorners);

        // 计算面板的边界
        float panelMinX = panelCorners[0].x;
        float panelMaxX = panelCorners[2].x;
        float panelMinY = panelCorners[0].y;
        float panelMaxY = panelCorners[1].y;

        // 计算Canvas的边界
        float canvasMinX = canvasCorners[0].x;
        float canvasMaxX = canvasCorners[2].x;
        float canvasMinY = canvasCorners[0].y;
        float canvasMaxY = canvasCorners[2].y;

        // 计算调整量
        Vector3 adjustment = Vector3.zero;

        // 右边界检查
        if (panelMaxX > canvasMaxX)
        {
            adjustment.x = canvasMaxX - panelMaxX;
        }
        // 左边界检查
        else if (panelMinX < canvasMinX)
        {
            adjustment.x = canvasMinX - panelMinX;
        }

        // 上边界检查
        if (panelMaxY > canvasMaxY)
        {
            adjustment.y = canvasMaxY - panelMaxY;
        }
        // 下边界检查
        else if (panelMinY < canvasMinY)
        {
            adjustment.y = canvasMinY - panelMinY;
        }

        // 应用调整
        panelWorldPosition += adjustment;

        return panelWorldPosition;
    }

    public void ResetNode()
    {
        skillData.currentLevel = 0;
        skillData.isLearned = false;
        skillData.syncMeleeBuffLevel?.Invoke(0);
        SetState(SkillNodeState.Locked, true);
        SetVisibility(false, true);

        // 重置时隐藏信息面板
        if (infoPanel != null)
        {
            infoPanel.Hide();
        }
    }

    public void ForceShow()
    {
        SetVisibility(true);
    }

    private void OnDisable()
    {
        // 对象被禁用时隐藏信息面板
        HideInfoPanel();
        StopHoverMotion(false);
        isPointerDown = false;
        transform.localScale = defaultLocalScale;
        transform.localRotation = defaultLocalRotation;
        if (tiltPivot != null) tiltPivot.localRotation = defaultTiltLocalRotation;
        if (shakePivot != null) shakePivot.localRotation = defaultShakeLocalRotation;
    }
}
