using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using GatherBuddy.Crafting;
using GatherBuddy.RebornUI;
using Lumina.Excel.Sheets;
using RebornMaterial;
using System;
using System.Collections.Generic;
using System.Numerics;

namespace GatherBuddy.Gui;

public class CraftingStatusWindow : M3PanelWindow
{
    private static readonly Vector2 DefaultSize = new(380f, 380f);

    private new static readonly WindowSizeConstraints DefaultConstraints = new()
    {
        MinimumSize = new Vector2(320f, 240f),
        MaximumSize = new Vector2(640f, 720f),
    };

    private static readonly M3WindowAction[] StatusWindowActions =
    [
        new("##craft_open_vulcan", FontAwesomeIcon.Hammer, "Open Vulcan"),
    ];

    private CraftingQueueProcessor? _queueProcessor;
    private IReadOnlyList<CraftingListItem>? _cachedEstimateQueue = null;
    private CraftingListConsumableSettings? _cachedEstimateConsumables = null;
    private long[] _cachedRemainingEstimatesByIndex = [];
    private int _cachedEstimateQueueCount = -1;
    private int _cachedEstimateActionDelayMs = -1;

    public CraftingStatusWindow()
        : base("Crafting Status###GatherBuddyCraftingStatus", "GBR - Crafting Status", DefaultSize, DefaultConstraints)
    {
        IsOpen = false;
        RespectCloseHotkey = true;
    }

    protected override string Title
        => "Crafting Status";

    protected override M3WindowAction[] WindowActions => StatusWindowActions;

    protected override (string Text, Vector4? Color) Status
    {
        get
        {
            if (_queueProcessor == null)
            {
                return (string.Empty, null);
            }

            var currentState = _queueProcessor.CurrentState;
            if (currentState == CraftingQueueProcessor.QueueState.Complete)
            {
                return ($"All {_queueProcessor.QueueCount} crafts complete", M3.Severity(M3Severity.Success));
            }

            var (stateLabel, stateTone, _) = DescribeState(currentState, _queueProcessor.Paused);
            return (stateLabel, stateTone);
        }
    }

    protected override void OnWindowAction(int index)
    {
        if (index == 0)
        {
            GatherBuddy.VulcanWindow?.RestoreWindow();
        }
    }

    public void SetQueueProcessor(CraftingQueueProcessor? processor)
    {
        _queueProcessor = processor;
        ResetRemainingEstimateCache();
        if (processor == null)
        {
            IsOpen = false;
            return;
        }

        OpenOrRestore();
    }

    public bool HasActiveQueue
        => _queueProcessor != null;

    public void OpenOrRestore()
    {
        if (_queueProcessor == null)
        {
            return;
        }

        OpenAndRestore();
    }

    public override bool DrawConditions()
    {
        return _queueProcessor != null && IsOpen;
    }

