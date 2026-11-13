using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

// 시작할 때 곡 선택 화면을 띄우고, 곡을 고르면 화면 왼쪽에 가사 목록을 띄워 지금 박의 가사를 강조한다
// 누르기 판정은 InputManager가 TryGetSong, TryGetLyricBeat로 묻는다. 씬에 EventSystem이 없으므로 UI 이벤트를 쓰지 않는다
// 둥근 모서리, 그라데이션 같은 그림은 이미지 파일 없이 시작할 때 만들어 쓴다
public class UIManager : MonoBehaviour
{
    [SerializeField] private PromptManager promptManager;
    // 한글이 들어 있는 폰트(Fonts/NanumSquareB.otf). 웹 빌드에는 OS 폰트 대체가 없어 내장 폰트로는 한글이 보이지 않는다
    [SerializeField] private Font font;
    // 스크롤이 목표 위치로 따라가는 속도
    [SerializeField] private float scrollSmoothing = 10f;

    [Header("Colors")]
    // 강조색. 지금 가사, 진행 막대, 곡 번호
    [SerializeField] private Color accentColor = new Color(1f, 0.8f, 0.36f, 1f);
    [SerializeField] private Color upcomingColor = new Color(1f, 1f, 1f, 0.62f);
    // 지나간 가사
    [SerializeField] private Color pastColor = new Color(1f, 1f, 1f, 0.3f);
    [SerializeField] private Color hoverColor = new Color(1f, 1f, 1f, 0.95f);
    // 가사 뒤에 까는 색. 오른쪽으로 갈수록 투명해진다
    [SerializeField] private Color panelTint = new Color(0.02f, 0.03f, 0.08f, 0.8f);

    [Header("Lyrics")]
    // CanvasScaler 기준 해상도(1920x1080)에서의 크기
    [SerializeField] private float lyricPanelWidth = 430f;
    [SerializeField] private float lyricLineHeight = 58f;
    [SerializeField] private float lyricPadding = 44f;
    [SerializeField] private int lyricFontSize = 34;
    // 지금 가사가 아닌 줄의 크기 비율
    [SerializeField] private float idleScale = 0.84f;
    // 곡 이름이 들어가는 패널 윗부분의 높이
    [SerializeField] private float headerHeight = 150f;
    // 색, 크기가 바뀌는 속도
    [SerializeField] private float tweenSpeed = 12f;

    [Header("Song Selection")]
    [SerializeField] private Color selectionDim = new Color(0.02f, 0.03f, 0.08f, 0.78f);
    [SerializeField] private Color buttonFill = new Color(1f, 1f, 1f, 0.07f);
    [SerializeField] private Color buttonHoverFill = new Color(1f, 1f, 1f, 0.16f);
    [SerializeField] private Color buttonBorder = new Color(1f, 1f, 1f, 0.22f);
    [SerializeField] private Vector2 songButtonSize = new Vector2(640f, 112f);
    [SerializeField] private float songButtonSpacing = 22f;
    [SerializeField] private int songFontSize = 38;
    [SerializeField] private float fadeTime = 0.35f;

    private class LyricLine
    {
        public int beat;
        public RectTransform rect;
        public Text text;
    }

    private class SongButton
    {
        public RectTransform rect;
        public Image fill;
        public Image border;
    }

    // 가사가 있는 줄만. [ ]가 빈 줄은 넣지 않는다
    private readonly List<LyricLine> lines = new List<LyricLine>();
    private RectTransform canvas;
    // 가사 패널 전체(배경, 곡 이름 포함). 곡을 고르면 켠다
    private RectTransform panelRoot;
    // 가사가 보이는 영역. 넘치는 가사는 가린다
    private RectTransform panel;
    private RectTransform content;
    // 지금 가사 왼쪽의 짧은 막대
    private RectTransform marker;
    private Text songTitle;
    private RectTransform progressFill;
    private CanvasGroup panelGroup;
    // 곡 선택으로 돌아가는 버튼과 조작 안내. 재생 중에만 보인다
    private SongButton backButton;
    private RectTransform hint;
    private bool hoverBack;
    // 곡 선택 화면. 곡을 고르면 없앤다
    private RectTransform songOverlay;
    private readonly List<SongButton> songButtons = new List<SongButton>();
    private int currentIndex = -1;
    private int hoverLine = -1;
    private int hoverSong = -1;
    // content를 위로 올린 거리
    private float scroll;
    private float targetScroll;

