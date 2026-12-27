using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>Displays the betting interface and submits a local player's wager for the active round.</summary>
public class BettingScreenUI : MonoBehaviour
{
    [Header("Main Panel")]
    [SerializeField] private GameObject bettingPanelRoot;

    [Header("Header UI")]
    [SerializeField] private TextMeshProUGUI headerTitleText;
    [SerializeField] private TextMeshProUGUI myFishTopRightText;
    [SerializeField] private TextMeshProUGUI lastRoundDeltaText;

    [Header("Left Candidate List (Up to 8 Players or 2 Teams)")]
    [SerializeField] private Transform candidatesContainer;
    [SerializeField] private BetCandidateRowUI candidateRowPrefab;
    [SerializeField] private Sprite defaultPenguinSprite;
    [SerializeField] private Sprite teamASprite;
    [SerializeField] private Sprite teamBSprite;

    [Header("Right Box (Next Minigame Preview & Description)")]
    [SerializeField] private Image nextMinigameImage;
    [SerializeField] private TextMeshProUGUI nextMinigameDescriptionText;

    [Header("Bottom Bet Amount Slider")]
    [SerializeField] private Slider betAmountSlider;
    [SerializeField] private TextMeshProUGUI minBetLabelText;
    [SerializeField] private TextMeshProUGUI maxBetLabelText;
    [SerializeField] private TextMeshProUGUI currentBetValueText;
    [SerializeField] private int minimumBetAmount = 20;
    [SerializeField] private int betStep = 5;

    [Header("Confirmation")]
    [SerializeField] private Button confirmBetButton;
    [SerializeField] private TextMeshProUGUI readyCounterText;

    private readonly List<BetCandidateRowUI> spawnedRows = new List<BetCandidateRowUI>();
    private ulong selectedTargetId;
    private int currentBetAmount;
    private bool hasSubmittedBet;

    /// <summary>Configures UI listeners, subscribes to tournament updates, and initializes panel visibility.</summary>
    private void Start()
    {
        if (betAmountSlider != null)
        {
            betAmountSlider.wholeNumbers = true;
            betAmountSlider.onValueChanged.AddListener(OnSliderValueChanged);
        }

        if (confirmBetButton != null)
        {
            confirmBetButton.onClick.AddListener(OnConfirmButtonClicked);
        }

        if (TournamentBettingManager.Instance != null)
        {
            TournamentBettingManager.Instance.OnPlayersDataUpdated += RefreshAll;
            TournamentBettingManager.Instance.IsBettingPhaseActive.OnValueChanged += OnBettingPhaseChanged;
            TournamentBettingManager.Instance.ActiveCatalogIndex.OnValueChanged += OnCatalogIndexChanged;
            TournamentBettingManager.Instance.CurrentBettingMode.OnValueChanged += OnBettingModeChanged;

            OnBettingPhaseChanged(false, TournamentBettingManager.Instance.IsBettingPhaseActive.Value);
        }
        else if (bettingPanelRoot != null)
        {
            bettingPanelRoot.SetActive(false);
        }
    }

    /// <summary>Removes tournament event listeners when the betting screen is destroyed.</summary>
    private void OnDestroy()
    {
        if (TournamentBettingManager.Instance != null)
        {
            TournamentBettingManager.Instance.OnPlayersDataUpdated -= RefreshAll;
            TournamentBettingManager.Instance.IsBettingPhaseActive.OnValueChanged -= OnBettingPhaseChanged;
            TournamentBettingManager.Instance.ActiveCatalogIndex.OnValueChanged -= OnCatalogIndexChanged;
            TournamentBettingManager.Instance.CurrentBettingMode.OnValueChanged -= OnBettingModeChanged;
        }
    }

    /// <summary>Refreshes the visible betting screen after the active catalog entry changes.</summary>
    /// <param name="previous">The previously active catalog index.</param>
    /// <param name="current">The newly active catalog index.</param>
    private void OnCatalogIndexChanged(int previous, int current)
    {
        if (bettingPanelRoot != null && bettingPanelRoot.activeSelf)
        {
            RefreshAll();
        }
    }

