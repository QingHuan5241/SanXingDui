using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace ArchaeologyMuseum
{
    public sealed class MuseumInfoPanel : MonoBehaviour
    {
        const float PanelBaseSideMargin = 0.85f;
        const float PanelForwardOffset = 0.12f;
        const float PanelMinEyeHeight = 1.45f;
        const float PanelMaxEyeHeight = 1.78f;
        const float DefaultPanelScale = 0.00120f;

        const float CanvasWidth = 1040f;
        const float CanvasHeight = 780f;
        const float AnimDuration = 0.22f;
        const float AnimRiseOffset = 0.035f;

        // SanXingDui Bronze Museum Palette (Scheme A)
        static readonly Color BgDarkJade = new Color(0.045f, 0.078f, 0.076f, 0.94f);
        static readonly Color BgInnerCard = new Color(0.072f, 0.118f, 0.112f, 0.78f);
        static readonly Color BronzeGold = new Color(0.84f, 0.67f, 0.36f, 1f);
        static readonly Color BronzeGoldSoft = new Color(0.84f, 0.67f, 0.36f, 0.42f);
        static readonly Color JadeGreen = new Color(0.32f, 0.68f, 0.59f, 1f);
        static readonly Color JadeBadgeBg = new Color(0.11f, 0.26f, 0.23f, 0.88f);
        static readonly Color GoldBadgeBg = new Color(0.24f, 0.19f, 0.09f, 0.88f);
        static readonly Color TitleIvory = new Color(0.97f, 0.95f, 0.89f, 1f);
        static readonly Color BodyIvory = new Color(0.91f, 0.93f, 0.91f, 1f);
        static readonly Color SubGoldText = new Color(0.95f, 0.82f, 0.54f, 1f);
        static readonly Color SubJadeText = new Color(0.62f, 0.89f, 0.82f, 1f);

        [SerializeField] float panelScale = DefaultPanelScale;
        [SerializeField] bool repositionOnExhibitChanged = true;

        GameObject canvasObject;
        Canvas canvas;
        CanvasGroup canvasGroup;
        RectTransform panelRect;

        GameObject frontContainer;
        GameObject backContainer;

        Text titleText;
        GameObject periodBadgeObject;
        Text periodBadgeText;
        GameObject craftBadgeObject;
        Text craftBadgeText;

        RectTransform featureCardRect;
        Text featureHeaderText;
        Text featureBodyText;
        RectTransform significanceCardRect;
        Text significanceHeaderText;
        Text significanceBodyText;

        Button closeButton;
        Camera viewerCamera;
        MuseumExhibit currentExhibit;

        static Font uiFont;
        static Sprite roundedFillSprite;
        static Sprite roundedOutlineSprite;

        bool isVisible;
        bool isHiding;
        bool hasPlacedPanel;
        bool showingBackface;
        float animProgress;
        Vector3 restingPosition;

        public bool IsVisible => isVisible;

        public void Show(MuseumExhibit exhibit)
        {
            if (exhibit == null || exhibit.Data == null)
                return;

            var data = exhibit.Data;
            var isDifferentExhibit = currentExhibit != exhibit;

            EnsureEventSystem();
            EnsureBuilt();
            EnsureViewerCamera();

            ApplyExhibitContent(data);

            if (!hasPlacedPanel || (repositionOnExhibitChanged && isDifferentExhibit))
            {
                PositionBesideExhibit(exhibit.transform);
                hasPlacedPanel = true;
            }

            currentExhibit = exhibit;
            isHiding = false;

            if (!isVisible)
            {
                animProgress = 0f;
                ApplyAnimationPose(0f);
                canvasObject.SetActive(true);
            }

            isVisible = true;
            UpdateBackfaceVisibility(force: true);
        }

        public void Hide()
        {
            if (canvasObject == null || !canvasObject.activeSelf)
            {
                isVisible = false;
                isHiding = false;
                return;
            }

            isVisible = false;
            isHiding = true;
        }

        void Update()
        {
            if (canvasObject == null || !canvasObject.activeSelf)
                return;

            if (isHiding)
            {
                animProgress = Mathf.Max(0f, animProgress - Time.deltaTime / (AnimDuration * 0.8f));
                ApplyAnimationPose(animProgress);
                if (animProgress <= 0.001f)
                {
                    isHiding = false;
                    canvasObject.SetActive(false);
                }
                return;
            }

            if (isVisible && animProgress < 1f)
            {
                animProgress = Mathf.Min(1f, animProgress + Time.deltaTime / AnimDuration);
                ApplyAnimationPose(animProgress);
            }
        }

        void LateUpdate()
        {
            if (canvasObject == null || !canvasObject.activeSelf || viewerCamera == null)
                return;

            UpdateBackfaceVisibility(force: false);
        }

        void ApplyAnimationPose(float t)
        {
            if (panelRect == null || canvasGroup == null)
                return;

            var eased = 1f - Mathf.Pow(1f - Mathf.Clamp01(t), 3f);
            canvasGroup.alpha = eased;

            var scaleMultiplier = Mathf.Lerp(0.92f, 1f, eased);
            panelRect.localScale = Vector3.one * (panelScale * scaleMultiplier);
            panelRect.position = restingPosition - Vector3.up * ((1f - eased) * AnimRiseOffset);
        }

        void UpdateBackfaceVisibility(bool force)
        {
            if (viewerCamera == null || panelRect == null || frontContainer == null || backContainer == null)
                return;

            // Front faces -panelRect.forward; when viewer is on +panelRect.forward side, show clean bronze backplate
            var toViewer = viewerCamera.transform.position - panelRect.position;
            var isBehind = Vector3.Dot(panelRect.forward, toViewer) > 0.02f;

            if (!force && isBehind == showingBackface)
                return;

            showingBackface = isBehind;
            frontContainer.SetActive(!isBehind);
            backContainer.SetActive(isBehind);
        }

        void ApplyExhibitContent(MuseumExhibitData data)
        {
            titleText.text = string.IsNullOrWhiteSpace(data.DisplayName) ? data.ExhibitId : data.DisplayName;

            var hasPeriod = !string.IsNullOrWhiteSpace(data.Period);
            periodBadgeObject.SetActive(hasPeriod);
            if (hasPeriod)
                periodBadgeText.text = data.Period;

            var hasCraft = !string.IsNullOrWhiteSpace(data.Craft);
            craftBadgeObject.SetActive(hasCraft);
            if (hasCraft)
            {
                var craftText = data.Craft.Trim();
                craftBadgeText.text = $"工艺 · {craftText}";
                craftBadgeText.fontSize = craftText.Length > 22 ? 21 : (craftText.Length > 18 ? 24 : (craftText.Length > 14 ? 27 : 30));
            }

            // Adjust badge layout widths cleanly based on whether craft/period exist
            var periodRect = periodBadgeObject.GetComponent<RectTransform>();
            var craftRect = craftBadgeObject.GetComponent<RectTransform>();
            if (hasPeriod && hasCraft)
            {
                SetRect(periodRect, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(40f, -184f), new Vector2(260f, -132f), new Vector2(0.5f, 0.5f));
                SetRect(craftRect, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(276f, -184f), new Vector2(-40f, -132f), new Vector2(0.5f, 0.5f));
            }
            else if (hasPeriod)
            {
                SetRect(periodRect, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(40f, -184f), new Vector2(300f, -132f), new Vector2(0.5f, 0.5f));
            }
            else if (hasCraft)
            {
                SetRect(craftRect, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(40f, -184f), new Vector2(-40f, -132f), new Vector2(0.5f, 0.5f));
            }

            var rawDesc = string.IsNullOrWhiteSpace(data.Description) ? "暂无展品介绍。" : data.Description.Trim();
            ParseFeatureAndSignificance(rawDesc, out var featureText, out var significanceText);

            const float cardsTopY = -198f;
            const float cardsBottomY = -748f;
            const float totalCardsHeight = 550f;
            const float cardGap = 16f;

            if (!string.IsNullOrEmpty(significanceText))
            {
                significanceCardRect.gameObject.SetActive(true);
                featureHeaderText.text = "器物特征";
                significanceHeaderText.text = "历史意义";

                var totalLen = featureText.Length + significanceText.Length;
                var bodyFontSize = totalLen > 180 ? 31 : (totalLen > 140 ? 34 : (totalLen > 95 ? 37 : 41));
                featureBodyText.fontSize = bodyFontSize;
                significanceBodyText.fontSize = bodyFontSize;
                featureBodyText.text = featureText;
                significanceBodyText.text = significanceText;

                var usableHeight = totalCardsHeight - cardGap;
                var ratio = Mathf.Clamp((featureText.Length + 24f) / (totalLen + 48f), 0.38f, 0.68f);
                var featureHeight = Mathf.Round(usableHeight * ratio);
                var featureBottomY = cardsTopY - featureHeight;
                var sigTopY = featureBottomY - cardGap;

                SetRect(featureCardRect, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(40f, featureBottomY), new Vector2(-40f, cardsTopY), new Vector2(0.5f, 0.5f));
                SetRect(significanceCardRect, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(40f, cardsBottomY), new Vector2(-40f, sigTopY), new Vector2(0.5f, 0.5f));
            }
            else
            {
                significanceCardRect.gameObject.SetActive(false);
                featureHeaderText.text = "文物简介";
                featureBodyText.fontSize = featureText.Length > 135 ? 36 : (featureText.Length > 85 ? 39 : 42);
                featureBodyText.text = featureText;

                SetRect(featureCardRect, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(40f, cardsBottomY), new Vector2(-40f, cardsTopY), new Vector2(0.5f, 0.5f));
            }
        }

        static void ParseFeatureAndSignificance(string raw, out string feature, out string significance)
        {
            feature = raw;
            significance = string.Empty;

            var sigIndex = raw.IndexOf("意义：");
            if (sigIndex < 0)
                sigIndex = raw.IndexOf("意义:");

            if (sigIndex >= 0)
            {
                var before = raw.Substring(0, sigIndex).Trim();
                var after = raw.Substring(sigIndex + 3).Trim();

                if (before.StartsWith("特征：") || before.StartsWith("特征:"))
                    before = before.Substring(3).Trim();

                if (!string.IsNullOrEmpty(before) && !string.IsNullOrEmpty(after))
                {
                    feature = before;
                    significance = after;
                    return;
                }
            }

            if (feature.StartsWith("特征：") || feature.StartsWith("特征:"))
                feature = feature.Substring(3).Trim();
        }

        void EnsureEventSystem()
        {
            if (EventSystem.current != null || FindObjectOfType<EventSystem>() != null)
                return;

            var eventSystemObject = new GameObject(
                "EventSystem",
                typeof(EventSystem),
                typeof(XRUIInputModule));
            DontDestroyOnLoad(eventSystemObject);
        }

        void EnsureBuilt()
        {
            if (canvasObject != null)
                return;

            EnsureUiSprites();

            canvasObject = new GameObject(
                "Museum Info Canvas",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(CanvasGroup),
                typeof(GraphicRaycaster),
                typeof(TrackedDeviceGraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);

            canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 100;

            canvasGroup = canvasObject.GetComponent<CanvasGroup>();
            canvasGroup.alpha = 0f;

            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.dynamicPixelsPerUnit = 2f;

            panelRect = canvasObject.GetComponent<RectTransform>();
            panelRect.sizeDelta = new Vector2(CanvasWidth, CanvasHeight);
            panelRect.localScale = Vector3.one * panelScale;

            BuildFrontFace();
            BuildBackFace();

            showingBackface = false;
            frontContainer.SetActive(true);
            backContainer.SetActive(false);

            isVisible = false;
            isHiding = false;
            canvasObject.SetActive(false);
        }

        void BuildFrontFace()
        {
            frontContainer = new GameObject("Front Face", typeof(RectTransform));
            frontContainer.transform.SetParent(panelRect, false);
            var frontRect = frontContainer.GetComponent<RectTransform>();
            Stretch(frontRect);

            // Outer rounded deep jade panel
            var bg = CreateSlicedImage("Panel Background", frontRect, roundedFillSprite, BgDarkJade, raycast: true);
            Stretch(bg.rectTransform);

            // Subtle upper bronze ambient glow band
            var topSheen = CreateUiObject<Image>("Top Ambient Band", frontRect);
            topSheen.color = new Color(0.84f, 0.67f, 0.36f, 0.055f);
            topSheen.raycastTarget = false;
            SetRect(topSheen.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -118f), new Vector2(-16f, -16f), new Vector2(0.5f, 0.5f));

            // Double bronze-gold border frames
            var outerBorder = CreateSlicedImage("Outer Bronze Border", frontRect, roundedOutlineSprite, BronzeGold, raycast: false);
            Stretch(outerBorder.rectTransform);

            var innerBorder = CreateSlicedImage("Inner Bronze Border", frontRect, roundedOutlineSprite, BronzeGoldSoft, raycast: false);
            SetRect(innerBorder.rectTransform, Vector2.zero, Vector2.one, new Vector2(12f, 12f), new Vector2(-12f, -12f), new Vector2(0.5f, 0.5f));

            // Four SanXingDui geometric corner ornaments
            BuildCornerOrnaments(frontRect);

            // Title (left-aligned with room on right for close button)
            titleText = CreateText("Exhibit Title", frontRect, 62, TitleIvory, TextAnchor.MiddleLeft);
            titleText.fontStyle = FontStyle.Bold;
            SetRect(titleText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(42f, -106f), new Vector2(-128f, -20f), new Vector2(0.5f, 0.5f));

            // Elegant top-right bronze close button (×)
            var closeBg = CreateSlicedImage("Close Button", frontRect, roundedFillSprite, new Color(0.14f, 0.17f, 0.16f, 0.92f), raycast: true);
            SetRect(closeBg.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-106f, -98f), new Vector2(-34f, -26f), new Vector2(0.5f, 0.5f));

            var closeOutline = CreateSlicedImage("Close Button Outline", closeBg.rectTransform, roundedOutlineSprite, BronzeGold, raycast: false);
            Stretch(closeOutline.rectTransform);

            closeButton = closeBg.gameObject.AddComponent<Button>();
            closeButton.targetGraphic = closeBg;
            closeButton.transition = Selectable.Transition.ColorTint;
            closeButton.colors = new ColorBlock
            {
                normalColor = Color.white,
                highlightedColor = new Color(1.35f, 1.15f, 0.72f, 1f),
                pressedColor = new Color(0.75f, 0.62f, 0.35f, 1f),
                selectedColor = new Color(1.25f, 1.05f, 0.65f, 1f),
                disabledColor = new Color(0.4f, 0.4f, 0.4f, 0.5f),
                colorMultiplier = 1f,
                fadeDuration = 0.08f
            };
            closeButton.onClick.AddListener(Hide);

            var closeLabel = CreateText("Close Icon", closeBg.rectTransform, 46, BronzeGold, TextAnchor.MiddleCenter);
            Stretch(closeLabel.rectTransform);
            closeLabel.text = "×";

            // Golden divider line with central bronze diamond accent
            BuildDividerLine(frontRect, -118f);

            // Pill badges: Period (Jade) & Craft (Bronze Gold)
            periodBadgeObject = CreateBadge("Period Badge", frontRect, JadeBadgeBg, JadeGreen, SubJadeText, out periodBadgeText);
            craftBadgeObject = CreateBadge("Craft Badge", frontRect, GoldBadgeBg, BronzeGold, SubGoldText, out craftBadgeText);

            // Modular cards: Feature (Bronze accent) & Significance (Jade accent)
            featureCardRect = CreateSectionCard("Feature Card", frontRect, BronzeGold, SubGoldText, out featureHeaderText, out featureBodyText);
            significanceCardRect = CreateSectionCard("Significance Card", frontRect, JadeGreen, SubJadeText, out significanceHeaderText, out significanceBodyText);
        }

        void BuildBackFace()
        {
            backContainer = new GameObject("Back Face", typeof(RectTransform));
            backContainer.transform.SetParent(panelRect, false);
            var backRect = backContainer.GetComponent<RectTransform>();
            Stretch(backRect);
            // Flip horizontally so when viewed from behind (+forward), text reads naturally left-to-right
            backRect.localRotation = Quaternion.Euler(0f, 180f, 0f);

            var backBg = CreateSlicedImage("Back Background", backRect, roundedFillSprite, new Color(0.04f, 0.068f, 0.066f, 0.98f), raycast: false);
            Stretch(backBg.rectTransform);

            var backOuter = CreateSlicedImage("Back Outer Border", backRect, roundedOutlineSprite, BronzeGold, raycast: false);
            Stretch(backOuter.rectTransform);

            var backInner = CreateSlicedImage("Back Inner Border", backRect, roundedOutlineSprite, BronzeGoldSoft, raycast: false);
            SetRect(backInner.rectTransform, Vector2.zero, Vector2.one, new Vector2(18f, 18f), new Vector2(-18f, -18f), new Vector2(0.5f, 0.5f));

            BuildCornerOrnaments(backRect);

            var emblemTitle = CreateText("Back Emblem Title", backRect, 60, BronzeGold, TextAnchor.MiddleCenter);
            emblemTitle.fontStyle = FontStyle.Bold;
            SetRect(emblemTitle.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(60f, 12f), new Vector2(-60f, 102f), new Vector2(0.5f, 0.5f));
            emblemTitle.text = "三星堆数字典藏";

            BuildDividerLine(backRect, -(CanvasHeight * 0.5f) - 2f);

            var emblemSub = CreateText("Back Emblem Sub", backRect, 30, SubJadeText, TextAnchor.MiddleCenter);
            SetRect(emblemSub.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(60f, -88f), new Vector2(-60f, -24f), new Vector2(0.5f, 0.5f));
            emblemSub.text = "SANXINGDUI ARCHAEOLOGY MUSEUM";
        }

        static GameObject CreateBadge(string badgeName, RectTransform parent, Color bgColor, Color borderColor, Color textColor, out Text label)
        {
            var bg = CreateSlicedImage(badgeName, parent, roundedFillSprite, bgColor, raycast: false);
            var outline = CreateSlicedImage(badgeName + " Outline", bg.rectTransform, roundedOutlineSprite, new Color(borderColor.r, borderColor.g, borderColor.b, 0.72f), raycast: false);
            Stretch(outline.rectTransform);

            label = CreateText(badgeName + " Label", bg.rectTransform, 30, textColor, TextAnchor.MiddleCenter);
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            SetRect(label.rectTransform, Vector2.zero, Vector2.one, new Vector2(14f, 2f), new Vector2(-14f, -2f), new Vector2(0.5f, 0.5f));
            return bg.gameObject;
        }

        static RectTransform CreateSectionCard(
            string cardName,
            RectTransform parent,
            Color accentColor,
            Color headerColor,
            out Text headerText,
            out Text bodyText)
        {
            var card = CreateSlicedImage(cardName, parent, roundedFillSprite, BgInnerCard, raycast: false);
            var cardRect = card.rectTransform;

            var cardOutline = CreateSlicedImage(cardName + " Border", cardRect, roundedOutlineSprite, new Color(accentColor.r, accentColor.g, accentColor.b, 0.35f), raycast: false);
            Stretch(cardOutline.rectTransform);

            // Left vertical accent bar
            var accentBar = CreateUiObject<Image>(cardName + " Accent", cardRect);
            accentBar.color = accentColor;
            accentBar.raycastTarget = false;
            SetRect(accentBar.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(14f, 14f), new Vector2(21f, -14f), new Vector2(0.5f, 0.5f));

            // Small decorative diamond beside header
            var dot = CreateUiObject<Image>(cardName + " Diamond", cardRect);
            dot.color = accentColor;
            dot.raycastTarget = false;
            SetRect(dot.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(36f, -40f), new Vector2(48f, -28f), new Vector2(0.5f, 0.5f));
            dot.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);

            headerText = CreateText(cardName + " Header", cardRect, 33, headerColor, TextAnchor.MiddleLeft);
            headerText.fontStyle = FontStyle.Bold;
            SetRect(headerText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(60f, -54f), new Vector2(-20f, -12f), new Vector2(0.5f, 0.5f));

            bodyText = CreateText(cardName + " Body", cardRect, 36, BodyIvory, TextAnchor.UpperLeft);
            bodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
            bodyText.verticalOverflow = VerticalWrapMode.Overflow;
            bodyText.lineSpacing = 1.15f;
            SetRect(bodyText.rectTransform, Vector2.zero, Vector2.one, new Vector2(34f, 12f), new Vector2(-20f, -58f), new Vector2(0.5f, 0.5f));

            return cardRect;
        }

        static void BuildDividerLine(RectTransform parent, float topOffsetY)
        {
            var leftLine = CreateUiObject<Image>("Divider Left", parent);
            leftLine.color = BronzeGoldSoft;
            leftLine.raycastTarget = false;
            SetRect(leftLine.rectTransform, new Vector2(0f, 1f), new Vector2(0.5f, 1f), new Vector2(44f, topOffsetY - 2f), new Vector2(-20f, topOffsetY), new Vector2(0.5f, 0.5f));

            var rightLine = CreateUiObject<Image>("Divider Right", parent);
            rightLine.color = BronzeGoldSoft;
            rightLine.raycastTarget = false;
            SetRect(rightLine.rectTransform, new Vector2(0.5f, 1f), new Vector2(1f, 1f), new Vector2(20f, topOffsetY - 2f), new Vector2(-44f, topOffsetY), new Vector2(0.5f, 0.5f));

            var diamond = CreateUiObject<Image>("Divider Diamond", parent);
            diamond.color = BronzeGold;
            diamond.raycastTarget = false;
            SetRect(diamond.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(-6f, topOffsetY - 7f), new Vector2(6f, topOffsetY + 5f), new Vector2(0.5f, 0.5f));
            diamond.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
        }

        static void BuildCornerOrnaments(RectTransform parent)
        {
            const float inset = 22f;
            const float armLen = 28f;
            const float thickness = 3f;

            // Top-Left
            CreateBar("Corner TL H", parent, new Vector2(0f, 1f), new Vector2(inset, -inset - thickness), new Vector2(inset + armLen, -inset), BronzeGold);
            CreateBar("Corner TL V", parent, new Vector2(0f, 1f), new Vector2(inset, -inset - armLen), new Vector2(inset + thickness, -inset), BronzeGold);

            // Top-Right
            CreateBar("Corner TR H", parent, new Vector2(1f, 1f), new Vector2(-inset - armLen, -inset - thickness), new Vector2(-inset, -inset), BronzeGold);
            CreateBar("Corner TR V", parent, new Vector2(1f, 1f), new Vector2(-inset - thickness, -inset - armLen), new Vector2(-inset, -inset), BronzeGold);

            // Bottom-Left
            CreateBar("Corner BL H", parent, new Vector2(0f, 0f), new Vector2(inset, inset), new Vector2(inset + armLen, inset + thickness), BronzeGold);
            CreateBar("Corner BL V", parent, new Vector2(0f, 0f), new Vector2(inset, inset), new Vector2(inset + thickness, inset + armLen), BronzeGold);

            // Bottom-Right
            CreateBar("Corner BR H", parent, new Vector2(1f, 0f), new Vector2(-inset - armLen, inset), new Vector2(-inset, inset + thickness), BronzeGold);
            CreateBar("Corner BR V", parent, new Vector2(1f, 0f), new Vector2(-inset - thickness, inset), new Vector2(-inset, inset + armLen), BronzeGold);
        }

        static void CreateBar(string name, RectTransform parent, Vector2 anchor, Vector2 offsetMin, Vector2 offsetMax, Color color)
        {
            var bar = CreateUiObject<Image>(name, parent);
            bar.color = color;
            bar.raycastTarget = false;
            SetRect(bar.rectTransform, anchor, anchor, offsetMin, offsetMax, new Vector2(0.5f, 0.5f));
        }

        void EnsureViewerCamera()
        {
            if (viewerCamera != null)
                return;

            viewerCamera = Camera.main;
            if (viewerCamera == null)
                viewerCamera = FindObjectOfType<Camera>();

            if (canvas != null)
                canvas.worldCamera = viewerCamera;

            if (viewerCamera == null)
                Debug.LogWarning("[Museum] Info panel could not find a viewer camera.");
        }

        void PositionBesideExhibit(Transform exhibitTransform)
        {
            if (viewerCamera == null || exhibitTransform == null)
                return;

            var cameraTransform = viewerCamera.transform;
            var exhibitPosition = exhibitTransform.position;
            var cameraRight = Vector3.ProjectOnPlane(cameraTransform.right, Vector3.up).normalized;
            if (cameraRight.sqrMagnitude < 0.001f)
                cameraRight = Vector3.right;

            var exhibitFromCamera = exhibitPosition - cameraTransform.position;
            var sideSign = Vector3.Dot(exhibitFromCamera, cameraRight) >= 0f ? 1f : -1f;
            var towardViewer = Vector3.ProjectOnPlane(cameraTransform.position - exhibitPosition, Vector3.up).normalized;

            var halfWidth = 0.35f;
            var exhibitCollider = exhibitTransform.GetComponent<Collider>();
            if (exhibitCollider != null)
                halfWidth = Mathf.Max(exhibitCollider.bounds.extents.x, exhibitCollider.bounds.extents.z);

            var sideOffset = halfWidth + PanelBaseSideMargin;
            var targetY = Mathf.Clamp(exhibitPosition.y + 0.18f, PanelMinEyeHeight, PanelMaxEyeHeight);

            var rawPos = exhibitPosition
                + cameraRight * (sideSign * sideOffset)
                + towardViewer * PanelForwardOffset;
            rawPos.y = targetY;

            restingPosition = rawPos;
            panelRect.position = rawPos;
            FaceViewerOnce();
        }

        void FaceViewerOnce()
        {
            if (viewerCamera == null || panelRect == null)
                return;

            var direction = Vector3.ProjectOnPlane(viewerCamera.transform.position - panelRect.position, Vector3.up);
            if (direction.sqrMagnitude > 0.001f)
                panelRect.rotation = Quaternion.LookRotation(-direction.normalized, Vector3.up);
        }

        static void EnsureUiSprites()
        {
            if (roundedFillSprite != null && roundedOutlineSprite != null)
                return;

            const int size = 64;
            const float radius = 14f;
            const float borderWidth = 2.2f;

            roundedFillSprite = CreateRoundedSprite("MuseumRoundedFill", size, radius, outlineOnly: false, borderWidth: 0f);
            roundedOutlineSprite = CreateRoundedSprite("MuseumRoundedOutline", size, radius, outlineOnly: true, borderWidth: borderWidth);
        }

        static Sprite CreateRoundedSprite(string spriteName, int size, float radius, bool outlineOnly, float borderWidth)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false)
            {
                name = spriteName,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            var pixels = new Color32[size * size];
            var half = size * 0.5f;
            var innerHalf = half - radius - 1f;

            for (var y = 0; y < size; y++)
            {
                var py = Mathf.Abs(y + 0.5f - half) - innerHalf;
                for (var x = 0; x < size; x++)
                {
                    var px = Mathf.Abs(x + 0.5f - half) - innerHalf;
                    var dx = Mathf.Max(px, 0f);
                    var dy = Mathf.Max(py, 0f);
                    var dist = Mathf.Sqrt(dx * dx + dy * dy) + Mathf.Min(Mathf.Max(px, py), 0f) - radius;

                    float alpha;
                    if (!outlineOnly)
                    {
                        alpha = Mathf.Clamp01(0.5f - dist);
                    }
                    else
                    {
                        var outerAlpha = Mathf.Clamp01(0.5f - dist);
                        var innerAlpha = Mathf.Clamp01(0.5f - (dist + borderWidth));
                        alpha = Mathf.Clamp01(outerAlpha - innerAlpha);
                    }

                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);

            var slice = Mathf.CeilToInt(radius) + 4;
            var sprite = Sprite.Create(
                tex,
                new Rect(0f, 0f, size, size),
                new Vector2(0.5f, 0.5f),
                100f,
                0u,
                SpriteMeshType.FullRect,
                new Vector4(slice, slice, slice, slice));
            sprite.name = spriteName;
            return sprite;
        }

        static Image CreateSlicedImage(string objectName, Transform parent, Sprite sprite, Color color, bool raycast)
        {
            var image = CreateUiObject<Image>(objectName, parent);
            image.sprite = sprite;
            image.type = Image.Type.Sliced;
            image.color = color;
            image.raycastTarget = raycast;
            return image;
        }

        static T CreateUiObject<T>(string objectName, Transform parent) where T : Component
        {
            var objectInstance = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(T));
            objectInstance.transform.SetParent(parent, false);
            return objectInstance.GetComponent<T>();
        }

        static Text CreateText(string objectName, Transform parent, int fontSize, Color color, TextAnchor alignment)
        {
            var text = CreateUiObject<Text>(objectName, parent);
            text.font = GetUiFont();
            text.fontSize = fontSize;
            text.color = color;
            text.alignment = alignment;
            text.raycastTarget = false;
            return text;
        }

        static Font GetUiFont()
        {
            if (uiFont != null)
                return uiFont;

            uiFont = Font.CreateDynamicFontFromOSFont(
                new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimSun", "Arial" },
                32);
            if (uiFont == null)
                uiFont = Resources.GetBuiltinResource<Font>("Arial.ttf");
            return uiFont;
        }

        static void Stretch(RectTransform rect)
        {
            SetRect(rect, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Vector2(0.5f, 0.5f));
        }

        static void SetRect(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax, Vector2 pivot)
        {
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
            rect.pivot = pivot;
        }
    }
}