    private Sprite roundedSprite;
    private Sprite borderSprite;

    private float MaxScroll => Mathf.Max(0f, content.sizeDelta.y - panel.rect.height);

    // 가사 패널이 화면 너비에서 차지하는 비율. StageLook이 Child 무리를 남은 곳 가운데에 둘 때 쓴다
    // CanvasScaler가 높이에 맞추므로 기준 높이 1080에 대한 비율로 구한다
    public float PanelScreenFraction => Screen.width == 0 ? 0f : lyricPanelWidth * Screen.height / 1080f / Screen.width;

    // GameManager가 Start에서 곡 선택 화면을 띄우므로 Awake에서 만든다
    private void Awake()
    {
        if (font == null)
        {
            Debug.LogWarning("[UIManager] Font is not assigned. Korean text may not render in Web builds.");
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }
        roundedSprite = CreateRoundedSprite(0f);
        borderSprite = CreateRoundedSprite(3f);

        BuildCanvas();
        BuildPanel();
        BuildProgress();
        BuildBackButton();
        // 가사는 곡을 고른 뒤에 띄운다
        panelRoot.gameObject.SetActive(false);
        progressFill.parent.gameObject.SetActive(false);
        SetPlayingUI(false);
    }

    // 곡 이름마다 버튼을 세로로 늘어놓는다
    public void ShowSongSelection(IReadOnlyList<Song> songs)
    {
        HideSongSelection();

        songOverlay = CreateRect("SongSelection", canvas, typeof(Image), typeof(CanvasGroup));
        Stretch(songOverlay);
        StartCoroutine(FadeIn(songOverlay.GetComponent<CanvasGroup>()));
        Image background = songOverlay.GetComponent<Image>();
        background.color = selectionDim;
        background.raycastTarget = false;

        float height = songs.Count * songButtonSize.y + (songs.Count - 1) * songButtonSpacing;
        float top = height / 2f;

        Text caption = CreateText("Caption", songOverlay, "CARD SECTION", 22, accentColor, TextAnchor.MiddleCenter);
        caption.rectTransform.sizeDelta = new Vector2(songButtonSize.x, 40f);
        caption.rectTransform.anchoredPosition = new Vector2(0f, top + 150f);
        Text title = CreateText("Title", songOverlay, "곡을 선택하세요", 56, Color.white, TextAnchor.MiddleCenter);
        title.rectTransform.sizeDelta = new Vector2(songButtonSize.x, 80f);
        title.rectTransform.anchoredPosition = new Vector2(0f, top + 88f);

        for (int i = 0; i < songs.Count; i++)
        {
            RectTransform button = CreateRect($"Song_{songs[i].name}", songOverlay, typeof(Image));
            button.sizeDelta = songButtonSize;
            button.anchoredPosition = new Vector2(0f, top - songButtonSize.y / 2f - i * (songButtonSize.y + songButtonSpacing));
            Image fill = button.GetComponent<Image>();
            SetSliced(fill, roundedSprite, 2f);
            fill.color = buttonFill;

            RectTransform borderRect = CreateRect("Border", button, typeof(Image));
            Stretch(borderRect);
            Image border = borderRect.GetComponent<Image>();
            SetSliced(border, borderSprite, 2f);
            border.color = buttonBorder;

            // 왼쪽에 번호, 그 옆에 곡 이름
            Text number = CreateText("Number", button, (i + 1).ToString("00"), 26, accentColor, TextAnchor.MiddleLeft);
            Stretch(number.rectTransform, 40f, 0f);
            Text label = CreateText("Name", button, DisplayName(songs[i].name), songFontSize, Color.white, TextAnchor.MiddleLeft);
            Stretch(label.rectTransform, 108f, 0f);

            songButtons.Add(new SongButton { rect = button, fill = fill, border = border });
        }
    }

    // 곡 선택 화면을 서서히 지운다
    public void HideSongSelection()
    {
        if (songOverlay != null)
            StartCoroutine(FadeOut(songOverlay.GetComponent<CanvasGroup>()));
        songOverlay = null;
        songButtons.Clear();
        hoverSong = -1;
    }