    /// <summary>Rebuilds and refreshes the candidate list when the betting mode changes while visible.</summary>
    /// <param name="previous">The previously active betting mode.</param>
    /// <param name="current">The newly active betting mode.</param>
    private void OnBettingModeChanged(BettingMode previous, BettingMode current)
    {
        if (bettingPanelRoot != null && bettingPanelRoot.activeSelf)
        {
            RebuildCandidatesList();
            RefreshAll();
        }
    }

    /// <summary>Shows or hides the betting panel and initializes its controls when betting becomes active.</summary>
    /// <param name="previous">Whether the betting phase was active before the change.</param>
    /// <param name="isActive">Whether the betting phase is now active.</param>
    private void OnBettingPhaseChanged(bool previous, bool isActive)
    {
        if (bettingPanelRoot != null)
        {
            bettingPanelRoot.SetActive(isActive);
        }

        if (isActive)
        {
            hasSubmittedBet = false;
            if (confirmBetButton != null) confirmBetButton.interactable = true;
            if (betAmountSlider != null) betAmountSlider.interactable = true;

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            EnforceMandatoryTargetSelection(resetSpectatorDefault: true);
            RebuildCandidatesList();
            SetupSliderRange();
            RefreshAll();
        }
    }

    /// <summary>
    /// Returns true only when the local player is an odd-player-out Spectator in a Team minigame.
    /// Active participants must always bet on themselves (Individual) or their own team (Team).
    /// </summary>
    /// <returns><see langword="true"/> when the local player may choose a betting target.</returns>
    private bool CanLocalPlayerChooseTarget()
    {
        var mgr = TournamentBettingManager.Instance;
        if (mgr == null || NetworkManager.Singleton == null) return false;

        if (mgr.CurrentBettingMode.Value == BettingMode.Team &&
            mgr.TryGetPlayerData(NetworkManager.Singleton.LocalClientId, out var myData))
        {
            return myData.AssignedTeam == 0;
        }

        return false;
    }

    /// <summary>
    /// Locks selectedTargetId to the local player (Individual) or their assigned team (Team),
    /// unless they are a Spectator in a Team match.
    /// </summary>
    /// <param name="resetSpectatorDefault">Whether a spectator's selection should be reset to Team A.</param>
    private void EnforceMandatoryTargetSelection(bool resetSpectatorDefault = false)
    {
        var mgr = TournamentBettingManager.Instance;
        if (mgr == null || NetworkManager.Singleton == null) return;

        ulong localId = NetworkManager.Singleton.LocalClientId;
        if (!mgr.TryGetPlayerData(localId, out var myData)) return;

        if (mgr.CurrentBettingMode.Value == BettingMode.Team)
        {
            if (myData.AssignedTeam == 1)
            {
                selectedTargetId = 1UL;
            }
            else if (myData.AssignedTeam == 2)
            {
                selectedTargetId = 2UL;
            }
            else if (resetSpectatorDefault || (selectedTargetId != 1UL && selectedTargetId != 2UL))
            {
                // Spectator defaults to Team A (1) and can freely switch to Team B (2)
                selectedTargetId = 1UL;
            }
        }
        else
        {
            // Individual minigame: must always bet on yourself
            selectedTargetId = localId;
        }
    }

