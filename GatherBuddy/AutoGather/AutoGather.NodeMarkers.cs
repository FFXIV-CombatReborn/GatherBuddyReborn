using System;
using System.Collections.Generic;
using System.Numerics;
using GatherBuddy.Classes;
using GatherBuddy.Helpers;
using GatherBuddy.Time;
using GatherBuddy.Utilities;
using NodeType = GatherBuddy.Enums.NodeType;
using ObjectKind = Dalamud.Game.ClientState.Objects.Enums.ObjectKind;

namespace GatherBuddy.AutoGather;

public partial class AutoGather
{
    private const long HighlightRefreshIntervalMs = 250;

    private long                      _highlightLastRefresh;
    private long                      _highlightInterval = HighlightRefreshIntervalMs;
    private NodeMarker?               _highlightTarget;
    private uint                      _highlightTerritory;
    private bool                      _highlightWasGathering;
    private readonly HashSet<Vector3> _highlightSeenEmpty = new();
    private readonly List<uint>       _highlightVisited   = new(4);

    public NodeMarker? GetNodeMarkerTarget()
    {
        if (!Dalamud.ClientState.IsLoggedIn || !Player.Available)
        {
            _highlightTarget       = null;
            _highlightWasGathering = false;
            return null;
        }

        if (!Enabled)
        {
            _highlightTarget       = null;
            _highlightWasGathering = false;
            return null;
        }

        TrackGatherCompletionForHighlight();

        var now = Environment.TickCount64;
        if (now - _highlightLastRefresh < _highlightInterval)
            return _highlightTarget;

        _highlightLastRefresh = now;
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            _highlightTarget = ComputeNodeMarkerTarget();

            // Adaptive: about 4x a second, backing off if it ever gets slow.
            var ms = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            _highlightInterval = (long)Math.Clamp(ms * 100, HighlightRefreshIntervalMs, 3000);
        }
        catch (Exception e)
        {
            _highlightTarget = null;
            GatherBuddy.Log.Debug($"[NodeMarkers] Selection failed: {e.Message}");
        }