    // screenPosition에 있는 곡 버튼의 순서. 버튼 위가 아니면 false
    public bool TryGetSong(Vector2 screenPosition, out int index)
    {
        for (index = 0; index < songButtons.Count; index++)
        {
            if (RectTransformUtility.RectangleContainsScreenPoint(songButtons[index].rect, screenPosition, null))
                return true;
        }
        index = -1;
        return false;
    }

    // 곡을 고른 뒤 PromptManager가 텍스트를 읽고 나면 부른다. title은 패널 위에 띄울 곡 이름
    public void ShowLyrics(string title)
    {
        songTitle.text = DisplayName(title);
        BuildLines();
        panelRoot.gameObject.SetActive(true);
        progressFill.parent.gameObject.SetActive(true);
        SetPlayingUI(true);
        StartCoroutine(FadeIn(panelGroup));
    }

    // 곡 선택으로 돌아갈 때 가사와 재생 중 UI를 치운다
    public void HideLyrics()
    {
        foreach (LyricLine line in lines)
            Destroy(line.rect.gameObject);
        lines.Clear();
        currentIndex = -1;
        hoverLine = -1;
        scroll = targetScroll = 0f;
        content.anchoredPosition = Vector2.zero;
        progressFill.anchorMax = new Vector2(0f, 1f);

        panelRoot.gameObject.SetActive(false);
        progressFill.parent.gameObject.SetActive(false);
        SetPlayingUI(false);
    }

    // screenPosition이 곡 선택으로 돌아가는 버튼 위인지
    public bool IsOverBack(Vector2 screenPosition) =>
        backButton != null && backButton.rect.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(backButton.rect, screenPosition, null);

    private void SetPlayingUI(bool visible)
    {
        backButton.rect.gameObject.SetActive(visible);
        hint.gameObject.SetActive(visible);
        hoverBack = false;
    }

    // 마우스가 올라간 곡 버튼, 가사를 밝힌다. InputManager가 마우스 위치로 매 프레임 부른다
    public void SetPointer(Vector2 screenPosition)
    {
        if (!TryGetSong(screenPosition, out hoverSong))
            hoverSong = -1;
        hoverBack = IsOverBack(screenPosition);

        hoverLine = -1;
        if (!IsOverLyrics(screenPosition)) return;
        for (int i = 0; i < lines.Count; i++)
        {
            if (RectTransformUtility.RectangleContainsScreenPoint(lines[i].rect, screenPosition, null))
            {
                hoverLine = i;
                return;
            }
        }
    }

    private void Update()
    {
        float blend = 1f - Mathf.Exp(-tweenSpeed * Time.unscaledDeltaTime);

        for (int i = 0; i < songButtons.Count; i++)
        {
            bool hover = i == hoverSong;
            SongButton button = songButtons[i];
            button.fill.color = Color.Lerp(button.fill.color, hover ? buttonHoverFill : buttonFill, blend);
            button.border.color = Color.Lerp(button.border.color, hover ? accentColor : buttonBorder, blend);
        }

        backButton.fill.color = Color.Lerp(backButton.fill.color, hoverBack ? buttonHoverFill : buttonFill, blend);
        backButton.border.color = Color.Lerp(backButton.border.color, hoverBack ? accentColor : buttonBorder, blend);

        if (content == null || !panelRoot.gameObject.activeSelf) return;

        targetScroll = Mathf.Clamp(targetScroll, 0f, MaxScroll);
        scroll = Mathf.Lerp(scroll, targetScroll, 1f - Mathf.Exp(-scrollSmoothing * Time.unscaledDeltaTime));
        content.anchoredPosition = new Vector2(0f, scroll);

        // 색과 크기를 목표로 부드럽게 옮긴다
        for (int i = 0; i < lines.Count; i++)
        {
            bool current = i == currentIndex;
            Color color = current ? accentColor : i == hoverLine ? hoverColor : i < currentIndex ? pastColor : upcomingColor;
            LyricLine line = lines[i];
            line.text.color = Color.Lerp(line.text.color, color, blend);
            float scale = Mathf.Lerp(line.rect.localScale.x, current ? 1f : idleScale, blend);
            line.rect.localScale = new Vector3(scale, scale, 1f);
        }

        // 막대는 지금 가사 옆으로 미끄러진다
        marker.gameObject.SetActive(currentIndex >= 0);
        if (currentIndex >= 0)
        {
            float y = lines[currentIndex].rect.anchoredPosition.y;
            marker.anchoredPosition = new Vector2(marker.anchoredPosition.x, Mathf.Lerp(marker.anchoredPosition.y, y, blend));
        }

        Metronome metronome = Metronome.Instance;
        if (metronome != null && metronome.SongLength > 0f)
            progressFill.anchorMax = new Vector2(Mathf.Clamp01(metronome.SongTime / metronome.SongLength), 1f);
    }