    /// <summary>Recreates the candidate rows for the current player or team betting mode.</summary>
    private void RebuildCandidatesList()
    {
        foreach (var row in spawnedRows)
        {
            if (row != null) Destroy(row.gameObject);
        }
        spawnedRows.Clear();

        var mgr = TournamentBettingManager.Instance;
        if (mgr == null || candidateRowPrefab == null || candidatesContainer == null) return;

        bool canChoose = CanLocalPlayerChooseTarget();

        if (mgr.CurrentBettingMode.Value == BettingMode.Team)
        {
            string teamAMembers = BuildTeamMemberNames(1);
            string teamBMembers = BuildTeamMemberNames(2);

            BetCandidateRowUI rowA = Instantiate(candidateRowPrefab, candidatesContainer);
            rowA.SetupTeamRow(1UL, "TEAM A", teamAMembers, teamASprite != null ? teamASprite : defaultPenguinSprite, OnCandidateSelected);
            spawnedRows.Add(rowA);

            BetCandidateRowUI rowB = Instantiate(candidateRowPrefab, candidatesContainer);
            rowB.SetupTeamRow(2UL, "TEAM B", teamBMembers, teamBSprite != null ? teamBSprite : defaultPenguinSprite, OnCandidateSelected);
            spawnedRows.Add(rowB);
        }
        else
        {
            int count = Mathf.Min(mgr.PlayersData.Count, 8);
            for (int i = 0; i < count; i++)
            {
                var p = mgr.PlayersData[i];
                BetCandidateRowUI row = Instantiate(candidateRowPrefab, candidatesContainer);
                row.SetupIndividualRow(p.ClientId, p.PlayerName.ToString(), p.FishCount, defaultPenguinSprite, OnCandidateSelected);
                spawnedRows.Add(row);
            }
        }

        // Disable button clickability on rows when the player is locked to themselves or their own team
        foreach (var row in spawnedRows)
        {
            if (row != null && row.TryGetComponent<Button>(out var btn))
            {
                btn.interactable = canChoose;
            }
        }

        UpdateSelectionVisuals();
    }

    /// <summary>Builds a comma-separated list of names assigned to the requested team.</summary>
    /// <param name="teamId">The team identifier whose player names should be collected.</param>
    /// <returns>The team's player names, or a fallback label when the team has no members.</returns>
    private string BuildTeamMemberNames(byte teamId)
    {
        var mgr = TournamentBettingManager.Instance;
        if (mgr == null) return "";

        List<string> names = new List<string>();
        for (int i = 0; i < mgr.PlayersData.Count; i++)
        {
            if (mgr.PlayersData[i].AssignedTeam == teamId)
            {
                names.Add(mgr.PlayersData[i].PlayerName.ToString());
            }
        }
        return names.Count > 0 ? string.Join(", ", names) : "Without players";
    }

    /// <summary>Selects a candidate as the betting target when target selection is allowed.</summary>
    /// <param name="targetId">The player or team identifier selected by the user.</param>
    private void OnCandidateSelected(ulong targetId)
    {
        if (hasSubmittedBet || !CanLocalPlayerChooseTarget()) return;

        selectedTargetId = targetId;
        UpdateSelectionVisuals();
        UpdateBetSummaryLabel();
    }

    /// <summary>Updates each candidate row to reflect the currently selected target.</summary>
    private void UpdateSelectionVisuals()
    {
        foreach (var row in spawnedRows)
        {
            if (row != null)
            {
                row.SetSelected(row.TargetId == selectedTargetId);
            }
        }
    }

    /// <summary>Displays the currently selected wager amount.</summary>
    private void UpdateBetSummaryLabel()
    {
        if (currentBetValueText == null) return;
        currentBetValueText.text = $"{currentBetAmount} fish";
    }

    /// <summary>Configures the wager slider and labels using the local player's available fish balance.</summary>
    private void SetupSliderRange()
    {
        var mgr = TournamentBettingManager.Instance;
        if (mgr == null || betAmountSlider == null || NetworkManager.Singleton == null) return;

        ulong localId = NetworkManager.Singleton.LocalClientId;
        if (!mgr.TryGetPlayerData(localId, out var myData)) return;

        int maxFish = Mathf.Max(0, myData.FishCount);
        int effectiveMin = Mathf.Min(minimumBetAmount, maxFish);

        betAmountSlider.minValue = effectiveMin;
        betAmountSlider.maxValue = maxFish;
        betAmountSlider.value = effectiveMin;
        currentBetAmount = effectiveMin;

        if (minBetLabelText != null) minBetLabelText.text = effectiveMin.ToString();
        if (maxBetLabelText != null) maxBetLabelText.text = maxFish.ToString();
        UpdateBetSummaryLabel();
    }