        return _highlightTarget;
    }

    private void TrackGatherCompletionForHighlight()
    {
        var gathering = IsGathering;
        if (_highlightWasGathering && !gathering)
        {
            _highlightSeenEmpty.Clear();
            _highlightLastRefresh = 0;

            var gatheredNode = Dalamud.Targets.Target ?? Dalamud.Targets.PreviousTarget;
            if (!Enabled && gatheredNode != null && gatheredNode.ObjectKind == ObjectKind.GatheringPoint)
            {
                _activeItemList.MarkVisited(gatheredNode);
                RememberVisitedForHighlight(gatheredNode.BaseId);
            }
        }

        _highlightWasGathering = gathering;
    }

    // Same rules the engine uses for its VisitedNodes list (see DoAutoGather).
    private void RememberVisitedForHighlight(uint baseId)
    {
        GatheringNode? node = null;
        foreach (var candidate in GatherBuddy.GameData.GatheringNodes.Values)
        {
            if (candidate.WorldPositions.ContainsKey(baseId))
            {
                node = candidate;
                break;
            }
        }

        if (node == null || node.NodeType is not (NodeType.Regular or NodeType.Ephemeral)
         || (_highlightVisited.Count > 0 && _highlightVisited[_highlightVisited.Count - 1] == baseId))
            return;

        while (_highlightVisited.Count > (node.WorldPositions.Count <= 4 ? 2 : 4) - 1)
            _highlightVisited.RemoveAt(0);

        if (node.WorldPositions.Count > 2)
            _highlightVisited.Add(baseId);
    }

    private NodeMarker? ComputeNodeMarkerTarget()
    {
        var territory = Dalamud.ClientState.TerritoryType;
        if (territory != _highlightTerritory)
        {
            _highlightTerritory = territory;
            _highlightSeenEmpty.Clear();
            _highlightVisited.Clear();
        }

        var next = Enabled && _activeItemList.IsInitialized
            ? _activeItemList.CurrentOrDefault
            : _activeItemList.GetNextOrDefault();

        // Mining/botany nodes only. Fishing spots are not gathering-point spawns.
        if (next.Item == null || next.Gatherable == null || next.Node is not { } node)
            return null;

        if (node.Territory.Id != territory)
            return null;

        var visitedIds = new HashSet<uint>(VisitedNodes);
        visitedIds.UnionWith(_highlightVisited);

        var allPositions = new List<(uint Id, Vector3 Position)>();
        foreach (var entry in node.WorldPositions)
        {
            if (visitedIds.Contains(entry.Key))
                continue;

            foreach (var pos in entry.Value)
            {
                if (!IsBlacklisted(pos))
                    allPositions.Add((entry.Key, pos));
            }
        }

        if (IsGathering && (Dalamud.Targets.Target ?? Dalamud.Targets.PreviousTarget) is { } current && current.ObjectKind == ObjectKind.GatheringPoint)
            allPositions.RemoveAll(spawn => spawn.Position == current.Position);

        if (allPositions.Count == 0)
            return null;

        var player = Player.Position;
        var icon   = NodeMarkerTools.IconFor(node);

        var knownSpawns      = new HashSet<(uint, Vector3)>(allPositions.Count);
        foreach (var spawn in allPositions)
            knownSpawns.Add((spawn.Id, spawn.Position));
        var loadedSpawns     = new HashSet<(uint, Vector3)>();
        var targetableSpawns = new HashSet<(uint, Vector3)>();
        foreach (var obj in Dalamud.Objects)
        {
            if (obj.ObjectKind != ObjectKind.GatheringPoint)
                continue;

            var key = (obj.BaseId, obj.Position);
            if (!knownSpawns.Contains(key))
                continue;

            loadedSpawns.Add(key);
            if (obj.IsTargetable)
                targetableSpawns.Add(key);
        }

        foreach (var s in allPositions)
        {
            if (!loadedSpawns.Contains((s.Id, s.Position)) && Vector3.Distance(player, s.Position) < NodeVisibilityDistance)
                _highlightSeenEmpty.Add(s.Position);
        }

        var markers = new List<NodeMarker>(allPositions.Count);
        foreach (var spawn in allPositions)
        {
            var isLoaded = loadedSpawns.Contains((spawn.Id, spawn.Position));
            if (!isLoaded && _highlightSeenEmpty.Contains(spawn.Position))
                continue;

            var kind = targetableSpawns.Contains((spawn.Id, spawn.Position)) ? NodeMarkerKind.Visible : NodeMarkerKind.Possible;
            markers.Add(new NodeMarker(spawn.Position, kind, icon));
        }

        NodeMarker? closestVisible = null;
        var         closestDistance = float.MaxValue;
        foreach (var marker in markers)
        {
            if (marker.Kind != NodeMarkerKind.Visible)
                continue;

            var distance = Vector3.Distance(player, marker.Position);
            if (distance < closestDistance)
            {
                closestDistance = distance;
                closestVisible  = marker;
            }
        }

        if (closestVisible != null)
            return closestVisible;

        // 2. Timed nodes: the minimap marker is the authority, exactly like the engine.
        if ((node.NodeType is NodeType.Legendary or NodeType.Unspoiled or NodeType.Clouded) && ShouldUseFlag)
        {
            var gracePeriod = next.Time == TimeInterval.Always ? 0 : next.Time.Start - GatherBuddy.Time.ServerTime.AddSeconds(-8);
            var minimap     = gracePeriod <= 0 ? TimedNodePosition : null;
            if (minimap is not { } flag)
                return null;

            var nearest     = allPositions[0];
            var nearestDist = float.MaxValue;
            foreach (var spawn in allPositions)
            {
                var d = Vector2.DistanceSquared(flag, spawn.Position.ToVector2());
                if (d < nearestDist)
                {
                    nearestDist = d;
                    nearest     = spawn;
                }
            }

            var onMarker = Vector2.DistanceSquared(flag, nearest.Position.ToVector2()) <= 10 * 10;

            var position = onMarker ? nearest.Position : new Vector3(flag.X, player.Y, flag.Y);
            return new NodeMarker(position, NodeMarkerKind.MapMarker, icon);
        }

        if (markers.Count == 0)
        {
            _highlightSeenEmpty.Clear();
            foreach (var spawn in allPositions)
                markers.Add(new NodeMarker(spawn.Position, NodeMarkerKind.Possible, icon));
        }

        NodeMarker? best     = null;
        var         bestDist = float.MaxValue;
        var         player2  = player.ToVector2();
        foreach (var marker in markers)
        {
            var d = Vector2.DistanceSquared(player2, marker.Position.ToVector2());
            if (d < bestDist)
            {
                bestDist = d;
                best     = marker;
            }
        }

        return best;
    }
}

public enum NodeMarkerKind
{
    Visible,

    Possible,

    MapMarker,
}

public readonly record struct NodeMarker(Vector3 Position, NodeMarkerKind Kind, uint IconId);

internal static class NodeMarkerTools
{
    private static readonly Dictionary<uint, uint> IconByGatheringType = new();

    public static uint IconFor(GatheringNode node)
    {
        var type = node.BaseNodeData.GatheringType;
        if (!IconByGatheringType.TryGetValue(type.RowId, out var icon))
        {
            icon                            = (uint)(type.ValueNullable?.IconMain ?? 0);
            IconByGatheringType[type.RowId] = icon;
        }

        return icon;
    }
}