    protected override void DrawContents()
    {
        if (_queueProcessor == null)
        {
            return;
        }

        var currentState = _queueProcessor.CurrentState;
        var currentIndex = _queueProcessor.CurrentQueueIndex;
        var totalCount = _queueProcessor.QueueCount;
        var currentItem = _queueProcessor.CurrentRecipeItem;
        var complete = currentState == CraftingQueueProcessor.QueueState.Complete;
        var paused = _queueProcessor.Paused;

        var scale = M3.Scale;
        var (stateLabel, stateTone, stateIcon) = DescribeState(currentState, paused);

        if (complete)
        {
            M3Widgets.Banner("##craft_complete_banner", $"All {totalCount} crafts complete!", M3Severity.Success, FontAwesomeIcon.CheckCircle);
            ImGui.Dummy(new Vector2(0f, M3.Space2));
        }
        else if (paused && !string.IsNullOrWhiteSpace(_queueProcessor.PauseReason))
        {
            M3Widgets.Banner("##craft_pause_banner", _queueProcessor.PauseReason, M3Severity.Warning, FontAwesomeIcon.ExclamationTriangle);
            ImGui.Dummy(new Vector2(0f, M3.Space2));
        }

        var done = Math.Min(currentIndex + 1, totalCount);
        var fraction = complete ? 1f : totalCount > 0 ? Math.Clamp((float)currentIndex / totalCount, 0f, 1f) : 0f;

        using (M3Card.Begin("##craft_progress_card", accent: stateTone))
        {
            var cardAvail = MathF.Max(1f, ImGui.GetContentRegionAvail().X - M3Card.RightInset);
            var pillSize = M3Widgets.PillSize(stateLabel, stateIcon);
            float titleHeight;
            var rowOriginX = ImGui.GetCursorPosX();
            using (ImRaii.PushFont(M3.TitleMedium))
            {
                titleHeight = MathF.Max(ImGui.GetTextLineHeight(), pillSize.Y);
                Ui.RowText(complete ? $"All {totalCount} crafts done" : $"Craft {done} of {totalCount}", titleHeight);
            }

            if (cardAvail > pillSize.X + M3.Space2)
            {
                ImGui.SameLine();
                ImGui.SetCursorPosX(rowOriginX + cardAvail - pillSize.X);
                Ui.CenterInRow(titleHeight, pillSize.Y);
                M3Widgets.Pill("##craft_state", stateLabel, stateTone, stateIcon);
            }

            ImGui.Dummy(new Vector2(0f, M3.Space1));
            M3Widgets.LinearProgress(new Vector2(cardAvail, 6f * scale), fraction);

            if (!paused && IsBusyWaitState(currentState))
            {
                ImGui.Dummy(new Vector2(0f, M3.Space1));
                M3Widgets.LinearProgressIndeterminate(new Vector2(cardAvail, 3f * scale));
            }

            ImGui.Dummy(new Vector2(0f, M3.Space1));
            var pctText = $"{(int)MathF.Round(fraction * 100f)}%";
            M3Text.Draw(pctText, M3TextStyle.Muted);

            if (ShouldShowRemainingEstimate(currentState))
            {
                var remainingMs = GetRemainingEstimate(currentIndex);
                var etaText = $"~{CraftingTimeEstimator.FormatDuration(remainingMs)} left";
                var etaWidth = M3Text.Measure(etaText, M3TextStyle.Muted).X;
                var etaAvail = MathF.Max(0f, ImGui.GetContentRegionAvail().X - M3Card.RightInset);
                if (etaAvail > etaWidth + M3.Space2)
                {
                    ImGui.SameLine();
                    ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(0f, etaAvail - etaWidth));
                }

                M3Text.Draw(etaText, M3TextStyle.Muted);
                M3Tooltip.Hovered("Estimate based on the active craft path for each queue item. Macros, Standard Solver, and Progress Only are simulated, "
                  + "while Raphael uses cached solution length when available and falls back to a provisional default until ready. "
                  + "Excludes time spent gathering, repairing, or switching jobs.");
            }
            else if (!ShouldRetainRemainingEstimateCache(currentState))
            {
                ResetRemainingEstimateCache();
            }
        }