    // beat 이전에 시작한 마지막 가사를 강조하고, 그 줄이 보이도록 스크롤한다
    public void SetCurrentBeat(int beat)
    {
        int index = -1;
        for (int i = 0; i < lines.Count && lines[i].beat <= beat; i++)
            index = i;
        if (index == currentIndex) return;

        currentIndex = index;
        if (currentIndex < 0) return;

        // 지금 가사를 패널 위에서 1/3 지점에 둔다
        targetScroll = lyricPadding + currentIndex * lyricLineHeight - panel.rect.height / 3f;
    }

    public bool IsOverLyrics(Vector2 screenPosition) =>
        panel != null && panel.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(panel, screenPosition, null);

    // screenPosition에 있는 가사의 박. 가사 위가 아니면 false
    public bool TryGetLyricBeat(Vector2 screenPosition, out int beat)
    {
        beat = -1;
        // 패널 밖으로 스크롤된 줄은 가려져 있으므로 누를 수 없다
        if (!IsOverLyrics(screenPosition)) return false;

        foreach (LyricLine line in lines)
        {
            if (RectTransformUtility.RectangleContainsScreenPoint(line.rect, screenPosition, null))
            {
                beat = line.beat;
                return true;
            }
        }
        return false;
    }

    // amount는 줄 수. 양수면 아래 가사로 내려간다
    public void Scroll(float amount) => targetScroll += amount * lyricLineHeight;

    private void BuildCanvas()
    {
        GameObject canvasObject = new GameObject("LyricCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        canvasObject.transform.SetParent(transform, false);
        canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 1f;
        canvas = canvasObject.GetComponent<RectTransform>();
    }

    private void BuildPanel()
    {
        // 왼쪽 가장자리에 붙은 세로 띠
        panelRoot = CreateRect("LyricPanel", canvas, typeof(CanvasGroup));
        panelRoot.anchorMin = new Vector2(0f, 0f);
        panelRoot.anchorMax = new Vector2(0f, 1f);
        panelRoot.pivot = new Vector2(0f, 0.5f);
        panelRoot.sizeDelta = new Vector2(lyricPanelWidth, 0f);
        panelRoot.anchoredPosition = Vector2.zero;
        panelGroup = panelRoot.GetComponent<CanvasGroup>();
        panelGroup.blocksRaycasts = false;

        // 배경은 패널보다 넓게 깔아 오른쪽 끝이 무대로 자연스럽게 녹아들게 한다
        RectTransform shade = CreateRect("Shade", panelRoot, typeof(RawImage));
        shade.anchorMin = new Vector2(0f, 0f);
        shade.anchorMax = new Vector2(0f, 1f);
        shade.pivot = new Vector2(0f, 0.5f);
        shade.sizeDelta = new Vector2(lyricPanelWidth * 1.45f, 0f);
        RawImage shadeImage = shade.GetComponent<RawImage>();
        shadeImage.texture = CreateFadeTexture();
        shadeImage.color = panelTint;
        shadeImage.raycastTarget = false;

        // 패널 위쪽: 작은 머리말, 곡 이름, 가는 선
        Text caption = CreateText("Caption", panelRoot, "NOW PLAYING", 18, accentColor, TextAnchor.LowerLeft);
        PlaceTop(caption.rectTransform, 44f, 26f);
        songTitle = CreateText("SongTitle", panelRoot, "", 34, Color.white, TextAnchor.LowerLeft);
        PlaceTop(songTitle.rectTransform, 72f, 46f);
        RectTransform rule = CreateRect("Rule", panelRoot, typeof(Image));
        PlaceTop(rule, headerHeight - 14f, 2f);
        rule.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.16f);
        rule.GetComponent<Image>().raycastTarget = false;

        // 넘치는 가사는 RectMask2D로 가리고, 위아래 끝은 흐리게 사라지게 한다
        panel = CreateRect("LyricMask", panelRoot, typeof(RectMask2D));
        panel.anchorMin = Vector2.zero;
        panel.anchorMax = Vector2.one;
        panel.offsetMin = new Vector2(0f, 20f);
        panel.offsetMax = new Vector2(0f, -headerHeight);
        panel.GetComponent<RectMask2D>().softness = new Vector2Int(0, 70);

        content = CreateRect("Lyrics", panel);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);

