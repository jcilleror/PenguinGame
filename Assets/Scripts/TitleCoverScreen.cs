using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using TMPro;

/// <summary>Displays the initial cover screen and dismisses it after eligible keyboard, mouse, or gamepad input.</summary>
public class TitleCoverScreen : MonoBehaviour
{
    [Header("Cover UI References")]
    [SerializeField] private GameObject coverPanelRoot;
    [SerializeField] private Image coverArtworkImage;
    [SerializeField] private CanvasGroup coverCanvasGroup;
    [SerializeField] private TextMeshProUGUI pressAnyKeyText;

    [Header("Sorting & Fullscreen")]
    [SerializeField] private int coverSortingOrder = 30000;
    [SerializeField] private bool stretchFullScreen = true;

    [Header("Transition Settings")]
    [SerializeField] private float initialInputDelay = 0.35f;
    [SerializeField] private float fadeOutDuration = 0.45f;
    [SerializeField] private float promptPulseSpeed = 2.5f;

    private static bool hasDismissedCoverThisSession = false;
    private float spawnTime;
    private bool isDismissing = false;

    /// <summary>Resolves the cover root and ensures it has a canvas group for fade and input handling.</summary>
    private void Awake()
    {
        if (coverPanelRoot == null)
        {
            coverPanelRoot = gameObject;
        }

        if (coverCanvasGroup == null)
        {
            coverCanvasGroup = coverPanelRoot.GetComponent<CanvasGroup>();
            if (coverCanvasGroup == null)
            {
                coverCanvasGroup = coverPanelRoot.AddComponent<CanvasGroup>();
            }
        }
    }

    /// <summary>Initializes the cover display, starts scene music, and records the time input may be accepted.</summary>
    private void Start()
    {
        if (hasDismissedCoverThisSession)
        {
            coverPanelRoot.SetActive(false);
            return;
        }

        coverPanelRoot.SetActive(true);
        ForceFullscreenAndFront();

        coverCanvasGroup.alpha = 1f;
        coverCanvasGroup.blocksRaycasts = true;
        coverCanvasGroup.interactable = true;

        // Ensure ambient music starts immediately while viewing the cover image
        if (SceneMusicManager.Instance != null)
        {
            SceneMusicManager.Instance.ApplyMusicForScene(SceneManager.GetActiveScene().name);
        }

        spawnTime = Time.unscaledTime;
    }

    /// <summary>
    /// Stretches the cover artwork to fill 100% of the screen and renders it above all Lobby panels.
    /// </summary>
    /// <summary>Configures the cover canvas to fill the screen and render above other lobby panels.</summary>
    private void ForceFullscreenAndFront()
    {
        coverPanelRoot.transform.SetAsLastSibling();

        Canvas overrideCanvas = coverPanelRoot.GetComponent<Canvas>();
        if (overrideCanvas == null)
        {
            overrideCanvas = coverPanelRoot.AddComponent<Canvas>();
        }
        overrideCanvas.overrideSorting = true;
        overrideCanvas.sortingOrder = coverSortingOrder;

        if (coverPanelRoot.GetComponent<GraphicRaycaster>() == null)
        {
            coverPanelRoot.AddComponent<GraphicRaycaster>();
        }

        if (coverPanelRoot.transform is RectTransform rootRect)
        {
            StretchRectTransform(rootRect);
        }

        Image rootImage = coverPanelRoot.GetComponent<Image>();
        if (rootImage != null)
        {
            if (rootImage.sprite != null)
            {
                rootImage.color = Color.white;
                if (stretchFullScreen) rootImage.preserveAspect = false;
            }
            else
            {
                rootImage.color = new Color(0.04f, 0.12f, 0.21f, 1f);
            }
        }

        if (coverArtworkImage == null)
        {
            Image[] childImages = coverPanelRoot.GetComponentsInChildren<Image>(true);
            for (int i = 0; i < childImages.Length; i++)
            {
                if (childImages[i] != rootImage && childImages[i].sprite != null)
                {
                    coverArtworkImage = childImages[i];
                    break;
                }
            }
        }

        if (coverArtworkImage != null)
        {
            coverArtworkImage.color = Color.white;
            if (stretchFullScreen)
            {
                coverArtworkImage.preserveAspect = false;
                StretchRectTransform(coverArtworkImage.rectTransform);
            }
        }
    }

    /// <summary>Sets a rect transform to stretch across its parent without offsets or scale.</summary>
    /// <param name="rect">The rect transform to stretch.</param>
    private void StretchRectTransform(RectTransform rect)
    {
        if (rect == null) return;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        rect.localScale = Vector3.one;
    }

    /// <summary>Animates the prompt and begins dismissing the cover after eligible input.</summary>
    private void Update()
    {
        if (hasDismissedCoverThisSession || isDismissing || !coverPanelRoot.activeSelf)
        {
            return;
        }

        AnimatePromptText();

        if (Time.unscaledTime - spawnTime < initialInputDelay)
        {
            return;
        }

        if (WasAnyButtonPressedThisFrame())
        {
            StartCoroutine(DismissCoverRoutine());
        }
    }

    /// <summary>Applies a pulsing alpha animation to the press-any-key prompt, if assigned.</summary>
    private void AnimatePromptText()
    {
        if (pressAnyKeyText == null) return;

        float alpha = Mathf.Lerp(0.35f, 1f, (Mathf.Sin(Time.unscaledTime * promptPulseSpeed) + 1f) * 0.5f);
        Color c = pressAnyKeyText.color;
        c.a = alpha;
        pressAnyKeyText.color = c;
    }

    /// <summary>Checks whether a keyboard key, mouse button, or non-synthetic gamepad button was pressed this frame.</summary>
    /// <returns><see langword="true"/> if a supported button was pressed; otherwise, <see langword="false"/>.</returns>
    private bool WasAnyButtonPressedThisFrame()
    {
        if (Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame)
        {
            return true;
        }

        if (Mouse.current != null &&
            (Mouse.current.leftButton.wasPressedThisFrame ||
             Mouse.current.rightButton.wasPressedThisFrame ||
             Mouse.current.middleButton.wasPressedThisFrame))
        {
            return true;
        }

        if (Gamepad.current != null)
        {
            foreach (InputControl control in Gamepad.current.allControls)
            {
                if (control is ButtonControl button && !button.synthetic && button.wasPressedThisFrame)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Fades out the cover panel, then disables it for the remainder of the session.</summary>
    /// <returns>An enumerator that yields during the configured fade-out transition.</returns>
    private IEnumerator DismissCoverRoutine()
    {
        isDismissing = true;
        hasDismissedCoverThisSession = true;
        coverCanvasGroup.blocksRaycasts = false;

        if (fadeOutDuration > 0f)
        {
            float elapsed = 0f;
            while (elapsed < fadeOutDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                coverCanvasGroup.alpha = Mathf.Clamp01(1f - (elapsed / fadeOutDuration));
                yield return null;
            }
        }

        coverPanelRoot.SetActive(false);
    }
}