        if (!complete && currentItem != null)
        {
            var recipeSheet = Dalamud.GameData.GetExcelSheet<Recipe>();
            if (recipeSheet != null && recipeSheet.TryGetRow(currentItem.RecipeId, out var recipe))
            {
                var itemName = recipe.ItemResult.Value.Name.ExtractText();
                var itemIconId = recipe.ItemResult.Value.Icon;
                var jobName = GetCraftingJobName(recipe.CraftType.RowId);
                var (recipeCraft, recipeTotal) = GetCurrentRecipeCraftNumbers();
                var subtitle = BuildRecipeSubtitle(jobName, recipeCraft, recipeTotal);

                using (M3Card.Begin("##craft_recipe_card", "Current recipe", FontAwesomeIcon.Scroll, M3.AccentFor(1)))
                {
                    var iconSize = 36f * scale;
                    var iconMin = ImGui.GetCursorScreenPos();
                    var iconMax = iconMin + new Vector2(iconSize, iconSize);
                    ImGui.Dummy(new Vector2(iconSize, iconSize));

                    var drawList = ImGui.GetWindowDrawList();
                    var rounding = M3ActionIcon.Rounding(iconSize);
                    var texture = M3ActionIcon.GameIcon(itemIconId);
                    if (!M3ActionIcon.Image(drawList, texture, iconMin, iconMax, rounding))
                    {
                        M3ActionIcon.EmptySlot(drawList, iconMin, iconMax, rounding);
                    }
                    else
                    {
                        drawList.AddRect(iconMin, iconMax, M3.U32(M3.Scheme.OutlineVariant, 0.8f), rounding, ImDrawFlags.None, 1f * scale);
                    }

                    ImGui.SameLine(0f, M3.Space2);
                    using (ImRaii.Group())
                    {
                        M3Text.Draw(itemName, M3TextStyle.Body, true);
                        if (!string.IsNullOrEmpty(subtitle))
                        {
                            M3Text.Draw(subtitle, M3TextStyle.Muted);
                        }
                    }
                }
            }
        }