        marker = CreateRect("Marker", content, typeof(Image));
        marker.anchorMin = marker.anchorMax = new Vector2(0f, 1f);
        marker.sizeDelta = new Vector2(6f, lyricLineHeight * 0.56f);
        marker.anchoredPosition = new Vector2(lyricPadding - 18f, 0f);
        Image markerImage = marker.GetComponent<Image>();
        SetSliced(markerImage, roundedSprite, 13f);
        markerImage.color = accentColor;
        markerImage.raycastTarget = false;
    }

    // 화면 아래 끝의 노래 진행 막대
    private void BuildProgress()
    {
        RectTransform track = CreateRect("Progress", canvas, typeof(Image));
        track.anchorMin = new Vector2(0f, 0f);
        track.anchorMax = new Vector2(1f, 0f);
        track.pivot = new Vector2(0.5f, 0f);
        track.sizeDelta = new Vector2(0f, 5f);
        track.anchoredPosition = Vector2.zero;
        track.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.1f);
        track.GetComponent<Image>().raycastTarget = false;

        progressFill = CreateRect("Fill", track, typeof(Image));
        progressFill.anchorMin = Vector2.zero;
        progressFill.anchorMax = new Vector2(0f, 1f);
        progressFill.sizeDelta = Vector2.zero;
        progressFill.GetComponent<Image>().color = accentColor;
        progressFill.GetComponent<Image>().raycastTarget = false;
    }

    // 화면 오른쪽 위의 곡 선택으로 돌아가는 버튼, 오른쪽 아래의 조작 안내
    private void BuildBackButton()
    {
        RectTransform button = CreateRect("Back", canvas, typeof(Image));
        button.anchorMin = button.anchorMax = button.pivot = new Vector2(1f, 1f);
        button.sizeDelta = new Vector2(168f, 56f);
        button.anchoredPosition = new Vector2(-36f, -32f);
        Image fill = button.GetComponent<Image>();
        SetSliced(fill, roundedSprite, 1.45f);
        fill.color = buttonFill;

        RectTransform borderRect = CreateRect("Border", button, typeof(Image));
        Stretch(borderRect);
        Image border = borderRect.GetComponent<Image>();
        SetSliced(border, borderSprite, 1.45f);
        border.color = buttonBorder;

        Text label = CreateText("Label", button, "곡 선택", 24, Color.white, TextAnchor.MiddleCenter);
        Stretch(label.rectTransform);
        backButton = new SongButton { rect = button, fill = fill, border = border };

        Text hintText = CreateText("Hint", canvas, "방향키 좌우 · A / D  시점 회전     Esc  곡 선택", 18, new Color(1f, 1f, 1f, 0.38f), TextAnchor.LowerRight);
        hint = hintText.rectTransform;
        hint.anchorMin = hint.anchorMax = hint.pivot = new Vector2(1f, 0f);
        hint.sizeDelta = new Vector2(700f, 30f);
        hint.anchoredPosition = new Vector2(-36f, 24f);
    }

    private void BuildLines()
    {
        foreach (Prompt prompt in promptManager.Prompts)
        {
            if (prompt == null || string.IsNullOrWhiteSpace(prompt.lyric)) continue;

            Text text = CreateText($"Lyric_{prompt.beat}", content, prompt.lyric.Trim(), lyricFontSize, upcomingColor, TextAnchor.MiddleLeft);
            // 왼쪽 가운데를 기준으로 커지고 작아진다
            RectTransform rect = text.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 0.5f);
            rect.sizeDelta = new Vector2(lyricPanelWidth - lyricPadding, lyricLineHeight);
            rect.anchoredPosition = new Vector2(lyricPadding, -lyricPadding - (lines.Count + 0.5f) * lyricLineHeight);
            rect.localScale = new Vector3(idleScale, idleScale, 1f);

            lines.Add(new LyricLine { beat = prompt.beat, rect = rect, text = text });
        }

        content.sizeDelta = new Vector2(0f, lines.Count * lyricLineHeight + lyricPadding * 2f);
    }

    private IEnumerator FadeIn(CanvasGroup group)
    {
        for (float time = 0f; time < fadeTime; time += Time.unscaledDeltaTime)
        {
            group.alpha = time / fadeTime;
            yield return null;
        }
        group.alpha = 1f;
    }

    private IEnumerator FadeOut(CanvasGroup group)
    {
        for (float time = 0f; time < fadeTime; time += Time.unscaledDeltaTime)
        {
            group.alpha = 1f - time / fadeTime;
            yield return null;
        }
        Destroy(group.gameObject);
    }

    // 폴더 이름(LookOutTheWindow)을 읽기 좋게 띄어 쓴다(Look Out The Window)
    private static string DisplayName(string name)
    {
        StringBuilder builder = new StringBuilder();
        for (int i = 0; i < name.Length; i++)
        {
            if (i > 0 && char.IsUpper(name[i]) && char.IsLower(name[i - 1]))
                builder.Append(' ');
            builder.Append(name[i]);
        }
        return builder.ToString();
    }

    // parent 가운데에 붙은 RectTransform
    private static RectTransform CreateRect(string name, Transform parent, params System.Type[] components)
    {
        GameObject gameObject = new GameObject(name, typeof(RectTransform));
        foreach (System.Type component in components)
            gameObject.AddComponent(component);
        RectTransform rect = gameObject.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        return rect;
    }

    private Text CreateText(string name, Transform parent, string label, int size, Color color, TextAnchor alignment)
    {
        RectTransform rect = CreateRect(name, parent, typeof(Text));
        Text text = rect.GetComponent<Text>();
        text.font = font;
        text.fontSize = size;
        text.alignment = alignment;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
        text.color = color;
        text.text = label;
        return text;
    }

    // parent를 가득 채운다. left, right는 안쪽 여백
    private static void Stretch(RectTransform rect, float left = 0f, float right = 0f)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(left, 0f);
        rect.offsetMax = new Vector2(-right, 0f);
    }

    // 패널 위에서 top만큼 내려온 곳에 높이 height로 가로를 채운다
    private void PlaceTop(RectTransform rect, float top, float height)
    {
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.offsetMin = new Vector2(lyricPadding, -top - height);
        rect.offsetMax = new Vector2(-lyricPadding * 0.5f, -top);
    }

    // multiplier가 클수록 모서리가 작아진다
    private static void SetSliced(Image image, Sprite sprite, float multiplier)
    {
        image.sprite = sprite;
        image.type = Image.Type.Sliced;
        image.pixelsPerUnitMultiplier = multiplier;
        image.raycastTarget = false;
    }

    // 모서리가 둥근 사각형(9-slice). thickness가 0보다 크면 그 두께의 테두리만 그린다
    private static Sprite CreateRoundedSprite(float thickness)
    {
        const int size = 96;
        const float radius = 40f;
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
        };
        float half = size * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                // 둥근 사각형 가장자리까지의 거리(안쪽이 음수)
                Vector2 q = new Vector2(Mathf.Abs(x + 0.5f - half), Mathf.Abs(y + 0.5f - half)) - new Vector2(half - radius, half - radius);
                float distance = Vector2.Max(q, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - radius;
                float alpha = Mathf.Clamp01(0.5f - distance);
                if (thickness > 0f)
                    alpha *= Mathf.Clamp01(0.5f + distance + thickness);
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }
        texture.Apply();
        Vector4 border = new Vector4(radius, radius, radius, radius);
        return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
    }

    // 왼쪽은 불투명, 오른쪽으로 갈수록 투명한 가로 그라데이션
    private static Texture2D CreateFadeTexture()
    {
        const int width = 128;
        Texture2D texture = new Texture2D(width, 1, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
        };
        for (int x = 0; x < width; x++)
        {
            float t = x / (width - 1f);
            // 가사가 있는 왼쪽 절반은 진하게 두고 그 뒤로 서서히 사라진다
            texture.SetPixel(x, 0, new Color(1f, 1f, 1f, 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 1f, t))));
        }
        texture.Apply();
        return texture;
    }
}