    /// <summary>Converts a slider value to a valid wager using the configured step size and slider limits.</summary>
    /// <param name="rawValue">The unrounded value reported by the wager slider.</param>
    private void OnSliderValueChanged(float rawValue)
    {
        int minVal = Mathf.RoundToInt(betAmountSlider.minValue);
        int maxVal = Mathf.RoundToInt(betAmountSlider.maxValue);

        if (betStep > 1)
        {
            int stepped = Mathf.RoundToInt(rawValue / betStep) * betStep;
            currentBetAmount = Mathf.Clamp(stepped, minVal, maxVal);
        }
        else
        {
            currentBetAmount = Mathf.Clamp(Mathf.RoundToInt(rawValue), minVal, maxVal);
        }

        UpdateBetSummaryLabel();
    }

    /// <summary>Locks the betting controls and submits the selected target and wager to the manager.</summary>
    private void OnConfirmButtonClicked()
    {
        if (hasSubmittedBet || TournamentBettingManager.Instance == null) return;

        EnforceMandatoryTargetSelection();

        hasSubmittedBet = true;
        if (confirmBetButton != null) confirmBetButton.interactable = false;
        if (betAmountSlider != null) betAmountSlider.interactable = false;

        foreach (var row in spawnedRows)
        {
            if (row != null && row.TryGetComponent<Button>(out var btn))
            {
                btn.interactable = false;
            }
        }

        TournamentBettingManager.Instance.SubmitBetAndReadyRpc(selectedTargetId, currentBetAmount);
    }

    /// <summary>Refreshes candidate rows, balance, round result, minigame details, and ready-player count.</summary>
    private void RefreshAll()
    {
        var mgr = TournamentBettingManager.Instance;
        if (mgr == null || bettingPanelRoot == null || !bettingPanelRoot.activeSelf) return;

        EnforceMandatoryTargetSelection();
        RebuildCandidatesList();
        UpdateBetSummaryLabel();

        if (NetworkManager.Singleton != null &&
            mgr.TryGetPlayerData(NetworkManager.Singleton.LocalClientId, out var myData))
        {
            if (myFishTopRightText != null) myFishTopRightText.text = myData.FishCount.ToString();

            if (lastRoundDeltaText != null)
            {
                if (myData.LastFishDelta > 0)
                {
                    lastRoundDeltaText.text = $"+{myData.LastFishDelta}";
                    lastRoundDeltaText.color = Color.green;
                }
                else if (myData.LastFishDelta < 0)
                {
                    lastRoundDeltaText.text = $"{myData.LastFishDelta}";
                    lastRoundDeltaText.color = Color.red;
                }
                else
                {
                    lastRoundDeltaText.text = "";
                }
            }

            if (headerTitleText != null)
            {
                bool isSpectatorInTeamMatch = (mgr.CurrentBettingMode.Value == BettingMode.Team && myData.AssignedTeam == 0);
                headerTitleText.text = isSpectatorInTeamMatch
                    ? "You are a spectator in this round: BET ON THE BEST TEAM!"
                    : "BET TO CATCH MORE FISH";
            }
        }

        MinigameCatalogEntry info = mgr.GetCurrentMinigameInfo();
        if (info != null)
        {
            if (nextMinigameImage != null && info.previewImage != null)
            {
                nextMinigameImage.sprite = info.previewImage;
            }
            if (nextMinigameDescriptionText != null)
            {
                nextMinigameDescriptionText.text = info.description;
            }
        }

        int readyCount = 0;
        for (int i = 0; i < mgr.PlayersData.Count; i++)
        {
            if (mgr.PlayersData[i].IsReady) readyCount++;
        }

        if (readyCounterText != null)
        {
            readyCounterText.text = $"READY: {readyCount}/{mgr.PlayersData.Count}";
        }
    }
}