        using (M3Card.Begin("##craft_controls_card", "Controls", FontAwesomeIcon.SlidersH, M3.AccentFor(2)))
        {
            var availWidth = MathF.Max(1f, ImGui.GetContentRegionAvail().X - M3Card.RightInset);
            if (complete)
            {
                if (M3Widgets.Button("##craft_close", "Done", M3ButtonStyle.Filled, FontAwesomeIcon.Check, width: availWidth))
                {
                    IsOpen = false;
                    _queueProcessor = null;
                }
            }
            else
            {
                var buttonWidth = MathF.Max(64f * scale, (availWidth - M3.Space2) * 0.5f);
                if (paused)
                {
                    if (M3Widgets.Button("##craft_resume", "Resume", M3ButtonStyle.Filled, FontAwesomeIcon.Play, width: buttonWidth))
                    {
                        _queueProcessor.Resume();
                    }
                }
                else if (M3Widgets.Button("##craft_pause", "Pause", M3ButtonStyle.Tonal, FontAwesomeIcon.Pause, width: buttonWidth))
                {
                    _queueProcessor.Pause();
                }

                ImGui.SameLine(0f, M3.Space2);
                if (M3Widgets.Button("##craft_stop", "Stop", M3ButtonStyle.Danger, FontAwesomeIcon.Stop, width: buttonWidth, tooltip: "Stop the crafting queue."))
                {
                    CraftingGatherBridge.StopQueue();
                }

                M3Widgets.Divider(6f);

                M3Text.Draw("Action delay", M3TextStyle.Label);
                ImGui.SameLine(0f, M3.Space1);
                M3Widgets.HelpMarker("Delay between each crafting action.");

                var delay = GatherBuddy.Config.VulcanExecutionDelayMs;
                var gutter = M3Widgets.SliderValueGutter("1000 ms");
                var sliderWidth = MathF.Max(80f * scale, ImGui.GetContentRegionAvail().X - M3Card.RightInset - gutter);
                if (M3Widgets.SliderInt("##craft_action_delay", ref delay, 0, 1000, $"{delay} ms", sliderWidth))
                {
                    GatherBuddy.Config.VulcanExecutionDelayMs = Math.Clamp(delay, 0, 1000);
                    GatherBuddy.Config.Save();
                }
            }
        }
    }

    private static bool IsBusyWaitState(CraftingQueueProcessor.QueueState state)
        => state is CraftingQueueProcessor.QueueState.NavigatingToRetainerBell
            or CraftingQueueProcessor.QueueState.WithdrawingFromRetainer
            or CraftingQueueProcessor.QueueState.WaitingForGather
            or CraftingQueueProcessor.QueueState.WaitingForJobSwitch
            or CraftingQueueProcessor.QueueState.Repairing
            or CraftingQueueProcessor.QueueState.ExtractingMateria
            or CraftingQueueProcessor.QueueState.WaitingForRaphaelSolution;

    private static string GetCraftingJobName(uint craftTypeId)
    {
        var classJobSheet = Dalamud.GameData.GetExcelSheet<ClassJob>();
        if (classJobSheet != null)
        {
            var classJobId = craftTypeId + 8;
            if (classJobSheet.TryGetRow(classJobId, out var classJob) && classJob.RowId > 0)
            {
                return classJob.Abbreviation.ExtractText();
            }
        }

        return string.Empty;
    }

    private static string BuildRecipeSubtitle(string jobName, int recipeCraft, int recipeTotal)
    {
        var countText = recipeTotal > 1 ? $"Item {recipeCraft} of {recipeTotal}" : "Single craft";
        return string.IsNullOrEmpty(jobName) ? countText : $"{jobName} · {countText}";
    }

    private static (string Label, Vector4 Tone, FontAwesomeIcon Icon) DescribeState(CraftingQueueProcessor.QueueState state, bool paused)
    {
        if (paused && state != CraftingQueueProcessor.QueueState.Complete)
        {
            return ("Paused", M3.Severity(M3Severity.Warning), FontAwesomeIcon.Pause);
        }

        var label = GetStateDisplayName(state);
        return state switch
        {
            CraftingQueueProcessor.QueueState.Complete => (label, M3.Severity(M3Severity.Success), FontAwesomeIcon.CheckCircle),
            CraftingQueueProcessor.QueueState.Crafting => (label, M3.Scheme.Primary, FontAwesomeIcon.Hammer),
            CraftingQueueProcessor.QueueState.ReadyForCraft => (label, M3.Scheme.Primary, FontAwesomeIcon.Hammer),
            CraftingQueueProcessor.QueueState.Idle => (label, M3.Scheme.Outline, FontAwesomeIcon.None),
            _ => (label, M3.Severity(M3Severity.Info), FontAwesomeIcon.HourglassHalf),
        };
    }

    private void ResetRemainingEstimateCache()
    {
        _cachedEstimateQueue = null;
        _cachedEstimateConsumables = null;
        _cachedRemainingEstimatesByIndex = [];
        _cachedEstimateQueueCount = -1;
        _cachedEstimateActionDelayMs = -1;
    }

    private long GetRemainingEstimate(int currentIndex)
    {
        if (_queueProcessor == null)
        {
            return 0;
        }

        var queue = _queueProcessor.Queue;
        var consumables = _queueProcessor.ListConsumables;
        var actionDelayMs = GatherBuddy.Config.VulcanExecutionDelayMs;
        if (ReferenceEquals(_cachedEstimateQueue, queue)
         && ReferenceEquals(_cachedEstimateConsumables, consumables)
         && _cachedEstimateQueueCount == queue.Count
         && _cachedEstimateActionDelayMs == actionDelayMs)
        {
            return GetCachedRemainingEstimateAtIndex(currentIndex);
        }

        _cachedEstimateQueue = queue;
        _cachedEstimateConsumables = consumables;
        _cachedEstimateQueueCount = queue.Count;
        _cachedEstimateActionDelayMs = actionDelayMs;
        _cachedRemainingEstimatesByIndex = BuildRemainingEstimates(queue, actionDelayMs, consumables);
        return GetCachedRemainingEstimateAtIndex(currentIndex);
    }

    private long GetCachedRemainingEstimateAtIndex(int currentIndex)
    {
        if (_cachedRemainingEstimatesByIndex.Length == 0)
        {
            return 0;
        }

        var safeIndex = Math.Clamp(currentIndex, 0, _cachedRemainingEstimatesByIndex.Length - 1);
        return _cachedRemainingEstimatesByIndex[safeIndex];
    }

    private static long[] BuildRemainingEstimates(IReadOnlyList<CraftingListItem> queue, int actionDelayMs, CraftingListConsumableSettings? consumables)
    {
        if (queue.Count == 0)
        {
            return [];
        }

        var remainingByIndex = new long[queue.Count];
        long remainingMs = 0;
        for (var i = queue.Count - 1; i >= 0; i--)
        {
            remainingMs += CraftingTimeEstimator.EstimateItemMs(queue[i], actionDelayMs, consumables);
            remainingByIndex[i] = remainingMs;
        }

        return remainingByIndex;
    }

    private static bool ShouldShowRemainingEstimate(CraftingQueueProcessor.QueueState state)
    {
        return state == CraftingQueueProcessor.QueueState.ReadyForCraft
            || state == CraftingQueueProcessor.QueueState.Crafting;
    }

    private static bool ShouldRetainRemainingEstimateCache(CraftingQueueProcessor.QueueState state)
    {
        return state == CraftingQueueProcessor.QueueState.ReadyForCraft
            || state == CraftingQueueProcessor.QueueState.Crafting
            || state == CraftingQueueProcessor.QueueState.WaitingForJobSwitch
            || state == CraftingQueueProcessor.QueueState.Repairing
            || state == CraftingQueueProcessor.QueueState.ExtractingMateria;
    }

    private static string GetStateDisplayName(CraftingQueueProcessor.QueueState state)
    {
        return state switch
        {
            CraftingQueueProcessor.QueueState.Idle => "Idle",
            CraftingQueueProcessor.QueueState.NavigatingToRetainerBell => "Navigating to Retainer Bell",
            CraftingQueueProcessor.QueueState.WithdrawingFromRetainer => "Withdrawing from Retainer",
            CraftingQueueProcessor.QueueState.WaitingForGather => "Gathering Materials",
            CraftingQueueProcessor.QueueState.WaitingForJobSwitch => "Switching Job",
            CraftingQueueProcessor.QueueState.Repairing => "Repairing Equipment",
            CraftingQueueProcessor.QueueState.ExtractingMateria => "Extracting Materia",
            CraftingQueueProcessor.QueueState.WaitingForRaphaelSolution => "Solving with Raphael",
            CraftingQueueProcessor.QueueState.ReadyForCraft => "Ready to Craft",
            CraftingQueueProcessor.QueueState.Crafting => "Crafting",
            CraftingQueueProcessor.QueueState.Complete => "Complete",
            _ => "Unknown"
        };
    }

    private (int currentCraft, int totalCrafts) GetCurrentRecipeCraftNumbers()
    {
        if (_queueProcessor == null)
        {
            return (0, 0);
        }

        var currentItem = _queueProcessor.CurrentRecipeItem;
        if (currentItem == null)
        {
            return (0, 0);
        }

        var currentIndex = _queueProcessor.CurrentQueueIndex;
        var currentRecipeId = currentItem.RecipeId;

        var firstIndex = currentIndex;
        while (firstIndex > 0)
        {
            var prevItem = GetQueueItemAt(firstIndex - 1);
            if (prevItem == null || prevItem.RecipeId != currentRecipeId)
            {
                break;
            }

            firstIndex--;
        }

        var lastIndex = currentIndex;
        while (lastIndex < _queueProcessor.QueueCount - 1)
        {
            var nextItem = GetQueueItemAt(lastIndex + 1);
            if (nextItem == null || nextItem.RecipeId != currentRecipeId)
            {
                break;
            }

            lastIndex++;
        }

        var currentCraftNumber = currentIndex - firstIndex + 1;
        var totalCrafts = lastIndex - firstIndex + 1;

        return (currentCraftNumber, totalCrafts);
    }

    private CraftingListItem? GetQueueItemAt(int index)
    {
        if (_queueProcessor == null || index < 0 || index >= _queueProcessor.QueueCount)
        {
            return null;
        }

        return _queueProcessor.Queue[index];
    }
}
