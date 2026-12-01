using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class BetCandidateRowUI : MonoBehaviour
{
    [Header("Row UI References")]
    [SerializeField] private Button rowSelectButton;
    [SerializeField] private Image rowBackgroundImage;          // Background card image of the row
    [SerializeField] private Image selectionBorderImage;        // Frame around the avatar
    [SerializeField] private Image avatarImage;
    [SerializeField] private TextMeshProUGUI nameText;          // e.g. "JUGADOR A" or "EQUIPO A"
    [SerializeField] private TextMeshProUGUI teamMembersText;   // Displayed below nameText in Team mode
    [SerializeField] private TextMeshProUGUI infoOrFishText;    // Fish count displayed on the right in Individual mode
    [SerializeField] private GameObject fishIconObject;         // Fish icon (shown in Individual mode)
    [SerializeField] private GameObject selectedBadgeObject;    // Optional checkmark/badge shown only when selected

    [Header("Row Layout Sizing")]
    [SerializeField] private float individualRowHeight = 64f;
    [SerializeField] private float teamRowHeight = 104f;
    [SerializeField] private float teamTitleOffsetY = 22f;

    [Header("Visual Highlight Colors")]
    [SerializeField] private Color normalBackgroundColor = new Color(0.12f, 0.12f, 0.15f, 1f);
    [SerializeField] private Color selectedBackgroundColor = new Color(0.92f, 0.38f, 0.06f, 1f); // Vibrant orange
    [SerializeField] private Color normalNameColor = Color.white;
    [SerializeField] private Color selectedNameColor = Color.white;
    [SerializeField] private Color normalMembersColor = new Color(0.82f, 0.82f, 0.85f, 1f);
    [SerializeField] private Color selectedMembersColor = Color.white;

    private ulong targetId;
    private Action<ulong> onRowClicked;

    public ulong TargetId => targetId;

    private void Awake()
    {
        if (rowBackgroundImage == null)
        {
            rowBackgroundImage = GetComponent<Image>();
        }

        if (rowSelectButton != null)
        {
            rowSelectButton.onClick.AddListener(() => onRowClicked?.Invoke(targetId));
        }
    }

    public void SetupIndividualRow(ulong clientId, string playerName, int fishCount, Sprite avatarSprite, Action<ulong> callback)
    {
        targetId = clientId;
        onRowClicked = callback;

        SetRowHeight(individualRowHeight);

        if (avatarImage != null && avatarSprite != null) avatarImage.sprite = avatarSprite;

        if (nameText != null)
        {
            nameText.text = playerName;
            SetRectPosY(nameText.rectTransform, 0f);
        }

        if (teamMembersText != null)
        {
            teamMembersText.gameObject.SetActive(false);
        }

        if (infoOrFishText != null)
        {
            infoOrFishText.gameObject.SetActive(true);
            infoOrFishText.text = fishCount.ToString();
        }

        if (fishIconObject != null) fishIconObject.SetActive(true);
    }

    public void SetupTeamRow(ulong teamId, string teamTitle, string memberNames, Sprite teamSprite, Action<ulong> callback)
    {
        targetId = teamId;
        onRowClicked = callback;

        SetRowHeight(teamRowHeight);

        if (avatarImage != null && teamSprite != null) avatarImage.sprite = teamSprite;

        if (nameText != null)
        {
            nameText.text = teamTitle;
            SetRectPosY(nameText.rectTransform, teamTitleOffsetY);
        }

        if (teamMembersText != null)
        {
            teamMembersText.gameObject.SetActive(true);
            teamMembersText.text = memberNames;
        }

        if (infoOrFishText != null)
        {
            // Fallback to infoOrFishText only if teamMembersText was not assigned in Inspector
            bool useFallback = (teamMembersText == null);
            infoOrFishText.gameObject.SetActive(useFallback);
            if (useFallback) infoOrFishText.text = memberNames;
        }

        if (fishIconObject != null) fishIconObject.SetActive(false);
    }

    public void SetSelected(bool isSelected)
    {
        if (rowBackgroundImage != null)
        {
            rowBackgroundImage.color = isSelected ? selectedBackgroundColor : normalBackgroundColor;
        }

        if (selectionBorderImage != null)
        {
            selectionBorderImage.enabled = isSelected;
        }

        if (selectedBadgeObject != null)
        {
            selectedBadgeObject.SetActive(isSelected);
        }

        if (nameText != null)
        {
            nameText.color = isSelected ? selectedNameColor : normalNameColor;
            nameText.fontStyle = isSelected ? FontStyles.Bold : FontStyles.Normal;
        }

        if (teamMembersText != null)
        {
            teamMembersText.color = isSelected ? selectedMembersColor : normalMembersColor;
        }

        if (infoOrFishText != null)
        {
            infoOrFishText.color = isSelected ? selectedNameColor : normalNameColor;
        }

        // Slightly scale up the selected row so it clearly stands out
        transform.localScale = isSelected ? new Vector3(1.03f, 1.03f, 1f) : Vector3.one;
    }

    private void SetRowHeight(float height)
    {
        if (transform is RectTransform rect)
        {
            rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
        }
    }

    private void SetRectPosY(RectTransform rect, float posY)
    {
        if (rect == null) return;
        Vector2 pos = rect.anchoredPosition;
        pos.y = posY;
        rect.anchoredPosition = pos;
    }
}